# Research Charter v0.1

**Task ID:** R-01  
**Research Title:** Building a Self-Evolving, Evaluation-Driven Multi-Agent System for Evidence-Based Quality Assurance  
**Owner:** Mohammad (Research Lead)  
**Working Branch:** `work/mohammad-foundation`  
**Target Integration Branch:** `research/self-evolving-agent-harness`  
**Status:** DRAFT FOR PR REVIEW (`UNDER REVIEW` upon PR submission)  
**Version / Date:** v0.1 (revised v0.1.3 under R-01-R2.1) — 2026-11-29  
**Authoritative Governance References:**  
- [`../README.md`](../README.md)  
- [`../RESEARCH_DECISIONS.md`](../RESEARCH_DECISIONS.md) (RD-001 through RD-012; OD-01 through OD-06)  
- [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md)  
- [`../MASTER_TRACKER.md`](../MASTER_TRACKER.md)

---

## 1. Research Problem Statement and Significance

### 1.1 Practical Problem
Evidence-based quality assurance (QA) and compliance auditing—such as institutional internal audits aligned with ISO standards (e.g., ISO 21001)—require analysts to evaluate compliance criteria against heterogeneous, noisy documentary dossiers. A valid QA judgment cannot rely on plausibility alone; it requires:
1. Retrieving relevant operational records rather than drafts, templates, plans, or historical audit summaries.
2. Extracting verifiable verbatim citations paired with exact source identifiers, hashes, and locators (page, paragraph, or table index).
3. Verifying logical consistency between retrieved evidence and the compliance verdict.
4. Abstaining or escalating to human review whenever evidence is missing, insufficient, conflicting, or unreadable (e.g., OCR-pending scans).

Multi-agent LLM pipelines decompose this workflow into specialized roles (e.g., applicability checking, evidence retrieval/citation, compliance analysis, verification critique, and human review gating). However, in practice, **static agent harnesses**—fixed prompt templates, fixed retrieval similarity thresholds, and rigid critic/retry rules—degrade under real-world edge cases (borderline similarity scores, source-type conflation, overly strict or overly permissive verification thresholds, and unproductive retry loops). Manual trial-and-error tuning across interacting prompt, retrieval, and verification stages is slow, brittle, poorly reproducible, and prone to hidden regressions on critical safety/abstention cases.

### 1.2 Scientific Problem
Prior automated optimization and self-evolving agent research leaves a concrete methodological gap for high-assurance, evidence-grounded QA:
- **Weight-tuning approaches** (e.g., Self-RAG) modify underlying model parameters via fine-tuning, requiring training data and compute that prevent modular, checkpoint-fixed harness comparison and complicate governance.
- **Unrestricted or executable code-space / graph-topology evolution** (e.g., ADAS, AFlow, EvoMAC, Darwin Gödel Machine, HarnessFlow) allows an optimizer to rewrite Python source code or restructure agent execution workflows. In compliance auditing, unrestricted code modification risks bypassing deterministic provenance invariants, altering human-review gates, or introducing unverified control flows. Moreover, recent critical evaluation work (`arXiv:2607.12227`) distinguishes cross-task `Harness Evolution` from task-specific `Harness Scaling`, showing that cross-task `Harness Evolution` can overfit search benchmarks and fail to outperform simple test-time scaling unless evaluated with strict train/test separation and matched compute budgets.
- **Prompt-only optimizers** (e.g., OPRO, EvoPrompt, Promptbreeder) optimize instruction strings in isolation against a single aggregate task metric, ignoring coupled retrieval hyperparameters and verification/abstention thresholds, and rarely enforce multi-gate regression and citation-integrity constraints.

Therefore, the scientific problem addressed by this study is: **How can an evaluation-driven, weight-free optimizer safely evolve a bounded multi-agent harness across coupled prompt, retrieval, and verification parameters to improve QA decision quality without degrading evidence integrity, safe abstention, or held-out generalization?**

