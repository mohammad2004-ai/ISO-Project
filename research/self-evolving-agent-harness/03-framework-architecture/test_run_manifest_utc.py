"""Synthetic contract tests; no worker or model execution."""
from datetime import datetime, timedelta, timezone

import pytest
from pydantic import ValidationError

from t03_core import ExecutionResult, ResourceUsage, RunManifest, RunSpec, SandboxProfile

UTC = datetime(2026, 11, 29, 12, tzinfo=timezone.utc)


@pytest.fixture
def manifest_fields():
    h = 'a' * 64
    spec = RunSpec(
        run_id='synthetic-utc', candidate_id=h, candidate_hash=h,
        parent_id=None, parent_hash=None, policy_hash=h, dataset_hash=h,
        split_hash=h, split='development', evaluator_version='fixture',
        environment_hash=h, seed=0, model_id='fixture', checkpoint=h,
        protocol_hash=h, max_calls=1, max_tokens=1, origin='synthetic',
        sandbox=SandboxProfile(cpu_ms=1, memory_bytes=1, max_pids=1,
                               wall_ms=1, output_bytes=1, storage_bytes=1),
    )
    result = ExecutionResult(
        status='rejected', artifacts=(), failures=('fixture only',),
        usage=ResourceUsage(calls=0, input_tokens=0, output_tokens=0,
                            wall_ms=0, peak_memory_bytes=None),
    )
    return dict(spec=spec, result=result)


@pytest.mark.parametrize('started,ended', [
    pytest.param(UTC, UTC + timedelta(seconds=1), id='aware-utc'),
    pytest.param(UTC, UTC, id='equal-times'),
])
def test_valid_utc_interval(manifest_fields, started, ended):
    manifest = RunManifest(**manifest_fields, started=started, ended=ended)
    assert manifest.started == started
    assert manifest.ended == ended


@pytest.mark.parametrize('started,ended', [
    pytest.param(UTC.replace(tzinfo=None), UTC, id='naive-started'),
    pytest.param(UTC, UTC.replace(tzinfo=None), id='naive-ended'),
    pytest.param(UTC.replace(tzinfo=None), UTC.replace(tzinfo=None), id='both-naive'),
    pytest.param(UTC.astimezone(timezone(timedelta(hours=3))), UTC, id='positive-started'),
    pytest.param(UTC, UTC.astimezone(timezone(timedelta(hours=3))), id='positive-ended'),
    pytest.param(UTC.astimezone(timezone(timedelta(hours=-5))), UTC, id='negative-started'),
    pytest.param(UTC, UTC.astimezone(timezone(timedelta(hours=-5))), id='negative-ended'),
    pytest.param(UTC, UTC - timedelta(seconds=1), id='reversed-interval'),
])
def test_invalid_utc_interval(manifest_fields, started, ended):
    with pytest.raises(ValidationError, match='invalid UTC interval'):
        RunManifest(**manifest_fields, started=started, ended=ended)
