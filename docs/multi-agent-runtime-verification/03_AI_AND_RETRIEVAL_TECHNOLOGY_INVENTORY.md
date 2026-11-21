# AI, Retrieval, Storage & Document Intelligence Technology Inventory

**Verification Date:** 2026-11-21  
**Scope:** Exact code-verified inventory across `ai-service/`, `backend/`, `frontend/`, and Python `.venv`. Every classification below reflects direct inspection of source code, package installs, and repository-wide symbol searches.

---

## 1. Executive Classification Table

| Technology / Concept | Implementation Status | Actual Implementation / Evidence in Repo | Gaps or Misconceptions Clarified |
|---|---|---|---|
| **RAG (Retrieval-Augmented Generation)** | **PARTIALLY IMPLEMENTED** (Lexical Request-Scoped Only) | `CandidateRetriever` (`ai-service/src/engine/candidate_retriever.py`) uses `RapidFuzz` (`3.14.6`) `fuzz.token_set_ratio` over normalized Arabic locators (`>= 0.65` default threshold in `settings.CANDIDATE_SIMILARITY_THRESHOLD`, `0.45` inside `EvidenceAnalysisCitationAgent`) selecting top-`5` verbatim snippets per request to include in Compliance LLM prompts. | Zero persistent vector index, zero dense embeddings, zero cross-document semantic chunking, zero external corpus retrieval. Everything operates purely in-memory on documents submitted in the active request. |
| **SAG (Semantic / Structured Augmented Generation)** | **NOT IMPLEMENTED** | Zero source occurrences across `ai-service/src/`, `backend/ZU.IsoSystem.Api/`, and `frontend/src/`. | Not used anywhere in the system. |
| **Vector Databases (`faiss`, `chroma`, `qdrant`, `pgvector`)** | **NOT IMPLEMENTED** | Repo-wide grep returned `0` occurrences across all Python, C#, and TypeScript source files. | None present in runtime architecture. |
| **`sqlite-vec`** | **NOT IMPLEMENTED** (Transitive Wheel Only) | Installed in Python `.venv` (`sqlite-vec 0.1.9`) solely as a transitive dependency of `langgraph-checkpoint-sqlite 2.0.11`. Zero imports or SQL virtual-table usage exist anywhere in `ai-service/src/`, `backend/`, or `frontend/`. | Presence of the package in `.venv` does **not** indicate vector storage usage. |
| **Embedding Models / Dense Retrievers (`sentence-transformers`, `transformers`, `torch`, Ollama `/api/embeddings`)** | **NOT IMPLEMENTED** | Zero references or imports in source files; `LocalInferenceEngine` only calls `/api/tags` and `/api/generate`. | Pure lexical fuzzy token matching is used; no neural embeddings exist. |
| **LLM Inference Runtime** | **IMPLEMENTED (Air-Gapped Loopback Ollama)** | `LocalInferenceEngine` (`ai-service/src/agents/inference/local_engine.py`) enforces strict loopback validation (`127.0.0.1`, `localhost`, `::1`), uses `httpx` (`0.28.1`) with per-lifespan lease management, `think=False`, balanced JSON extraction, and explicit degraded `EngineUnavailableError`. Verified live with `qwen3:4b-instruct`. | Default `LOCAL_MODEL_NAME` (`qwen2.5:3b`) is not pre-pulled on the test machine (`503` on `/ready?require_inference=true` unless `ZU_LOCAL_MODEL=qwen3:4b-instruct`). `FALLBACK_MODEL_NAME` (`qwen2.5:1.5b`) is **configured in `settings.py:228` only and NOT IMPLEMENTED in `src/`**. |
| **Agent Orchestration & State Checkpointing** | **IMPLEMENTED** | `LeadOrchestratorAgent` + `AuditGraphBuilder` built on `langgraph 1.0.10`, `langgraph-checkpoint 2.1.2`, `langgraph-checkpoint-sqlite 2.0.11` with bounded Critic retry loop (`MAX_CRITIC_RETRIES=2`), `MemorySaver` (stateless requests) or `SqliteSaver` (`WAL` mode + `busy_timeout`). | Legacy `AbsenceProvenanceRecord` population exists only in legacy `EvidenceEvaluator` (`audit_graph` LangGraph path does not populate `absence_provenance`). |
| **Document Parsing & OCR Gate** | **IMPLEMENTED (Bounded Extraction Governance)** | `PyMuPDF 1.25.5` (`pdf_parser.py`, `ocr_classifier.py`) inspects PDF content streams and classifies scanned image-only PDFs as `OCR_REQUIRED` (no silent fake extraction); `python-docx 1.2.0` (`docx_parser.py`) parses paragraphs & nested tables under R06-04 ZIP/size/count limits; `.txt` fallback in `server.py`. | OCR execution itself is **NOT IMPLEMENTED** — scanned PDFs stop safely at `OCR_REQUIRED` with `extraction_warnings`. `.NET` `AiAnalysisService.cs:1076-1078` aligns strictly to `.pdf`, `.docx`, `.txt`. |
| **Arabic Orthographic Normalization** | **IMPLEMENTED** | `normalize_arabic_for_search` (`ai-service/src/core/normalization.py`) normalizes أ/إ/آ, ة->ه, ى->ي, and strips tatweel & diacritics while preserving raw `verbatim_text`. Fixed `audit_graph.py:550` during this verification so persisted `SourceLocator.normalized_text` applies normalization cleanly. | Only used for normalized locator indexing & RapidFuzz retrieval; original quotes remain immutable. |
| **Python Runtime Storage** | **IMPLEMENTED (SQLite WAL)** | `DatabaseManager` (`ai-service/src/storage/database.py`) uses SQLite with `PRAGMA journal_mode=WAL`, `PRAGMA synchronous=NORMAL`, `PRAGMA busy_timeout`, and connection close hygiene. | Secondary advisory/trace store inside `ai-service/` only; formal ISO system state lives in `.NET` Native JSON Storage. |
| **.NET Primary Domain Storage** | **IMPLEMENTED (Native JSON Storage Engine)** | `FileSystemJsonStore`, `JsonIsoDbContext`, `JsonConcurrencyManager` (`storage.lock` single-process writer lock), WAL recovery, and per-collection SHA-256 `JsonCollectionEnvelope` + `manifest.json` (`ZU-ISO-JSON-V1`, `schemaVersion 1.0.0`). | PostgreSQL runtime is retired; no live PostgreSQL server is used by the application. Historical docs referencing PostgreSQL runtime are reconciled separately. |

---

## 2. Verified Installed Python Package Versions (`.venv`)

Observed directly via `pip list` in `C:\Users\moham\Desktop\رر\.venv\Scripts\python.exe`:

- `fastapi`: `0.162.5`
- `uvicorn`: `0.54.0`
- `pydantic`: `2.14.3` (`pydantic_core 2.50.4`)
- `langgraph`: `1.0.10` (`langgraph-checkpoint 2.1.2`, `langgraph-checkpoint-sqlite 2.0.11`, `langgraph-prebuilt 1.0.13`, `langgraph-sdk 0.3.15`, `langchain-core 1.8.0`)
- `sqlite-vec`: `0.1.9` *(transitive dependency only — unused in repo)*
- `RapidFuzz`: `3.14.6`
- `PyMuPDF`: `1.25.5`
- `python-docx`: `1.2.0`
- `httpx`: `0.28.1`