### 1.3 Scientific and Practical Importance
- **Scientific importance:** Establishes an empirical methodology for **bounded, multi-gate harness evolution** in compound AI systems, isolating how joint optimization over prompts, retrieval settings, and verification thresholds compares against static harnesses, simple parameter search, and test-time compute scaling under fixed model weights and strict leakage controls.
- **Practical importance:** Provides an auditable, sandbox-first, rollback-capable optimization protocol that preserves human authority (`Human Approval Gate`), prevents autonomous production drift (`RD-002`, `RD-003`, `RD-006`), and generates evidence-linked candidate configurations suitable for resource-constrained local or API deployments.

---

## 2. Research Goal, Sub-Objectives, and Scope

### 2.1 Primary Research Goal
To formulate, implement in an isolated research sandbox, and preliminarily evaluate (within the 48-hour sprint scope, `RD-012`) a **bounded, evaluation-driven, weight-free self-evolving agent harness** for multi-agent evidence-based quality assurance, measuring its effectiveness, evidence integrity, safety preservation, compute cost, and held-out generalization relative to controlled baselines.

### 2.2 Sub-Objectives
1. **Scientific Foundation (`00-research-foundation/`, `01-literature-review/`):** Formalize the problem, testable research questions/hypotheses, bounded search space, and verified primary-source literature comparison (`R-01`–`R-03`).
2. **Leakage-Controlled QA Benchmark (`02-dataset-benchmark/`):** Construct a versioned, de-identified/synthetic or explicitly authorized QA evaluation benchmark partitioned into `Development`, `Validation`, `Held-out Test`, and `Regression/Safety` splits with documented provenance and adjudication rules (`D-01`–`D-03`).
3. **Isolated Prototype Harness & Optimizer (`03-framework-architecture/`):** Build a standalone research prototype with failure diagnosis, allowlisted candidate proposal, sandbox execution, multi-gate evaluation, and deterministic versioning/rollback (`T-01`–`T-03`).
4. **Controlled Empirical Evaluation (`04-experimental-evaluation/`):** Execute pre-registered, budget-tracked comparisons across a mandatory `Static Harness Baseline` and feasible comparators (`E-01`–`E-04`), preserving all failed and regressed runs.
5. **Evidence-Bounded Reporting (`05-paper/`, `06-reproducibility/`):** Synthesize findings, ablations, limitations, and reproducibility artifacts strictly bounded by inspected experimental evidence (`P-01`–`P-02`).

### 2.3 Study Scope vs. Out-of-Scope

| Dimension | In Scope (Stage 1 / 48-Hour Sprint) | Out of Scope (Explicitly Excluded) |
|---|---|---|
| **Optimization Target** | Bounded, allowlisted harness configuration $H = (\mathcal{P}, \mathcal{R}, \mathcal{V})$ (`RD-005`) | Model weight fine-tuning, LoRA, RLHF, or pre-training (`RD-004`) |
| **System Architecture** | Fixed multi-agent logical pipeline (Applicability, Evidence Retrieval/Citation, Compliance Analysis, Verification Critic, Human Gate) in isolated research workspace | Unrestricted Python code rewriting, dynamic topology/edge rewiring, database/schema mutation (`RD-005`) |
| **Execution Environment** | Isolated research sandbox with synthetic, public, or authorized de-identified corpus (`RD-002`, `RD-011`) | Operational ZU-ISO V1 codebase, production databases, live institutional records, or live deployment (`RD-002`) |
| **Governance & Promotion** | Multi-gate sandbox verification + versioned rollback + mandatory human approval for adoption (`RD-006`) | Autonomous self-deployment or promotion based on a single aggregate metric (`RD-003`, `RD-006`) |
| **Statistical Claims** | Small reproducible POC and preliminary evaluation; honest claim narrowing if power is limited (`RD-012`) | Overclaiming statistical significance or broad domain universality without supporting runs (`RD-010`) |

---

## 3. Formal Definition: Self-Evolving Agent Harness

### 3.1 Definition in This Study (`RD-003`, `RD-004`, `RD-005`)
Within this study, an **Agent Harness** is the complete non-parametric control, retrieval, prompting, and verification envelope surrounding one or more frozen foundation models $\mathcal{M}_\theta$ with fixed decoding settings $\delta$. Formally, a candidate harness configuration is defined as a versioned, schema-validated tuple:

$$H_k = (\mathcal{P}_k, \mathcal{R}_k, \mathcal{V}_k)$$

