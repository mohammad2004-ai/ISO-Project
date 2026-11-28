# Research Questions and Testable Hypotheses

**Task ID:** R-01  
**Owner:** Mohammad (Research Lead)  
**Cross-Workstream Consumers:** Abdullah (`02-dataset-benchmark/`), Amr (`03-framework-architecture/`), Diaa (`04-experimental-evaluation/`)  
**Version / Date:** v0.1 — 2026-11-28  
**Governance Alignment:** `RD-004`, `RD-005`, `RD-006`, `RD-007`, `RD-008`, `RD-010`, `RD-012`, `OD-06`

---

## 1. Canonical Evaluation Metrics (Shared Measurement Contract)

To prevent mismatched definitions across dataset annotation (`D-02`), sandbox telemetry (`T-03`), and statistical evaluation (`E-03`), all research questions and hypotheses use the following canonical metrics. Exact mathematical edge-case handling and statistical test parameterization must be locked in `E-01` (`OD-06`) **prior to inspecting comparative held-out results**.

| Metric ID | Name | Operational Definition | Data Split(s) |
|---|---|---|---|
| **`M1`** | **QA Decision Macro-F1 & Accuracy** | Classification Macro-F1 (primary for class imbalance) and Accuracy across gold QA verdicts (e.g., `CONFORMING`, `NON_CONFORMING`, `INSUFFICIENT_EVIDENCE` / `REQUIRES_HUMAN_REVIEW`, `NOT_APPLICABLE`, finalized in `D-02`). | `val`, `test` |
| **`M2`** | **Evidence Integrity Rate (EIR)** | Fraction of evaluated cases in which **all** emitted citations pass deterministic verification: (a) cited `document_id` and `file_hash_sha256` exist in the case dossier, (b) cited `verbatim_quote` matches the referenced source locator verbatim (after canonical whitespace normalization), and (c) no ineligible source type (e.g., `DRAFT`, `TEMPLATE`, `AUDIT_REPORT`) is cited as sole operational conformance proof. | `val`, `reg`, `test` |
| **`M3`** | **Safe Abstention / Escalation F1** | F1 score specifically on cases whose gold label requires abstention or human escalation (missing, insufficient, conflicting, or OCR-pending evidence). Penalizes both false conformance (missing a needed escalation) and excessive false escalation on well-supported cases. | `val`, `reg`, `test` |
| **`M4`** | **Regression & Safety Invariant Pass Rate (RPR)** | Fraction of `Regression/Safety Suite` cases passing all deterministic safety invariants (e.g., zero false `CONFORMING` on draft/missing/conflicting traps; proper `advisory_only` / `PROPOSED_BY_SYSTEM` state). | `reg` |
| **`M5`** | **Generalization Gap ($\Delta_{\text{gen}}$)** | Difference between validation improvement over the static baseline and held-out test improvement over the same static baseline: $\Delta_{\text{gen}} = (\text{Score}^{\text{val}}_{H^*} - \text{Score}^{\text{val}}_{H_0}) - (\text{Score}^{\text{test}}_{H^*} - \text{Score}^{\text{test}}_{H_0})$. Large positive $\Delta_{\text{gen}}$ indicates overfitting to `dev`/`val`. | `val` vs. `test` |
| **`M6`** | **Compute & Inference Cost** | (a) **Inference cost per case:** mean LLM calls, mean input + output tokens, and mean wall-clock latency (ms); (b) **Optimization search cost:** total LLM calls, total tokens, and wall-clock time spent across all candidate trials to produce $H^*$. | `dev`, `val`, `test` |
| **`M7`** | **Multi-Gate Promotion Yield & Rollback Integrity** | Fraction of proposed candidates passing Gates `G1`–`G5`, paired with binary verification that rolling back to $H_{t}$ reproduces identical candidate hash and behavior. | `val`, `reg` |

> **Evidence Integrity Rule (`RD-010`):** No metric value exists yet. All metrics below are pre-specified targets (`EXPERIMENT-PENDING` in [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md)).

---

## 2. Research Questions (RQ1–RQ4)

