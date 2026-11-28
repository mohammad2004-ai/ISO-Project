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