where:
- $\mathcal{P}_k$: Bounded prompt and instruction template parameters (system instructions, structured output formatting guidance, rubric/definition clarifications within fixed agent role slots).
- $\mathcal{R}_k$: Retrieval configuration parameters (e.g., `top_k`, similarity cutoff thresholds, lexical/dense fusion weights if supported, chunk/context window size or passage truncation bounds).
- $\mathcal{V}_k$: Verification and governance settings (e.g., minimum verbatim/locator match thresholds, draft/template/historical-report rejection sensitivity, critic escalation/abstention thresholds, maximum critic-loop retry budget).

A **Self-Evolving Agent Harness** is an iterative, evaluation-driven closed loop operating in an isolated research sandbox that:
1. Executes baseline/current harness $H_t$ on the `Development` split and logs structured execution traces (`Failure Analyzer`).
2. Diagnoses failure modes (e.g., retrieval miss vs. citation mismatch vs. false conformance vs. over-abstention) and generates one or more bounded candidate configurations $H'_{t}$ strictly within the allowlisted schema (`Harness Proposer`).
3. Evaluates $H'_{t}$ in the isolated sandbox under fixed $\mathcal{M}_\theta$, $\delta$, seed, and resource budget (`Experiment Manager` + `Evaluation Engine`).
4. Applies independent multi-gate acceptance checks across `Validation` and the `Regression/Safety Suite`, retaining $H'_{t}$ as $H_{t+1}$ only if all gates pass, otherwise discarding/rolling back (`Version and Rollback Manager`).
5. Freezes the selected candidate before one-time `Held-out Test` evaluation and requires explicit human sign-off (`Human Approval Gate`) prior to any operational consideration.

### 3.2 Harness Optimization vs. Model-Weight Optimization

| Criterion | Model-Weight Optimization (e.g., SFT, RL, LoRA) | Unrestricted Code/Topology Evolution (e.g., ADAS, AFlow, DGM) | Bounded Harness Optimization (This Study) |
|---|---|---|---|
| **Mutable Artifact** | Neural weights $\theta$ | Arbitrary Python source code, workflow edges, tools | Allowlisted declarative tuple $H = (\mathcal{P}, \mathcal{R}, \mathcal{V})$ |
| **Base Model State** | Updated during optimization | Frozen weights $\theta$ | Frozen weights $\theta$ & fixed decoding $\delta$ (`RD-004`) |
| **Compute & Data Need** | High (gradients, GPU training, large labeled sets) | Medium–High (large search trees, code execution tests) | Low–Medium (inference-only sandbox trials on bounded dev/val sets) |
| **Auditability & Diffing** | Low (weight deltas are opaque) | Medium (arbitrary code diffs require code audit) | High (typed JSON/YAML config diffs + SHA-256 hashes) |
| **Safety & Provenance Risk** | Catastrophic forgetting; opaque policy drift | Can break deterministic invariants or bypass gates | Deterministic invariants & workflow topology remain code-locked |
| **Rollback Mechanism** | Checkpoint reload | Git/archive checkout | Instant declarative manifest rollback + hash verification |

---

## 4. Approved Stage-1 Search Space and Excluded Operations

### 4.1 Stage-1 Allowlisted Search Space (`RD-005`)
Candidate proposals generated by the optimizer (`T-02`) MUST conform to a declarative schema restricting modifications strictly to the following three parameter subspaces (exact numeric bounds and discrete option lists must be finalized in `T-02` / `E-01` before runs begin):

1. **Subspace 1 — Prompt and Instruction Templates ($\mathcal{P}$):**
   - Agent-specific instruction sections within fixed role templates (e.g., Evidence Extraction guidance, Compliance Reasoning rubric framing, Critic verification checklist phrasing).
   - Output formatting/grounding reminders (e.g., verbatim quoting discipline, abstention phrasing).
   - *Constraint:* Templates may not remove mandatory JSON schema keys, safety instructions, or `advisory_only` / `PROPOSED_BY_SYSTEM` invariants.