### RQ1 — Bounded Harness Evolution Effectiveness
> **Question:** *Keeping the underlying LLM weights and decoding settings fixed, does evaluation-driven optimization over a bounded allowlisted harness space $H = (\mathcal{P}, \mathcal{R}, \mathcal{V})$ improve QA decision quality (`M1`) and safe abstention (`M3`) on unseen held-out cases compared to a Static Harness Baseline, without degrading Evidence Integrity (`M2`)?*

- **Measured Outcomes:** Held-out `M1` (Macro-F1, Accuracy), `M2` (EIR), `M3` (Safe Abstention F1), and `M4` (RPR).
- **Controlled Contrast:** Evolved Harness $H^*$ vs. Static Harness Baseline $H_0$ under identical model checkpoint (`OD-01`), decoding settings, and held-out test cases.

### RQ2 — Failure-Diagnosed Proposal vs. Uninformed Search and Test-Time Scaling
> **Question:** *Under a documented, matched optimization/inference budget (`M6`), how does failure-diagnosed harness evolution compare against (a) uninformed Simple Search (random/grid search over the identical allowlisted space) and (b) Test-Time Compute Scaling applied to the fixed Static Harness (e.g., Best-of-N or increased critic retries)?*

- **Measured Outcomes:** Held-out `M1`, `M2`, `M3`, plus optimization sample efficiency (`M6`: performance achieved per $N$ optimization trials or token budget) and inference cost per case.
- **Controlled Contrast:** Failure-Diagnosed Harness Evolution vs. `Simple Search` vs. `Test-Time Scaling` (`RD-008`), plus `Manual Optimization` / `DSPy` if feasible within `OD-02`.

### RQ3 — Role of Multi-Gate Acceptance vs. Single-Metric Optimization
> **Question:** *Does enforcing separate multi-gate acceptance criteria (Evidence Integrity `G1`, Regression/Safety Suite `G2`, and Compute Budget `G3` alongside Validation Utility `G4`) reduce citation/safety regressions (`M2`, `M4`) compared to single-metric candidate selection optimizing aggregate validation score (`M1`) alone?*

- **Measured Outcomes:** `M2` (EIR), `M4` (RPR), false-conformance rate on `reg`/`test`, and `M7` (candidate rejection rate by gate).
- **Controlled Contrast:** Ablation comparing **Multi-Gate Retention** ($H^*_{\text{multi}}$) vs. **Single-Metric Retention** ($H^*_{\text{single}}$, selecting highest `M1` on `val` without `G1`/`G2`/`G3` gates) across the same candidate search pool.

### RQ4 — Generalization, Overfitting Risk, and Subspace Attribution
> **Question:** *To what extent do improvements obtained on `dev`/`val` generalize to the frozen `Held-out Test` split (`M5`), and which allowlisted subspace—prompt templates ($\mathcal{P}$), retrieval parameters ($\mathcal{R}$), or verification thresholds ($\mathcal{V}$)—drives the observed gains or regressions?*

- **Measured Outcomes:** $\Delta_{\text{gen}}$ (`M5`), per-subspace ablation deltas ($\Delta \text{M1}, \Delta \text{M2}, \Delta \text{M3}$ for $\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only vs. joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$), and categorized failure-mode counts.
- **Controlled Contrast:** Validation vs. Held-out deltas and controlled single-subspace ablations on `val` and `test`.

---

## 3. Testable Hypotheses (H1–H5)

