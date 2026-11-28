# Claims and Evidence Ledger

This ledger prevents unsupported scientific statements from entering the manuscript.

## Rules

1. Every non-trivial factual claim in the manuscript must have a traceable source or experiment.
2. Literature claims must cite the original paper or authoritative publication record, not only a secondary summary.
3. A preprint must be labeled as a preprint where relevant; do not imply peer review unless verified.
4. Proposed design statements must be written as proposals, not as completed capabilities.
5. Experimental claims require a run ID, dataset version, model/harness version, metric definition, and supporting artifact.
6. Existing software tests or previous project acceptance counts must not be presented as results of this research study.
7. If evidence is incomplete, use cautious wording or remove the claim.

## Claim status

- PROPOSED — hypothesis or design statement; not yet measured.
- SOURCE-VERIFIED — supported by a checked primary source.
- EXPERIMENT-PENDING — intended empirical claim; no valid run yet.
- EXPERIMENT-VERIFIED — supported by inspected study-specific experiment artifacts.
- REJECTED — contradicted, unsupported, or too broad.

## Ledger

| Claim ID | Draft claim | Claim type | Source / run ID | Verification status | Allowed manuscript wording |
|---|---|---|---|---|---|
| C-001 | The study investigates evaluation-driven improvement of a multi-agent Agent Harness without changing model weights. | Proposed method | Research Decisions RD-001/RD-004 | PROPOSED | “We propose/investigate…” |
| C-002 | Candidate harness changes are evaluated in an isolated sandbox and cannot autonomously modify production. | Proposed system constraint | Research Decisions RD-002/RD-003/RD-006 | PROPOSED | “The proposed workflow confines candidate evaluation to…” |
| C-003 | The proposed approach improves task quality or evidence integrity. | Empirical outcome | No study-specific run exists yet | EXPERIMENT-PENDING | Do not claim improvement until validated |
| C-004 | The approach generalizes to unseen cases. | Empirical outcome | Held-out experiment not run | EXPERIMENT-PENDING | Do not claim generalization until held-out evaluation |
| C-005 | The approach is more efficient than alternative optimization methods. | Empirical outcome | Cost comparison not run | EXPERIMENT-PENDING | Do not claim efficiency advantage until measured |

## Experiment evidence record template

For every empirical claim, add:
- Claim ID.
- Run ID(s).
- Exact dataset and split version/hash.
- Exact model/checkpoint and inference settings.
- Exact harness candidate version/hash.
- Baseline and comparator.
- Metric definition and implementation.
- Number of cases and repetitions.
- Raw outputs/logs location.
- Aggregation method and statistical test.
- Confidence interval or uncertainty estimate, where applicable.
- Known limitations and failed runs.
- Reviewer and review date.

No result is verified until the relevant artifacts are available and reviewed.