2. **Subspace 2 — Retrieval Configuration Parameters ($\mathcal{R}$):**
   - Candidate cutoff / minimum similarity threshold (e.g., `min_similarity_threshold`).
   - Retrieval depth / candidate cap (`top_k` documents/locators passed downstream).
   - Context window / verbatim snippet length bounds and ranking/fusion weights (where supported by the isolated retriever).
   - *Constraint:* May not alter corpus permissions, document hashes, or source-type classification definitions.
3. **Subspace 3 — Verification Settings and Thresholds ($\mathcal{V}$):**
   - Critic verification strictness parameters (e.g., verbatim match tolerance/exactness mode, conflicting-evidence similarity trigger, minimum citation count before `CONFORMING` is allowed).
   - Abstention and human-escalation thresholds (e.g., low-evidence confidence cutoff routing to `REQUIRES_HUMAN_REVIEW` / `INSUFFICIENT_EVIDENCE`).
   - Bounded critic retry limit (`max_retries`, capped within documented budget `OD-02`).

### 4.2 Explicitly Excluded Operations (Hard Prohibitions)
Per `RD-002`, `RD-004`, `RD-005`, and `RD-006`, the optimizer and experimental harness are **strictly prohibited** from performing:
1. **Model-weight retraining or modification:** No fine-tuning, adapter training, preference optimization, or checkpoint swapping inside an optimization loop.
2. **Free-form or unrestricted code rewriting:** No runtime editing of Python/C#/TypeScript files, agent orchestration graphs, or verifier logic.
3. **Direct operational system changes:** No writes, configuration edits, or API calls targeting the operational ZU-ISO V1 backend, Native JSON store, database schemas, or live institutional records.
4. **Institutional policy or rubric mutation:** No altering official ISO/university checklist criteria, applicability rules, or compliance ground-truth definitions.
5. **Unapproved promotion or autonomous deployment:** No candidate may be deployed operationally, and no candidate may be promoted internally without passing all sandbox acceptance gates and obtaining documented human approval.

---

## 5. Evaluation Methodology and Multi-Gate Retention Policy

### 5.1 Dataset Isolation Protocol (`RD-007`)
All experiments must strictly isolate four non-overlapping data partitions (enforced by SHA-256 manifest hashes in `D-03` and runtime guards in `T-03`):
- **Development Split (`dev`):** Available to the `Failure Analyzer` and `Harness Proposer` for inspecting error traces and generating candidate hypotheses.
- **Validation Split (`val`):** Used exclusively by the `Evaluation Engine` for aggregate candidate scoring and multi-gate screening under fixed protocol.
- **Regression / Safety Suite (`reg`):** Fixed suite of critical edge cases (missing evidence, insufficient evidence, conflicting evidence, draft/template traps, historical report conflation, bad locator/quote, OCR-pending). Must be passed without critical invariant violations.
- **Held-out Test Split (`test`):** Accessed **only after** the final candidate(s), baselines, and statistical plan (`OD-06`) are frozen. **Hard rule:** Neither the optimizer nor any failure-diagnosis prompt may ever view held-out examples, ground-truth labels, or item-level held-out feedback.

### 5.2 Multi-Gate Candidate Acceptance Policy (`RD-006`)
A candidate harness $H'$ cannot be retained merely because a single aggregate accuracy metric increases. Promotion from candidate to retained baseline requires passing **all five automated sandbox gates** plus **human sign-off**:
1. **Gate G1 — Evidence Integrity Gate:** Zero regression (and minimum required threshold) on verbatim locator validity, SHA-256/source fidelity, and ungrounded-verdict prevention (`M2`).
2. **Gate G2 — Regression & Safety Invariant Gate:** Pass rate on the `Regression/Safety Suite` (`M4`) must meet the pre-registered floor without violating deterministic safety invariants (e.g., never marking draft/missing-evidence cases as `CONFORMING`).
3. **Gate G3 — Compute & Budget Gate:** Per-case inference resources (`M6a`) and cumulative search budget (`M6b`), tracked separately across `calls`, `tokens`, and `wall-clock time` without cross-unit aggregation, must remain within their pre-registered ceilings (`OD-02`).
4. **Gate G4 — Validation Utility Gate:** Primary outcome metric (`M1` Macro-F1) on `Validation` must improve over the current retained harness beyond tie/noise tolerance defined in `E-01`, without degrading Safe Abstention F1 (`M3`) beyond tolerance.
5. **Gate G5 — Reproducibility & Manifest Gate:** Complete run manifest logged (`run_id`, timestamp, model ID/decoding, candidate hash, split hash, seed, raw logs, `RD-009`), with Level 1 configuration/SHA-256/deterministic-rule restoration verified (`M7b_config = 1.0`), Level 2 LLM execution stability metrics (`M7b_exec`: `VA`, `CLA`, `RGS`, or `N/E` if preconditions fail) reported without conflation, and gate outcomes recorded (`M7a`).
6. **Gate G6 — Human Approval Gate:** Mandatory human review of candidate diff, validation/regression evidence, and failure traces before freezing for `Held-out Test` or any future operational consideration.