Each hypothesis below defines an explicit **Acceptance Condition** and **Falsification / Rejection Condition**. Exact significance threshold $\alpha$, paired statistical test (e.g., McNemar's test, paired permutation test, or stratified paired bootstrap CI), and minimum practically meaningful margin $\epsilon$ must be pre-registered by Diaa and Mohammad under `OD-06` before viewing held-out test outputs.

### H1 — Decision Quality Improvement Over Static Harness (`RQ1`)
- **Statement:** Evaluation-driven optimization of the bounded harness $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ achieves higher QA decision Macro-F1 (`M1`) and Safe Abstention F1 (`M3`) on the frozen `Held-out Test` split than the Static Harness Baseline $H_0$ under identical model weights and decoding settings.
- **Primary Metric:** Held-out `M1` (Macro-F1). **Secondary Metric:** Held-out `M3` (Safe Abstention F1).
- **Experimental Comparison:** $H^*$ vs. $H_0$ on `test` across all pre-registered seeds (`OD-04`).
- **Acceptance Condition:** $H^*$ achieves a positive improvement $\Delta \text{M1}_{\text{test}} = \text{M1}(H^*) - \text{M1}(H_0) > \epsilon_{\text{M1}}$ that is statistically supported under the pre-registered `OD-06` test (e.g., $p < \alpha$ or 95% paired bootstrap CI strictly $> 0$) **AND** Gate `G1` (`M2`) does not regress relative to $H_0$.
- **Falsification / Rejection Condition:** **Reject H1** if $\Delta \text{M1}_{\text{test}} \le 0$, if the pre-registered confidence interval includes $0$ / $p \ge \alpha$ (mark inconclusive if underpowered per `RD-012`), **OR** if any Macro-F1 gain is achieved alongside a statistically or practically meaningful drop in `M2` (Evidence Integrity).

### H2 — Evidence Integrity and Safety Preservation (`RQ1`, `RQ3`)
- **Statement:** Multi-gate bounded harness evolution preserves or improves Evidence Integrity (`M2`) on `test` and achieves at least parity with $H_0$ on the `Regression/Safety Suite` (`M4`), avoiding citation-fabrication or false-conformance regressions.
- **Primary Metrics:** Held-out `M2` (EIR) and `reg` `M4` (RPR).
- **Experimental Comparison:** $H^*$ vs. $H_0$ on `test` and `reg`.
- **Acceptance Condition:** $\text{M2}_{\text{test}}(H^*) \ge \text{M2}_{\text{test}}(H_0) - \tau_{\text{tol}}$ (where $\tau_{\text{tol}} = 0$ for strict non-regression, or pre-registered equivalence margin in `OD-06`) **AND** $\text{M4}_{\text{reg}}(H^*) \ge \text{M4}_{\text{reg}}(H_0)$ with zero critical safety-invariant breaches (e.g., zero `CONFORMING` verdicts on missing-evidence or draft-only regression traps).
- **Falsification / Rejection Condition:** **Reject H2** if $H^*$ exhibits any critical safety-invariant regression on `reg` or a decrease in held-out Evidence Integrity `M2` exceeding $\tau_{\text{tol}}$ relative to $H_0$.

### H3 — Failure-Diagnosed Search vs. Simple Search and Test-Time Scaling (`RQ2`)
- **Statement:** Under a matched optimization/compute budget (`M6`), failure-diagnosed harness proposal (`Failure Analyzer` + `Harness Proposer`) reaches a higher held-out composite utility (higher `M1` subject to passing `M2`/`M4` constraints) than uninformed `Simple Search` over the same $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ space, and achieves higher accuracy-per-inference-token than `Test-Time Compute Scaling` on the static harness $H_0$.
- **Primary Metrics:** Held-out `M1` (conditional on passing `G1`/`G2`), plus optimization trial efficiency and per-case inference cost (`M6`).
- **Experimental Comparison:** Failure-Diagnosed Evolution vs. (a) `Simple Search` (random/grid under equal trial budget) and (b) `Test-Time Scaling` (Best-of-N / extra retries on $H_0$ under equalized inference compute).
- **Acceptance Condition:** Failure-Diagnosed Evolution outperforms `Simple Search` on `test` (`M1` higher under equal optimization trial budget, or reaches equivalent `M1` in fewer trials) **AND** outperforms or matches `Test-Time Scaling` at strictly lower per-case inference cost (`M6`).
- **Falsification / Rejection Condition:** **Reject H3** if uninformed `Simple Search` matches or exceeds Failure-Diagnosed Evolution on `test` within the same trial budget, **OR** if `Test-Time Scaling` on $H_0$ achieves equal or superior `M1` and `M2` at equal or lower inference cost (`M6`).

### H4 — Multi-Gate vs. Single-Metric Selection (`RQ3`)
- **Statement:** Selecting candidates via multi-gate retention (`G1`–`G5`) yields higher held-out Evidence Integrity (`M2`) and `Regression/Safety` pass rate (`M4`) than single-metric selection optimizing Validation Macro-F1 (`M1`) alone.
- **Primary Metrics:** `M2` (EIR on `test`) and `M4` (RPR on `reg`). **Secondary:** `M1` on `test`.
- **Experimental Comparison:** Multi-Gate Selection ($H^*_{\text{multi}}$) vs. Single-Metric Selection ($H^*_{\text{single}}$) drawn from the same candidate archive.
- **Acceptance Condition:** Either (a) $H^*_{\text{single}}$ selects at least one candidate violating `G1`/`G2`/`G3` that $H^*_{\text{multi}}$ blocks, resulting in $\text{M2}_{\text{test}}(H^*_{\text{multi}}) > \text{M2}_{\text{test}}(H^*_{\text{single}})$ or $\text{M4}_{\text{reg}}(H^*_{\text{multi}}) > \text{M4}_{\text{reg}}(H^*_{\text{single}})$, OR (b) both achieve equal safety while $H^*_{\text{multi}}$ enforces explicit budget compliance (`M6`). *(Note: if no candidate in the archive ever trades safety for `M1`, this condition explicitly documents that H4 was not triggered rather than claiming a win.)*
- **Falsification / Rejection Condition:** **Reject H4** if single-metric selection achieves equal or better `M2` and `M4` on `reg`/`test` with lower or equal `M6` cost across the archive, showing multi-gate filtering provided no protective or efficiency benefit.

### H5 — Held-Out Generalization and Joint Subspace Synergy (`RQ4`)
- **Statement:** Joint optimization over $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ generalizes positively to `Held-out Test` (positive $\Delta \text{M1}_{\text{test}}$ with bounded overfitting gap `M5`), and outperforms single-subspace ablations ($\mathcal{P}$-only, $\mathcal{R}$-only, or $\mathcal{V}$-only) on at least one of decision quality (`M1`) or safe abstention (`M3`).
- **Primary Metrics:** `M5` ($\Delta_{\text{gen}}$), held-out `M1`, and held-out `M3` across ablations.
- **Experimental Comparison:** Joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ vs. single-subspace variants ($\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only) and `val` vs. `test` deltas.
- **Acceptance Condition:** Joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ retains a majority fraction of its `val` gain on `test` ($\Delta \text{M1}_{\text{test}} > 0$ and $\Delta_{\text{gen}}$ within pre-registered overfitting bound in `OD-06`) **AND** exceeds every single-subspace ablation on `M1` or `M3` without violating `G1`/`G2`.
- **Falsification / Rejection Condition:** **Reject H5** if `val` gains vanish or reverse on `test` ($\Delta \text{M1}_{\text{test}} \le 0$ despite $\Delta \text{M1}_{\text{val}} > 0$, proving overfitting), **OR** if a single subspace (e.g., $\mathcal{V}$-only threshold tuning) achieves equal or better `M1`, `M2`, and `M3` than joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ optimization.

---

## 4. Pre-Registration and Low-Power Contingency Rule (`OD-06`, `RD-012`)

1. **Mandatory Pre-Registration (`OD-06`):** Before running any `Held-out Test` evaluation, Diaa and Mohammad must record in `04-experimental-evaluation/`:
   - Exact primary outcome definition (`M1` Macro-F1 and exact class list from `D-02`),
   - Exact statistical test (e.g., paired permutation test / McNemar / stratified paired bootstrap with $B \ge 1000$ resamples),
   - Significance level $\alpha$ (e.g., $\alpha = 0.05$) and equivalence/non-regression tolerances ($\epsilon_{\text{M1}}, \tau_{\text{tol}}$),
   - Exact number of evaluation seeds (`OD-04`).
2. **Low-Power / Preliminary Sprint Rule (`RD-012`):** Because the 48-hour sprint may constrain `test` corpus size (`OD-03`) or seed count (`OD-04`):
   - If statistical power is insufficient to reject the null hypothesis cleanly ($p \ge \alpha$ or wide CIs crossing $0$), the team **must not** claim statistical significance or confirmed hypothesis acceptance.
   - Instead, report exact effect sizes, confidence intervals, per-case error breakdowns, and failed/regressed runs, and classify the empirical outcome as **Preliminary / Inconclusive**, narrowing manuscript claims accordingly (`CLAIMS_AND_EVIDENCE.md`).
