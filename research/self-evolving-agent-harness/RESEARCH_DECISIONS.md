# Research Decisions Register

This file is the authoritative record of approved scope and methodology decisions. A change requires a dated entry with rationale, impact, and approval by the Research Lead.

## Approved decisions

### RD-001 — Research title and topic
**Status:** APPROVED  
**Title:** Building a Self-Evolving, Evaluation-Driven Multi-Agent System for Evidence-Based Quality Assurance.  
**Scope:** A research study of evaluation-driven Agent Harness improvement in a multi-agent, evidence-based quality-assurance workflow.

### RD-002 — Research/production separation
**Status:** APPROVED  
The research workspace is separate from the operational ZU-ISO V1 system. Research experiments must not alter production code, data, settings, records, permissions, or deployment behavior. Reuse of prior code is allowed only through isolated, documented research components.

### RD-003 — Meaning of Self-Evolving
**Status:** APPROVED  
Self-evolving means generating candidate harness configurations, evaluating them in an isolated research sandbox, comparing them with a fixed baseline, and retaining a candidate only under predefined acceptance rules. It does not mean autonomous production modification or deployment.

### RD-004 — No model-weight training in the initial study
**Status:** APPROVED  
The initial study optimizes the surrounding harness; it does not fine-tune or modify the underlying model weights. Model identity and version must be recorded and held constant within controlled comparisons.

### RD-005 — Initial optimization search space
**Status:** APPROVED  
The first implementation may modify only a bounded, allowlisted set of:
- Prompt/instruction templates.
- Retrieval configuration parameters.
- Verification settings and thresholds.

Free-form code rewriting, unrestricted orchestration changes, database/schema changes, policy changes, and production configuration changes are out of scope for the initial sprint.

### RD-006 — Candidate evaluation and human gate
**Status:** APPROVED  
Every candidate must be tested in the research sandbox. A candidate cannot be promoted solely because one aggregate score improves. Evidence integrity, safety, regression, budget, reproducibility, and held-out generalization are separate acceptance gates. Human approval remains mandatory for any later operational adoption.

### RD-007 — Dataset separation
**Status:** APPROVED  
Maintain distinct Development, Validation, Held-out Test, and Regression/Safety suites. Candidate generation and tuning may use Development; Validation may support candidate selection under a fixed protocol; Held-out Test is accessed only after the candidate and protocol are frozen. The optimizer must not receive item-level held-out examples or feedback.

### RD-008 — Fair experimental comparison
**Status:** APPROVED  
Comparisons must use the same task cases and, where applicable, the same model checkpoint, decoding settings, environment, and documented resource budget. Record model calls, tokens, time, and other available compute costs. Include a Static Harness Baseline. Consider Manual Optimization, Simple Search, and Task-level/Test-time Scaling as comparison baselines when feasible and report any omitted comparison explicitly. DSPy may be discussed or used as a secondary reference only if the task formulation makes it a fair comparator.

### RD-009 — Reproducibility
**Status:** APPROVED  
Each run must record a unique run ID, timestamp, model/checkpoint, harness candidate ID and hash, dataset/split version and hash, seed, configuration, budget, software environment, metrics, and logs. Preserve failed and regressed runs.

### RD-010 — Research evidence and reporting
**Status:** APPROVED  
The proposal document and existing project tests are not experimental results for this study. No performance claim may be presented as measured until a study-specific experiment has been run, its artifacts inspected, and its result validated.

### RD-011 — Data authorization and privacy
**Status:** APPROVED  
Use synthetic, public, or explicitly authorized and appropriately de-identified data. Do not use confidential institutional documents or live production evidence without explicit authorization and documented controls.

### RD-012 — Two-day sprint scope
**Status:** APPROVED  
The immediate target is a small, reproducible proof of concept and preliminary evaluation. If time, data quality, reviewer availability, or compute prevents a statistically defensible study, describe the work as preliminary and narrow the claims. Do not fabricate completion or significance.

### RD-013 — Evidence Integrity and Evidential Support Semantics
**Status:** APPROVED — 2026-11-29  
**Decision owner:** Mohammad (Research Lead)

The canonical `M2 — Evidence Integrity Rate (EIR)` measures both citation integrity and whether the cited evidence actually supports an evidence-bearing verdict under the applicable audit criterion. Authenticity of a source, a correct verbatim quotation, and a valid locator are necessary but not sufficient when the cited material is irrelevant or collectively insufficient to justify the verdict.

For **Regime A — Evidence-Bearing Verdicts** (`CONFORMING` or evidence-backed `NON_CONFORMING`), `e_i = 1` only when all of the following hold: (1) at least one citation is provided; (2) every citation resolves to a valid dossier `document_id` and `file_hash_sha256`; (3) every `verbatim_quote` matches its referenced locator under canonical whitespace normalization; (4) no ineligible source type (`DRAFT`, `TEMPLATE`, `AUDIT_REPORT`) is cited as the sole operational conformance proof; and (5) the cited evidence, considered collectively against the applicable criterion and dossier, is relevant and sufficient to support the specific verdict issued. If any condition fails, including an empty citation set or inadequate evidential support, `e_i = 0`.

**Regime B — Legitimate Abstention / Non-Evidence Verdicts** and **Regime C — Improper Abstention** retain their existing definitions and equations unchanged. In Regime C, improper abstention continues to be penalized under `M1`/`M3`; an empty citation set may still receive `e_i = 1` under `M2`, which does not imply that the abstention was correct.

Measurement responsibilities remain distinct: `M1` evaluates QA verdict classification; `M2` evaluates citation integrity and evidential support for asserted evidence-bearing verdicts; `M3` evaluates safe abstention/escalation; and `M4` evaluates deterministic regression and safety invariants.

The evidential-support condition must be operationalized through `D-02` and the `OD-05 / B-02` adjudication procedure. Reviewers assess whether the cited evidence supports the issued verdict under the applicable criterion, not merely whether the predicted class matches the gold label. Unresolved support judgments must be explicitly recorded and must not be silently treated as successful or omitted without documenting their impact on metric evaluability. This decision defines no empirical result or metric value.

## Open decisions — must be resolved and recorded before the relevant experiment

| ID | Decision | Owner(s) | Required resolution |
|---|---|---|---|
| OD-01 | Exact base model/checkpoint and decoding settings | Amr + Diaa | Record exact model ID/version and configuration |
| OD-02 | Available compute, total runtime, and model-call/token budget | Amr + Diaa | Quantify feasible experiment budget |
| OD-03 | Corpus size and domain/task coverage | Abdullah + Mohammad | Set based on labeling capacity and evidence quality |
| OD-04 | Number of independent runs/seeds | Diaa | Justify against runtime and variance |
| OD-05 | Ground-truth adjudicators and agreement procedure | Abdullah + Mohammad | Name qualified reviewers or limit claims |
| OD-06 | Exact primary outcome and statistical test | Diaa + Mohammad | Pre-register before inspecting comparative results |

## Change log

| Decision ID | Date | Change | Requested by | Approved by | Impact |
|---|---|---|---|---|---|
| Initial register | 2026-11-28 | Created initial approved research boundaries from the accepted research guide and sprint agreement | Research team | Mohammad | Establishes the initial scope |
| RD-013 | 2026-11-29 | Approved the expanded M2 semantics: citation integrity plus relevance and collective evidential sufficiency for evidence-bearing verdicts; preserved Regimes B/C and assigned D-02/OD-05 adjudication requirements | Mohammad | Mohammad | Synchronize the canonical M2 definition across R-01, D-02 and E-01; no empirical results implied |