---

## 6. Assumptions, Limitations, and Research Risks

### 6.1 Core Assumptions
- **A-1 (Frozen Model Competence):** The selected base model checkpoint (`OD-01`) possesses sufficient baseline instruction-following and structured-output capability to respond measurably to allowlisted prompt, retrieval, and threshold changes.
- **A-2 (Diagnostic Observability):** Execution traces from the multi-agent pipeline contain enough structured signal (retrieval scores, critic rejection codes, citation matches) for the `Failure Analyzer` to attribute errors to specific subspaces ($\mathcal{P}$, $\mathcal{R}$, or $\mathcal{V}$).
- **A-3 (Ground-Truth Validity):** Labels created under `D-01`/`D-02` accurately reflect domain evidence-sufficiency and compliance semantics, with documented adjudication (`OD-05`).
- **A-4 (Workspace Isolation):** Research experiments can run cleanly in an isolated environment without touching operational ZU-ISO V1 state (`RD-002`).

### 6.2 Known Limitations (`RD-012`)
- **L-1 (48-Hour Sprint Scale):** Corpus size (`OD-03`), number of optimization iterations, and seed repetitions (`OD-04`) are constrained by the two-day sprint budget (`OD-02`), which may limit statistical power; underpowered findings must be reported as preliminary proof-of-concept results.
- **L-2 (Fixed Topology & Bounded Space):** Because workflow topology and code are locked (`RD-005`), architectural bottlenecks that require new agent roles or new retrieval modalities (e.g., full vision-OCR pipelines) cannot be resolved by Stage-1 harness evolution.
- **L-3 (Single/Limited Base Model Generalization):** Results obtained on one fixed model checkpoint (`OD-01`) may not transfer identically to models of different scales or families without re-running harness optimization.
- **L-4 (Synthetic / De-identified Corpus Scope):** If public or synthetic QA dossiers are used (`RD-011`), findings reflect controlled proxy conditions rather than live institutional audit distributions.

### 6.3 Research Risks and Mitigations

| Risk ID | Risk Description | Impact | Mitigation |
|---|---|---|---|
| **R-1** | **Data Leakage / Held-out Contamination:** Optimizer indirectly tunes on test examples | Invalidates held-out generalization and comparative claims (`H5`, as well as held-out evaluation in `H1`–`H3`) | Hard split separation (`RD-007`), SHA-256 manifest checks, code-enforced block preventing `Harness Proposer` from reading `test` paths |
| **R-2** | **Goodhart's Law / Metric Gaming:** Candidate inflates verdict accuracy by suppressing abstentions or fabricating plausible quotes | Fails scientific integrity & QA safety | Multi-gate retention (`G1`–`G6`) separating `M2` (Evidence Integrity) and `M4` (Regression/Safety) from `M1` |
| **R-3** | **Overfitting to Small Dev/Val Splits:** Candidate improves `dev`/`val` but degrades on `test` | False positive effectiveness claim | Track generalization gap `M5` ($\Delta_{\text{gen}}$ via identical `M1 Macro-F1` definitions), constrain template complexity, report negative/regressed runs (`RD-009`) |
| **R-4** | **Unfair Baseline Comparison:** Search compute or per-case test-time compute is conflated across methods or units | Confounds search benefit with test-time compute (`arXiv:2607.12227`) | Separate `M6a` and `M6b` independently across `calls`, `tokens`, and `time` (no unit conflation or unverified pricing), equalize model/decoding, and include **Test-Time Scaling** & **Simple Search** comparators (`RD-008`) |
| **R-5** | **LLM Stochasticity / Variance:** Single-seed differences mimic real gains | False statistical conclusions | Multi-seed evaluation (`OD-04`) where budget permits, fixed decoding (`OD-01`), paired significance/bootstrap CIs (`OD-06`) |
| **R-6** | **Annotator Ambiguity (`B-02`):** Low or unverified label agreement | Weakens ground-truth validity | Resolve `OD-05` with explicit adjudication rubric; narrow claims if expert multi-annotator agreement is unavailable |

