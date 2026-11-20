import asyncio
import base64
import hashlib

from fastapi.testclient import TestClient

from config.settings import ConfigurationError, settings, validate_startup_configuration
from src.api.server import (
    EvidenceInputPayload,
    RequestBodyLimitMiddleware,
    _build_manifest_and_locators,
    _decode_and_extract_evidence_bytes,
    create_app,
)


def _invoke_asgi(app, *, headers, chunks):
    sent = []
    messages = [
        {"type": "http.request", "body": chunk, "more_body": index < len(chunks) - 1}
        for index, chunk in enumerate(chunks)
    ]

    async def receive():
        return messages.pop(0) if messages else {"type": "http.disconnect"}

    async def send(message):
        sent.append(message)

    asyncio.run(app(
        {"type": "http", "method": "POST", "path": "/probe", "headers": headers,
         "query_string": b"", "server": ("test", 80), "client": ("test", 1),
         "scheme": "http", "http_version": "1.1"},
        receive,
        send,
    ))
    return sent


def test_resource_governance_configuration_rejects_inconsistent_or_unsafe_limits():
    invalid_updates = [
        {"MAX_EVIDENCE_PAYLOAD_BYTES": 65535},
        {"MAX_CUMULATIVE_EVIDENCE_BYTES": 65535},
        {"MAX_REQUEST_BODY_BYTES": 39 * 1024 * 1024},
        {"MAX_ITEMS_PER_REQUEST": 0},
        {"MAX_EVIDENCES_PER_REQUEST": 501},
        {"MAX_EVIDENCE_PAYLOAD_BYTES": 31 * 1024 * 1024},
    ]

    for updates in invalid_updates:
        config = settings.model_copy(update=updates)
        try:
            validate_startup_configuration(config)
            assert False, f"Expected invalid resource settings to be rejected: {updates}"
        except ConfigurationError:
            pass


def test_request_body_limit_rejects_declared_content_length_before_app_runs():
    called = False

    async def downstream(scope, receive, send):
        nonlocal called
        called = True

    middleware = RequestBodyLimitMiddleware(downstream, max_body_bytes=32)
    sent = _invoke_asgi(
        middleware,
        headers=[(b"content-length", b"33")],
        chunks=[b"x" * 33],
    )

    assert called is False
    assert sent[0]["status"] == 413


def test_request_body_limit_rejects_streamed_body_without_content_length():
    async def downstream(scope, receive, send):
        while True:
            message = await receive()
            if message["type"] != "http.request" or not message.get("more_body"):
                break

    middleware = RequestBodyLimitMiddleware(downstream, max_body_bytes=32)
    sent = _invoke_asgi(
        middleware,
        headers=[],
        chunks=[b"x" * 20, b"y" * 13],
    )

    assert sent[0]["status"] == 413


def test_single_evidence_limit_rejects_oversized_base64_before_decode():
    raw = b"four"
    ev = EvidenceInputPayload(
        document_id="DOC-1",
        original_filename="oversized.txt",
        sha256_hash=hashlib.sha256(raw).hexdigest(),
        content_base64=base64.b64encode(raw).decode("ascii"),
    )

    try:
        _decode_and_extract_evidence_bytes("SESS-1", ev, max_payload_bytes=3)
        assert False, "Expected the per-file evidence limit to reject the payload."
    except Exception as exc:
        assert getattr(exc, "status_code", None) == 413


def test_cumulative_text_evidence_limit_rejects_before_manifest_creation():
    values = ["abc", "def"]
    evidences = [
        EvidenceInputPayload(
            document_id=f"DOC-{index}",
            original_filename=f"evidence-{index}.txt",
            sha256_hash=hashlib.sha256(value.encode("utf-8")).hexdigest(),
            text=value,
        )
        for index, value in enumerate(values, start=1)
    ]

    try:
        _build_manifest_and_locators(
            "SESS-1",
            evidences,
            max_payload_bytes=10,
            max_cumulative_bytes=5,
        )
        assert False, "Expected the cumulative evidence limit to reject the request."
    except Exception as exc:
        assert getattr(exc, "status_code", None) == 413


def test_cumulative_base64_evidence_limit_rejects_before_second_decode():
    raw = b"abc"
    evidences = [
        EvidenceInputPayload(
            document_id=f"DOC-{index}",
            original_filename=f"evidence-{index}.bin",
            sha256_hash=hashlib.sha256(raw).hexdigest(),
            content_base64=base64.b64encode(raw).decode("ascii"),
        )
        for index in (1, 2)
    ]

    try:
        _build_manifest_and_locators(
            "SESS-1",
            evidences,
            max_payload_bytes=4,
            max_cumulative_bytes=5,
        )
        assert False, "Expected the cumulative Base64 evidence limit to reject the request."
    except Exception as exc:
        assert getattr(exc, "status_code", None) == 413


def test_analyze_audit_rejects_too_many_items_before_orchestration():
    config = settings.model_copy(update={"MAX_ITEMS_PER_REQUEST": 1})
    app = create_app(config=config, repository=object(), service_token="test-token")
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-token"})
    item = {
        "criterion_id": "HC-1",
        "item_code": "HC-1",
        "criteria_text": "A valid criterion",
        "clause_reference": "ISO 21001:2025 - 7.1",
    }

    response = client.post("/api/v1/analyze-audit", json={"items": [item, item]})
    assert response.status_code == 422


def test_analyze_item_rejects_too_many_evidence_entries_before_orchestration():
    config = settings.model_copy(update={"MAX_EVIDENCES_PER_REQUEST": 1})
    app = create_app(config=config, repository=object(), service_token="test-token")
    client = TestClient(app, headers={"X-ZU-AI-Service-Token": "test-token"})
    evidence = {
        "document_id": "DOC-1",
        "original_filename": "metadata.txt",
        "text": "",
    }
    criterion = {
        "criterion_id": "HC-1",
        "item_code": "HC-1",
        "criteria_text": "A valid criterion",
        "clause_reference": "ISO 21001:2025 - 7.1",
    }

    response = client.post(
        "/api/v1/analyze-item",
        json={"criterion": criterion, "evidences": [evidence, evidence]},
    )
    assert response.status_code == 422
