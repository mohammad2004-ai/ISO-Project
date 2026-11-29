# Master Research Tracker

**Research:** Building a Self-Evolving, Evaluation-Driven Multi-Agent System for Evidence-Based Quality Assurance  
**Sprint:** 48-hour research sprint  
**Integration branch:** `research/self-evolving-agent-harness`

## Status definitions

| Status | Meaning |
|---|---|
| NOT STARTED | Work has not begun |
| IN PROGRESS | Owner is actively working |
| UNDER REVIEW | Deliverables are in the repository and awaiting review |
| CHANGES REQUIRED | Review found specific corrections that must be addressed |
| ACCEPTED | Deliverables passed review against the acceptance criteria |
| BLOCKED | Work cannot proceed because a dependency or decision is unresolved |

## Workstream tracker

| ID | Workstream / deliverable | Owner | Required evidence | Status |
|---|---|---|---|---|
| R-01 | Research Charter v0.1: scope, problem, contribution boundary, RQs and hypotheses | Mohammad | Approved charter in `00-research-foundation/` | NOT STARTED |
| R-02 | Related-work verification and comparison matrix | Mohammad | Primary-source links, bibliographic metadata, method/limitation comparison | NOT STARTED |
| R-03 | Research claim and evidence ledger | Mohammad | Every material claim linked to a source or experiment | IN PROGRESS |
| D-01 | Dataset specification and data rights/provenance | Abdullah | Dataset card, sources, inclusion/exclusion criteria | ACCEPTED |
| D-02 | Annotation protocol and ground-truth schema | Abdullah | Label definitions, examples, adjudication rules | NOT STARTED |
| D-03 | Dataset splits and leakage controls | Abdullah | Development/validation/held-out/regression manifests and hashes | NOT STARTED |
| T-01 | Existing-code reuse and isolation assessment | Amr | File-level reuse report; confirmation no production paths are changed | ACCEPTED |
| T-02 | Minimal harness optimizer and candidate representation | Amr | Runnable prototype, versioned candidate, bounded change space | ACCEPTED |
| T-03 | Sandbox, evaluator interface, trace and rollback/version records | Amr | Reproduction commands, tests, example run records | IN PROGRESS |
| E-01 | Experimental protocol and fixed resource budget | Diaa | Protocol specifying model, settings, data, seeds, budgets and repetitions | NOT STARTED |
| E-02 | Baseline implementations/configurations | Diaa | Static baseline and feasible comparison baselines, all documented | NOT STARTED |
| E-03 | Metrics, statistical plan and analysis templates | Diaa | Metric definitions, confidence intervals/tests, table/plot templates | NOT STARTED |
| E-04 | Controlled runs, ablation and error analysis | Diaa (with Amr) | Raw run manifests, logs, results, failed runs and analysis | NOT STARTED |
| I-01 | Cross-workstream compatibility review | Mohammad + all | Dataset, framework and protocol interfaces agree | NOT STARTED |
| P-01 | Manuscript sections and evidence-based claims | All; coordinated by Mohammad | Draft sections mapped to the paper outline | NOT STARTED |
| P-02 | Final technical, scientific and contest-compliance review | Mohammad + all | Completed checklist and anonymization inspection | NOT STARTED |

## Dependencies and execution order

1. R-01 must define the exact initial change space and research questions before implementation scope is expanded.
2. D-01/D-02 and E-01 must agree on task definitions, labels, splits, and metrics before the main experiments.
3. T-01 must identify reusable components without modifying operational application code.
4. T-02/T-03 must expose a stable candidate/evaluation interface before E-04.
5. E-04 results must be traceable to exact dataset, model, harness, configuration, seed, and budget versions.
6. The manuscript abstract and conclusion must be updated only after actual results have been reviewed.

## Review log

Add one entry per reviewed task:

| Date/time (UTC) | Task ID | Reviewer | Decision | Findings / required changes | Commit or PR |
|---|---|---|---|---|---|
| 2026-11-29 (UTC date; time not specified) | T-01 | Mohammad | ACCEPTED | Final review confirms alignment with R-01-R2.4 and RD-013; change scope and diff verification accepted. | `aee1533f296a9c9fc3708f7a2e629e02b66e724e` |
| 2026-11-29 (UTC date; time not specified) | T-02 | Mohammad | ACCEPTED | Synthetic prototype accepted after technical review; deep immutability, authenticated provenance and persistent registry remain T-03 requirements. | `2f1d741ab053c2636ff1b27f8a5e889914900847` |
| 2026-11-29 (UTC date; time not specified) | D-01 | Mohammad | ACCEPTED | Administrative correction per Research Lead; acceptance applies to locally reviewed version, not a merged branch. | Local reviewed version; SHA not supplied |

## Blocker log

| Blocker ID | Description | Owner | Resolution required | Status |
|---|---|---|---|---|
| B-01 | Final compute/model budget and available execution environment must be confirmed before the comparative runs | Diaa + Amr | Record available hardware, model access, time and call limits | OPEN |
| B-02 | Ground-truth reviewer availability and adjudication process must be confirmed | Abdullah + Mohammad | Identify qualified reviewers or explicitly narrow claims | OPEN |