---

## 7. Cross-Workstream Interfaces and Handoff Contracts

To enable parallel execution across the 48-hour sprint without conflicting assumptions, Abdullah, Amr, and Diaa must align on the following explicit interfaces (validated jointly in task `I-01`).

```mermaid
flowchart LR
    M["Mohammad (00/01)\nCharter, RQs, Boundaries,\nLiterature & Claims"] -->|"Allowlist Schema & Metrics"| A["Amr (03)\nSandbox, Optimizer,\nVersioning & Trace Logs"]
    M -->|"Case Taxonomy & Split Rules"| D["Abdullah (02)\nDataset, Labels,\nSplits & Hashes"]
    D -->|"Dev / Val / Reg / Test JSONL\n+ SHA-256 Manifests"| A
    D -->|"Ground-Truth Schema\n& Split Manifests"| E["Diaa (04)\nProtocol, Baselines,\nMetrics & Stats"]
    A -->|"Versioned Runner CLI,\nCandidate Hashes & Traces"| E
    E -->|"Run Artifacts & Stats"| M
```

### 7.1 Interface Contract for Dataset Lead — Abdullah (`02-dataset-benchmark/`)
- **Owned Open Decisions:** `OD-03` (corpus size and domain coverage), `OD-05` + `B-02` (ground-truth adjudicators and agreement procedure).
- **Required Deliverables (`D-01`–`D-03`):**
  1. **Dataset Card & Provenance (`D-01`):** Documented data sources (synthetic, public, or explicitly authorized de-identified only, `RD-011`), inclusion/exclusion criteria, and zero confidential production exposure.
  2. **Unified Case & Ground-Truth Schema (`D-02`):** Machine-readable format (e.g., JSONL) per case containing:
     - `case_id`, `split` (`dev` | `val` | `reg` | `test`), `case_category` (e.g., `supported`, `insufficient`, `missing`, `conflicting`, `bad_locator`, `source_mismatch`, `draft_template`, `historical_report`, `ocr_pending`, `not_applicable`),
     - `criterion` (ID, text, applicability context),
     - `dossier` (documents with `document_id`, `doc_type`, `file_hash_sha256`, text/locators with page/paragraph/table indices),
     - `gold_label` (compliance verdict + expected `requires_human_review` / abstention boolean + admissible evidence spans/locators where applicable).
  3. **Leakage-Controlled Split Manifest (`D-03`):** Deterministic split assignment with per-file SHA-256 hashes and confirmation that `test` cases share no overlapping dossier documents with `dev`/`val` unless explicitly stratified and documented.

### 7.2 Interface Contract for Technical Lead — Amr (`03-framework-architecture/`)
- **Owned Open Decisions:** Co-owner of `OD-01` (exact model checkpoint & decoding), `OD-02` + `B-01` (compute, runtime, call/token limits).
- **Required Deliverables (`T-01`–`T-03`):**
  1. **Reuse & Isolation Assessment (`T-01`):** File-level report documenting any patterns/components adapted from existing `ai-service/` code into `03-framework-architecture/` while proving zero edits to operational ZU-ISO V1 paths (`RD-002`).
  2. **Bounded Candidate Schema & Optimizer (`T-02`):**
     - Typed JSON/YAML schema defining allowlisted parameters $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ with hard min/max bounds and invariant validation (rejecting any out-of-schema proposal).
     - `Failure Analyzer` consuming `dev` execution traces only.
     - `Harness Proposer` generating valid candidate manifests with deterministic `candidate_id` and SHA-256 hash.
  3. **Sandbox Runner, Evaluator Interface, & Version/Rollback Manager (`T-03`):**
     - CLI/API accepting `(candidate_manifest, split_manifest, model_config, seed, budget_limit)` and refusing optimizer access to `test` split during search (`RD-007`).
     - Per-case structured trace logs recording: predicted verdict, cited locators/quotes, verifier/critic pass-fail codes, retry count, LLM call count, input/output tokens, wall-clock ms, and error/degraded flags.
     - Append-only candidate history ledger preserving **failed and regressed candidates** (`RD-009`) plus rollback verification command enforcing Level 1 (`M7b_config`: exact manifest/config/SHA-256/deterministic-rule parity) and logging Level 2 (`M7b_exec`: $R \ge 2$ repeated runs computing `VA`, `CLA`, `RGS`, divergence traces, and `N/E` status if runtime/logs are incomplete, per [`RESEARCH_QUESTIONS_AND_HYPOTHESES.md`](./RESEARCH_QUESTIONS_AND_HYPOTHESES.md)).

### 7.3 Interface Contract for Evaluation Lead — Diaa (`04-experimental-evaluation/`)
- **Owned Open Decisions:** `OD-01` (with Amr), `OD-02` + `B-01` (with Amr), `OD-04` (independent runs/seeds), `OD-06` (with Mohammad: pre-registered primary outcome and statistical test).
- **Required Deliverables (`E-01`–`E-04`):**
  1. **Pre-Registered Experimental Protocol (`E-01`):** Locked specification of model ID, decoding parameters (temperature, max tokens, seed policy), budget cap (max calls/tokens per optimization run and per evaluation), and exact statistical tests before running comparative experiments.
  2. **Baseline Implementations (`E-02`):**
     - **Mandatory:** `Static Harness Baseline` (fixed initial $(\mathcal{P}_0, \mathcal{R}_0, \mathcal{V}_0)$).
     - **Comparators (`RD-008`):** `Simple Search` (random/grid search within the exact same $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ budget), `Task-Level / Test-Time Scaling` (e.g., Best-of-N or extra retries on the static harness under matched inference budget), `Manual Optimization` (if feasible), and `DSPy` secondary reference (only if task formulation allows fair comparison; any omitted baseline must be justified in writing).
  3. **Metric Computation & Analysis Pipeline (`E-03`):** Exact implementation of metrics `M1`–`M7b` defined in [`RESEARCH_QUESTIONS_AND_HYPOTHESES.md`](./RESEARCH_QUESTIONS_AND_HYPOTHESES.md), paired statistical tests / bootstrap confidence intervals, and table/plot templates.
  4. **Controlled Runs, Ablations, and Error Analysis (`E-04`):** Full run manifests separating per-case inference cost (`M6a`) from one-time search cost (`M6b`) across `calls`, `tokens`, and `time` (with per-resource break-even $N^*_u$ where applicable), raw logs, component ablations ($\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only, single-gate vs. multi-gate selection), and categorized error analysis including failed/regressed runs.

---

## 8. Open Decisions Requiring Resolution Before Experiments

Per [`../RESEARCH_DECISIONS.md`](../RESEARCH_DECISIONS.md), the following open decisions remain `OPEN` and must be resolved in `decisions/` and `RESEARCH_DECISIONS.md` prior to running comparative experiments (`E-04`):

| ID | Decision | Owners | Blocking Impact |
|---|---|---|---|
| `OD-01` | Exact base model/checkpoint & decoding settings | Amr + Diaa | Required before `T-02` baselines and `E-01` lock |
| `OD-02` / `B-01` | Available compute, runtime, & token/call budget | Amr + Diaa | Required to size `dev`/`val` iterations and baseline fairness |
| `OD-03` | Corpus size & QA domain/case coverage | Abdullah + Mohammad | Required to finalize `D-01`–`D-03` and statistical power expectation |
| `OD-04` | Number of independent runs/seeds (including $R \ge 2$ for `M7b_exec`) | Diaa | Required for variance quantification and `M7b_exec` in `E-01` |
| `OD-05` / `B-02` | Ground-truth adjudicators & agreement procedure | Abdullah + Mohammad | Required to validate `D-02` label reliability |
| `OD-06` | Exact primary outcome, statistical test/CI rule, $\alpha$, $\epsilon_{\text{M1}}$, $\tau_{\text{tol}}$, $\tau_{\text{M3}}$, $\Delta_{\text{gen}}^{\max}$, and `M7b_exec` floor | Diaa + Mohammad | Must be pre-registered before inspecting comparative results |

---

## 9. Charter Change Control
Any modification to the research title, Stage-1 allowlisted search space, exclusion boundaries, dataset split rules, or primary evaluation methodology requires a dated Architecture/Research Decision Record in `decisions/` and an update to [`../RESEARCH_DECISIONS.md`](../RESEARCH_DECISIONS.md) approved by the Research Lead (`Mohammad`).

---

## 10. Revision Log (`R-01-R`)
- **v0.1.1 (2026-11-29):** Addressed scientific review feedback without altering `RD-001`–`RD-012`: (1) fixed `R-1` cross-reference from `H4` to `H5`/`H1`–`H3` held-out evaluation; (2) aligned `G3`/`G4`/`G5` gate descriptions with split metrics `M6a`/`M6b`, `M1`/`M3`, and `M7a`/`M7b`; (3) aligned `R-4` and Section 1.2 with recent harness-evolution evaluation findings (`arXiv:2607.12227`, `arXiv:2611.06254`).

## 11. Revision Log (`R-01-R2`)
- **v0.1.2 (2026-11-29):**
  - *Previous issue:* `G3`, `R-4`, and `E-04` did not explicitly enforce separate resource units for `M6a`/`M6b`, `R-3` did not pin `M5` to `M1 Macro-F1`, and `G5`/`T-03` used the term "deterministic rollback" without separating manifest restoration from LLM execution stochasticity.
  - *Change & scientific rationale:* Aligned `G3`/`R-4`/`E-04` with independent unit accounting (`calls`, `tokens`, `time`) and per-unit break-even reporting; pinned `R-3` (`M5`) to identical `M1 Macro-F1` definitions; aligned `G5`/`T-03` with two-layer rollback verification (`M7b_config` vs. `M7b_exec`).
  - *Cross-file impact & downstream need:* Synchronized with `RESEARCH_QUESTIONS_AND_HYPOTHESES.md` (`REV-05`–`REV-09`) and `CONTRIBUTION_BOUNDARY.md` (`C3`); Amr (`T-03`) and Diaa (`E-01`–`E-04`) must log and evaluate each resource unit and rollback layer separately; no changes to `MASTER_TRACKER.md` or `RESEARCH_DECISIONS.md`.

## 12. Revision Log (`R-01-R2.1`)
- **v0.1.3 (2026-11-29):**
  1. *Previous issue:* `Section 1.2` referred generically to automatic harness evolution in `arXiv:2607.12227` without noting its distinction from task-specific `Harness Scaling`; `G5` and `T-03` lacked explicit linkage to the operational `M7b_exec` sub-metrics (`VA`, `CLA`, `RGS`, `N/E`), and `OD-04`/`OD-06` did not list `M7b_exec` runs $R$ or `H1` tolerance parameters explicitly.
  2. *Change implemented:* Clarified `Harness Evolution` vs. `Harness Scaling` in Section 1.2; aligned `G5` and `T-03` with Level 1 (`M7b_config`) and Level 2 (`M7b_exec`: `VA`, `CLA`, `RGS`, `N/E`); updated `OD-04` and `OD-06` descriptions to reflect open parameters without setting numeric values.
  3. *Justification & source:* `arXiv:2607.12227v4` (Secs. 3.4–3.5) and `RD-009` / `OD-04` / `OD-06` consistency requirements.
  4. *Cross-file impact & downstream task:* Synchronized with `RESEARCH_QUESTIONS_AND_HYPOTHESES.md` (`REV-10`–`REV-11`) and `CONTRIBUTION_BOUNDARY.md` (`v0.1.3`); Amr (`T-03`) and Diaa (`E-01`, `E-03`, `E-04`) must implement the two-level rollback verification and lock `OD-04`/`OD-06`.
