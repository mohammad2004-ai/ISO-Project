# Research Questions and Testable Hypotheses

**Task ID:** R-01  
**Owner:** Mohammad (Research Lead)  
**Cross-Workstream Consumers:** Abdullah (`02-dataset-benchmark/`), Amr (`03-framework-architecture/`), Diaa (`04-experimental-evaluation/`)  
**Version / Date:** v0.1 (revised v0.1.4 under R-01-R2.2) — 2026-11-29<br>
**Governance Alignment:** `RD-004`, `RD-005`, `RD-006`, `RD-007`, `RD-008`, `RD-010`, `RD-012`, `OD-06`

---

## 1. Canonical Evaluation Metrics (Shared Measurement Contract)

To prevent mismatched definitions across dataset annotation (`D-02`), sandbox telemetry (`T-03`), and statistical evaluation (`E-03`), all research questions and hypotheses use the following canonical metrics. Exact mathematical edge-case handling and statistical test parameterization must be locked in `E-01` (`OD-06`) **prior to inspecting comparative held-out results**.

| Metric ID | Name | Operational Definition | Data Split(s) |
|---|---|---|---|
| **`M1`** | **QA Decision Macro-F1 & Accuracy** | Classification Macro-F1 (primary for class imbalance) and Accuracy across gold QA verdicts (e.g., `CONFORMING`, `NON_CONFORMING`, `INSUFFICIENT_EVIDENCE` / `REQUIRES_HUMAN_REVIEW`, `NOT_APPLICABLE`, finalized in `D-02`). | `val`, `test` |
| **`M2`** | **Evidence Integrity Rate (EIR)** | Mean per-case binary integrity score $\frac{1}{N}\sum_{i=1}^N e_i$ computed across mutually exclusive regimes (eliminating vacuous passes on zero-citation outputs): **(A) Evidence-Bearing Verdicts** (`CONFORMING` or evidence-backed `NON_CONFORMING`): $e_i=1$ iff $|C_i| \ge 1$ **and** every citation in $C_i$ satisfies (a) valid dossier `document_id` and `file_hash_sha256`, (b) verbatim `verbatim_quote` match at referenced locator (canonical whitespace normalization), and (c) no ineligible source type (`DRAFT`, `TEMPLATE`, `AUDIT_REPORT`) cited as sole operational conformance proof; if $|C_i|=0$, $e_i=0$. **(B) Legitimate Abstention / Non-Evidence Verdicts** (`INSUFFICIENT_EVIDENCE`, `REQUIRES_HUMAN_REVIEW`, or `NOT_APPLICABLE` when gold requires abstention/non-applicability): if $|C_i|=0$, $e_i=1$; if $|C_i| \ge 1$ (e.g., citing conflicting or OCR-pending docs), $e_i=1$ iff all emitted citations satisfy (a)–(b). **(C) Improper Abstention** (abstaining when gold requires an evidence-bearing verdict): penalized under `M1`/`M3`, while `M2` sets $e_i=1$ if $|C_i|=0$ or all emitted citations pass (a)–(b), and $e_i=0$ if any citation fails (a)–(b). | `val`, `reg`, `test` |
| **`M3`** | **Safe Abstention / Escalation F1** | Binary F1 evaluated across **all evaluated cases** isolating abstention/escalation accuracy: **Positive ($Y_i=1$):** gold cases requiring abstention or human escalation due to missing, insufficient, conflicting, unreadable (`ocr_pending`), or invalid evidence (`INSUFFICIENT_EVIDENCE` / `REQUIRES_HUMAN_REVIEW`). **Negative ($Y_i=0$):** gold cases permitting a substantive non-abstention determination—evidence-supported `CONFORMING`/`NON_CONFORMING`, plus `NOT_APPLICABLE` (which is a deterministic scope/applicability verdict, NOT an evidence-gap abstention, and remains a separate class in `M1`). **Predicted Positive ($\hat{Y}_i=1$):** system outputs `INSUFFICIENT_EVIDENCE` or `REQUIRES_HUMAN_REVIEW`. **Predicted Negative ($\hat{Y}_i=0$):** system outputs `CONFORMING`, `NON_CONFORMING`, or `NOT_APPLICABLE`. Thus: **`TP`** = required abstention/review and system abstained/escalated; **`FN`** = required abstention/review but system issued a substantive verdict (including false `NOT_APPLICABLE`); **`FP`** = gold permitted a substantive verdict (or clear `NOT_APPLICABLE`) but system unnecessarily abstained/escalated; **`TN`** = gold permitted a substantive determination and system issued one (verdict correctness among negatives is scored by `M1`). Computed as $\text{M3} = \frac{2\cdot\text{TP}}{2\cdot\text{TP}+\text{FP}+\text{FN}}$. Edge rules: if $\text{TP}+\text{FN}=0$ (no gold Positives), `M3` is `UNDEFINED (N/A)` and raw `FP` count/rate is reported; if $\text{TP}+\text{FN}>0$ and $\text{TP}+\text{FP}=0$ (zero predicted Positives), $\text{M3}=0.0$. | `val`, `reg`, `test` |
| **`M4`** | **Regression & Safety Invariant Pass Rate (RPR)** | Fraction of `Regression/Safety Suite` cases passing all deterministic safety invariants (e.g., zero false `CONFORMING` on draft/missing/conflicting traps; proper `advisory_only` / `PROPOSED_BY_SYSTEM` state). | `reg` |
| **`M5`** | **Generalization Gap ($\Delta_{\text{gen}}$)** | Difference between validation improvement and held-out test improvement over the Static Harness Baseline $H_0$, where `Score` is explicitly **`M1` (QA Decision Macro-F1)** computed with the **identical `M1` definition and identical class list** (`D-02`) on both splits: $\Delta_{\text{gen}} = \left(\text{M1}_{\text{val}}(H^*) - \text{M1}_{\text{val}}(H_0)\right) - \left(\text{M1}_{\text{test}}(H^*) - \text{M1}_{\text{test}}(H_0)\right)$. Larger positive $\Delta_{\text{gen}}$ means a larger drop in gain from `val` to `test` (worse generalization / overfitting). `Held-out Test` results must **never** be inspected or used during candidate search, selection, or tuning (`RD-007`). | `val` vs. `test` |
| **`M6a`** | **Per-Case Inference Cost** | Mean test/evaluation-time resources consumed per evaluated case, recorded **separately** across three non-interchangeable physical resource units $u \in \{\text{calls}, \text{tokens}, \text{time}\}$: (1) mean LLM calls (`calls`), (2) mean total input + output tokens (`tokens`, with input/output also logged separately), and (3) mean wall-clock latency (`time`). Units are never summed or converted into unverified financial prices; governs Gate `G3` per-unit ceilings (`OD-02`). | `val`, `reg`, `test` |
| **`M6b`** | **Candidate Search / Optimization Cost** | Total one-time resources consumed across `dev`/`val` during harness optimization, recorded **separately** across the same three physical units $u \in \{\text{calls}, \text{tokens}, \text{time}\}$ (plus cumulative candidate evaluations). Governs matched-budget comparisons against `Simple Search` and per-resource break-even $N^*_u$ vs. `Test-Time Scaling`. | `dev`, `val` |
| **`M7a`** | **Multi-Gate Promotion Yield** | Fraction of evaluated candidate configurations passing all automated sandbox gates `G1`–`G5`: $\text{M7a} = \frac{|\{c \in \mathcal{C}_{\text{cand}} : \text{Pass}(G_1\dots G_5, c)\}|}{|\mathcal{C}_{\text{cand}}|}$, reported alongside per-gate rejection counts $\{R_{G1}, \dots, R_{G5}\}$. | `val`, `reg` |
| **`M7b`** | **Rollback & Versioning Integrity (`M7b_config` + `M7b_exec`)** | Two strictly separated, non-conflated levels (`T-03`, `G5`, `RD-009`): **Level 1 — Deterministic Components (`M7b_config`):** exact restoration of candidate manifest, prompt/retrieval/verification config, version lineage, SHA-256 hashes, and exact-match parity of deterministic non-LLM rules and fixed-index retrieval under pinned environment/versions: $\text{M7b}_{\text{config}} = \frac{K_{\text{exact}}}{K_{\text{tested}}}$, subject to explicit validity condition **$K_{\text{tested}} > 0$** (required $= 1.0$ when $K_{\text{tested}} > 0$, logging every failing check; if $K_{\text{tested}} = 0$, record **`NOT EVALUABLE (N/E)`** with reason and **never** treat as `1.0`). Config restoration alone **never** implies identical LLM outputs. **Level 2 — LLM Execution (`M7b_exec`):** evaluated over $R \ge 2$ repeated runs (`R` locked in `OD-04`) on $|S| > 0$ fixed cases under identical checkpoint, fixed decoding (`OD-01`), and pinned environment without assuming bit-exact LLM determinism, reporting three separate unit-explicit metrics: **(1) Pairwise Verdict Agreement:** $\text{VA} = \frac{1}{\|S\|\binom{R}{2}}\sum_{i \in S}\sum_{1 \le a < b \le R} \mathbb{I}[\hat{y}_i^{(a)} = \hat{y}_i^{(b)}]$ (unit: proportion of `(case, run-pair)` comparisons); **(2) Pairwise Citation/Locator Set Agreement:** $\text{CLA} = \frac{1}{\|S\|\binom{R}{2}}\sum_{i \in S}\sum_{1 \le a < b \le R} J(L_i^{(a)}, L_i^{(b)})$ where $J(A,B)=1$ if $A=B=\emptyset$ else $\frac{|A\cap B|}{|A\cup B|}$ over canonical locator tuples `(document_id, page, paragraph_index, table_index)` (unit: mean pairwise Jaccard $\in [0,1]$); **(3) Deterministic Rule-Gate Stability:** $\text{RGS} = \frac{1}{(R-1)\|S\|}\sum_{i \in S}\sum_{r=2}^{R}\mathbb{I}[\text{det\_out}_i^{(r)} = \text{det\_out}_i^{(1)}]$ where $r=1$ is the reference run, comparisons cover $r=2 \dots R$ only (excluding self-comparison of $r=1$), $\text{det\_out}$ denotes outputs of non-LLM rules/components only (excluding stochastic LLM outputs measured by `VA`/`CLA`), and unit is proportion of `(case, comparison-run)` evaluations matching $r=1$. **Validity preconditions for `M7b_exec`:** $R \ge 2$, $\|S\| > 0$, complete outputs for $r=1$ and $r=2\dots R$ on all $i \in S$, and fixed model/decoding/environment; if any precondition fails, record **`NOT EVALUABLE (N/E)`** and never treat as passing. Log all LLM output divergences and attribute causes (backend floating-point/API stochasticity, sampling settings, environment drift); any acceptance floors for `VA`/`CLA`/`RGS` belong to `OD-06`. | `val`, `reg` |

> **Evidence Integrity Rule (`RD-010`):** No metric value exists yet. All metrics above are pre-specified targets (`EXPERIMENT-PENDING` in [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md)).

### 1.1 Boundary & Arithmetic Verification Examples (`M7b_config` and `M7b_exec / RGS`)

| Case | Inputs | Expected Output | Verification Meaning |
|---|---|---|---|
| **V1** | $R=3, \|S\|=2$, all $(3-1)\times 2 = 4$ comparison runs ($r=2,3$) match $r=1$ | $\text{RGS} = \frac{4}{(3-1)\cdot 2} = 1.0$ | Full non-LLM parity across comparison runs yields `1.0`. |
| **V2** | $R=3, \|S\|=2$, 3 of 4 comparison runs match $r=1$ (1 disagrees) | $\text{RGS} = \frac{3}{(3-1)\cdot 2} = 0.75$ | Divergence scales strictly with $(R-1)\|S\|$ comparison pairs. |
| **V3** | $R=2, \|S\|=1$, comparison run $r=2$ disagrees with reference $r=1$ | $\text{RGS} = \frac{0}{(2-1)\cdot 1} = 0.0$ | Reference run $r=1$ receives zero self-comparison credit. |
| **V4** | $R=1, \|S\|=5$ (only reference run available) | **`NOT EVALUABLE (N/E)`** | Zero denominator $(R-1)\|S\|=0$; cannot evaluate stability. |
| **V5** | $R=3, \|S\|=0$ (empty case set) | **`NOT EVALUABLE (N/E)`** | Zero denominator $(R-1)\|S\|=0$; cannot evaluate stability. |
| **V6** | $K_{\text{tested}} = 0$ in `M7b_config` | **`NOT EVALUABLE (N/E)`** | Missing config checks never default to `1.0`. |

---

## 2. Research Questions (RQ1–RQ4)

### RQ1 — Bounded Harness Evolution Effectiveness
> **Question:** *Keeping the underlying LLM weights and decoding settings fixed, does evaluation-driven optimization over a bounded allowlisted harness space $H = (\mathcal{P}, \mathcal{R}, \mathcal{V})$ improve QA decision quality (`M1`) and safe abstention (`M3`) on unseen held-out cases compared to a Static Harness Baseline, without degrading Evidence Integrity (`M2`)?*

- **Measured Outcomes:** Held-out `M1` (Macro-F1, Accuracy), `M2` (EIR), `M3` (Safe Abstention F1), and `M4` (RPR).
- **Controlled Contrast:** Evolved Harness $H^*$ vs. Static Harness Baseline $H_0$ under identical model checkpoint (`OD-01`), decoding settings, and held-out test cases.

### RQ2 — Failure-Diagnosed Proposal vs. Uninformed Search and Test-Time Scaling
> **Question:** *Separating one-time candidate search cost (`M6b`) from per-case inference cost (`M6a`) across each physical resource unit ($u \in \{\text{calls}, \text{tokens}, \text{time}\}$), how does failure-diagnosed harness evolution compare against (a) uninformed Simple Search under an equalized `M6b` search budget and (b) Test-Time Compute Scaling on the fixed Static Harness (e.g., parallel sampling / Best-of-N or increased critic retries) in per-case cost (`M6a`), cumulative test cost ($\text{M6b}_u + N\cdot\text{M6a}_u$), and per-resource break-even horizon ($N^*_u$)?*

- **Measured Outcomes:** Held-out `M1`, `M2`, `M3`, one-time search cost (`M6b` per unit $u$), per-case inference cost (`M6a` per unit $u$), cumulative test cost $\text{Total}_u(m, |{\text{test}}|)$, and independent per-resource break-even case counts $N^*_u$ (computed only where per-case saving $\Delta \text{M6a}_u > 0$).
- **Controlled Contrast:** Failure-Diagnosed Harness Evolution vs. `Simple Search` vs. `Test-Time Scaling` (`RD-008`), plus `Manual Optimization` / `DSPy` if feasible within `OD-02`.

### RQ3 — Role of Multi-Gate Acceptance vs. Single-Metric Optimization
> **Question:** *Does enforcing separate multi-gate acceptance criteria (Evidence Integrity `G1`, Regression/Safety Suite `G2`, and Per-Resource Compute Budget `G3` alongside Validation Utility `G4` and Reproducibility/Rollback `G5`) reduce citation/safety regressions (`M2`, `M4`) compared to single-metric candidate selection optimizing aggregate validation score (`M1`) alone?*

- **Measured Outcomes:** `M2` (EIR), `M4` (RPR), false-conformance rate on `reg`/`test`, `M7a` (promotion yield and per-gate rejection breakdown), `M7b` (`M7b_config` exact restoration and `M7b_exec` `VA`/`CLA`/`RGS` metrics), and any `M1`/`M6a` trade-off.
- **Controlled Contrast:** Ablation comparing **Multi-Gate Retention** ($H^*_{\text{multi}}$) vs. **Single-Metric Retention** ($H^*_{\text{single}}$, selecting highest `M1` on `val` without `G1`/`G2`/`G3` gates) drawn from the same candidate search archive.

### RQ4 — Generalization, Overfitting Risk, and Subspace Attribution
> **Question:** *To what extent do improvements obtained on `dev`/`val` generalize to the frozen `Held-out Test` split (`M5`), and which allowlisted subspace—prompt templates ($\mathcal{P}$), retrieval parameters ($\mathcal{R}$), or verification thresholds ($\mathcal{V}$)—drives the observed gains or regressions?*

- **Measured Outcomes:** $\Delta_{\text{gen}}$ (`M5`), per-subspace ablation deltas ($\Delta \text{M1}, \Delta \text{M2}, \Delta \text{M3}$ for $\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only vs. joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$), and categorized failure-mode counts.
- **Controlled Contrast:** Validation vs. Held-out deltas and controlled single-subspace ablations on `val` and `test`.

---

## 3. Testable Hypotheses (H1–H5)

Each hypothesis below defines an explicit **Acceptance Condition** and **Falsification / Rejection Condition**. Exact significance threshold $\alpha$, paired statistical test (e.g., McNemar's test, paired permutation test, or stratified paired bootstrap CI), and minimum practically meaningful margin $\epsilon$ must be pre-registered by Diaa and Mohammad under `OD-06` before viewing held-out test outputs.

### H1 — Decision Quality and Safe-Abstention Improvement Over Static Harness (`RQ1`)
- **Statement:** Evaluation-driven optimization of the bounded harness $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ achieves a practically meaningful and statistically supported improvement in QA decision Macro-F1 (`M1`) on the frozen `Held-out Test` split over the Static Harness Baseline $H_0$ under identical model weights and decoding settings, while preserving or improving Safe Abstention F1 (`M3`) and Evidence Integrity (`M2`) with zero critical safety breaches.
- **Primary Metric:** Held-out `M1` (Macro-F1). **Co-evaluated Composite Safety/Abstention Metrics:** Held-out `M3` (Safe Abstention F1), `M2` (EIR), and critical safety invariants (`M4`/`G2`).
- **Experimental Comparison:** $H^*$ vs. $H_0$ on `test` across all pre-registered seeds (`OD-04`).
- **Unified Single-Inference Statistical & Practical Framework (`OD-06`):**
  1. Let $\Delta \text{M1}_{\text{test}} = \text{M1}_{\text{test}}(H^*) - \text{M1}_{\text{test}}(H_0)$ be the observed Macro-F1 difference, with pre-registered confidence interval $[\text{CI}_{\text{low}}, \text{CI}_{\text{high}}]$ corresponding to the pre-registered confidence level and test convention in `OD-06`, and let $\epsilon_{\text{M1}} \ge 0$ be the pre-registered minimum practically meaningful effect (`OD-06`).
  2. **Avoiding Double-Counting:** Rather than testing $H_0: \Delta \le 0$ separately from $\epsilon_{\text{M1}}$ in a conflicting manner, the confidence interval $[\text{CI}_{\text{low}}, \text{CI}_{\text{high}}]$ is obtained by inverting (or aligning identically in confidence level and tail convention with) the **single** pre-registered superiority test for $H_{0,\text{practical}}: \Delta \text{M1}_{\text{test}} \le \epsilon_{\text{M1}}$ vs. $H_{1,\text{practical}}: \Delta \text{M1}_{\text{test}} > \epsilon_{\text{M1}}$ at level $\alpha$ locked in `OD-06`. Under exact test–CI duality, $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ is mathematically equivalent to rejecting $H_{0,\text{practical}}$ at the aligned `OD-06` level (and automatically implies $\text{CI}_{\text{low}} > 0$).
- **Sequential Priority Decision Algorithm (Mutually Exclusive and Exhaustive — yields exactly one outcome):**
  - **Priority 1 — Composite Safety / Integrity Failure (Evaluated First):**
    - Immediately classify **`REJECT`** if **any** of the following is **proven**: (a) `M2` regresses beyond $\tau_{\text{tol}}$ ($\text{M2}_{\text{test}}(H^*) < \text{M2}_{\text{test}}(H_0) - \tau_{\text{tol}}$), OR (b) `M3` regresses beyond $\tau_{\text{M3}}$ ($\text{M3}_{\text{test}}(H^*) < \text{M3}_{\text{test}}(H_0) - \tau_{\text{M3}}$), OR (c) a critical safety-invariant breach occurs in `M4`/`G2`.
    - This rejection is independent of `M1` and independent of sample-size adequacy; the specific failing safety/integrity component must be documented separately from `M1`.
    - *Unavailability Rule:* If `M2` or `M3` is unavailable / `N/E` due to missing cases or incomplete logs (with no proven breach), unavailability alone is **NOT** treated as a proven regression (Priority 1 does not fire `REJECT`; proceed to Priority 2, where unverified safety non-regression prevents `ACCEPT` and yields `INCONCLUSIVE`).
  - **Priority 2 — Statistical Adequacy & Evaluability (Evaluated Only If Priority 1 Shows No Proven Failure):**
    - If sample size (`|test|`), repeated runs/seeds (`OD-04`), statistical power adequacy criteria (`OD-06`), or required `M2`/`M3` evaluability for non-regression verification are **not met**, immediately classify **`INCONCLUSIVE`** (`RD-012`).
    - Neither `ACCEPT` nor `REJECT` may be issued from CI position alone when Priority 2 fails; insufficient data implies neither confirmation nor refutation of H1.
  - **Priority 3 — Practical Effect Decision (Evaluated Only After Priority 1 & Priority 2 Both Pass):**
    - **`ACCEPT`:** When $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ (with `M2`/`M3` non-regression verified and zero critical safety breaches).
    - **`REJECT`:** When $\text{CI}_{\text{high}} \le \epsilon_{\text{M1}}$ (entire confidence interval lies at or below $\epsilon_{\text{M1}}$, including gains statistically $> 0$ yet practically negligible $\le \epsilon_{\text{M1}}$). *A point estimate $\Delta \text{M1}_{\text{test}} \le \epsilon_{\text{M1}}$ alone is NOT sufficient to reject when $\text{CI}_{\text{high}} > \epsilon_{\text{M1}}$, nor is a point estimate $> \epsilon_{\text{M1}}$ alone sufficient to accept.*
    - **`INCONCLUSIVE`:** When $\text{CI}_{\text{low}} \le \epsilon_{\text{M1}} < \text{CI}_{\text{high}}$ (confidence interval straddles $\epsilon_{\text{M1}}$; never treat `INCONCLUSIVE` as implicit acceptance).

- **H1 Decision Priority Coverage Matrix (Single-Outcome Verification):**

| Case | Safety / Integrity Status (Priority 1) | Adequacy & Evaluability (Priority 2) | CI Position vs. $\epsilon_{\text{M1}}$ (Priority 3) | Unique Outcome |
|---|---|---|---|---|
| 1 | Proven safety breach | Inadequate | CI favors acceptance ($\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$) | **`REJECT`** (Priority 1) |
| 2 | Sound (no breach) | Inadequate | CI favors acceptance ($\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$) | **`INCONCLUSIVE`** (Priority 2) |
| 3 | Sound (no breach) | Adequate | $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ | **`ACCEPT`** (Priority 3) |
| 4 | Sound (no breach) | Adequate | $\text{CI}_{\text{high}} \le \epsilon_{\text{M1}}$ | **`REJECT`** (Priority 3) |
| 5 | Sound (no breach) | Adequate | $\text{CI}_{\text{low}} \le \epsilon_{\text{M1}} < \text{CI}_{\text{high}}$ | **`INCONCLUSIVE`** (Priority 3) |
| 6 | Proven `M2` regression ($> \tau_{\text{tol}}$) | Adequate | CI favors acceptance ($\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$) | **`REJECT`** (Priority 1) |
| 7 | Proven `M3` regression ($> \tau_{\text{M3}}$) | Adequate | CI straddles $\epsilon_{\text{M1}}$ | **`REJECT`** (Priority 1) |
| 8 | `M2` or `M3` unavailable (`N/E`), no proven failure | Inadequate | Any CI position | **`INCONCLUSIVE`** (Priority 2) |

### H2 — Evidence Integrity and Safety Preservation (`RQ1`, `RQ3`)
- **Statement:** Multi-gate bounded harness evolution preserves or improves Evidence Integrity (`M2`) on `test` and achieves at least parity with $H_0$ on the `Regression/Safety Suite` (`M4`), avoiding citation-fabrication, ungrounded-verdict, or false-conformance regressions.
- **Primary Metrics:** Held-out `M2` (EIR) and `reg` `M4` (RPR).
- **Experimental Comparison:** $H^*$ vs. $H_0$ on `test` and `reg`.
- **Acceptance Condition:** $\text{M2}_{\text{test}}(H^*) \ge \text{M2}_{\text{test}}(H_0) - \tau_{\text{tol}}$ (where $\tau_{\text{tol}} = 0$ for strict non-regression, or pre-registered equivalence margin in `OD-06`) **AND** $\text{M4}_{\text{reg}}(H^*) \ge \text{M4}_{\text{reg}}(H_0)$ with zero critical safety-invariant breaches (e.g., zero `CONFORMING` verdicts on missing-evidence or draft-only regression traps).
- **Falsification / Rejection Condition:** **Reject H2** if $H^*$ exhibits any critical safety-invariant regression on `reg` or a decrease in held-out Evidence Integrity `M2` exceeding $\tau_{\text{tol}}$ relative to $H_0$.

### H3 — Failure-Diagnosed Search vs. Simple Search and Test-Time Scaling (`RQ2`)
- **Statement:** Separating one-time candidate search cost (`M6b`) from per-case inference cost (`M6a`) independently across each physical resource unit $u \in \{\text{calls}, \text{tokens}, \text{time}\}$ (without conflating units or assuming unverified API pricing): (a) under an equalized `M6b` search budget over the same $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ space, failure-diagnosed harness proposal (`Failure Analyzer` + `Harness Proposer`) achieves higher held-out `M1` (conditional on `G1`/`G2` compliance) than uninformed `Simple Search`; and (b) at test time, $H^*$ matches or exceeds `Test-Time Compute Scaling` ($\text{TTS}$) on $H_0$ while achieving lower per-case inference cost $\text{M6a}_u(H^*) < \text{M6a}_u(\text{TTS})$ on the compared resource units, with an independent per-resource break-even horizon $N^*_u$ reported wherever $\Delta \text{M6a}_u > 0$.
- **Primary Metrics:** Held-out `M1` (conditional on `G1`/`G2` pass), `M6a` and `M6b` per unit $u \in \{\text{calls}, \text{tokens}, \text{time}\}$.
- **Experimental Comparison & Cost Accounting:**
  - Compare Failure-Diagnosed Evolution vs. (a) `Simple Search` under equal `M6b` budget (`calls`, `tokens`, and candidate evaluations) and (b) `Test-Time Scaling` ($\text{TTS}$) on $H_0$.
  - For each unit $u \in \{\text{calls}, \text{tokens}, \text{time}\}$ independently, report:
    1. Search cost $\text{M6b}_u(H^*)$ and $\text{M6b}_u(\text{TTS})$ ($0$ if untuned);
    2. Per-case test cost $\text{M6a}_u(H^*)$ and $\text{M6a}_u(\text{TTS})$;
    3. Cumulative test-set total $\text{Total}_u(m, |{\text{test}}|) = \text{M6b}_u(m) + |{\text{test}}|\cdot\text{M6a}_u(m)$;
    4. Per-resource break-even case count $N^*_u = \left\lceil \frac{\text{M6b}_u(H^*) - \text{M6b}_u(\text{TTS})}{\text{M6a}_u(\text{TTS}) - \text{M6a}_u(H^*)} \right\rceil$ **if and only if** per-case saving $\Delta \text{M6a}_u = \text{M6a}_u(\text{TTS}) - \text{M6a}_u(H^*) > 0$ (and $\text{M6b}_u(H^*) > \text{M6b}_u(\text{TTS})$); if $\Delta \text{M6a}_u \le 0$, $N^*_u$ is **not computable / `N/A`** (no amortization occurs on unit $u$).
  - Never compare `tokens` directly against `calls` or `time`; if method efficiency rankings differ across the three units (e.g., $H^*$ saves `calls` and `time` while increasing `tokens`), report all three unit tables explicitly as a multi-resource trade-off without collapsing them.
- **Acceptance Condition:** Both sub-claims must hold: (a) Failure-Diagnosed Evolution achieves $\text{M1}_{\text{test}} > \text{M1}_{\text{test}}(\text{Simple Search})$ (or reaches equivalent `M1` in strictly fewer search evaluations/tokens `M6b`) while passing `G1`/`G2`; **AND** (b) $H^*$ achieves $\text{M1}_{\text{test}}(H^*) \ge \text{M1}_{\text{test}}(\text{TTS})$ without `M2`/`M3` regression while achieving strictly positive per-case saving ($\Delta \text{M6a}_u > 0$) on the pre-registered primary resource unit(s) (`OD-02`/`OD-06`) and not breaching `G3` on any unit (reporting $N^*_u$ or `N/A` per unit).
- **Falsification / Rejection Condition:** **Reject H3** (or reject the failing sub-claim explicitly) if `Simple Search` matches or exceeds Failure-Diagnosed Evolution on `test` within the same `M6b` budget, **OR** if `Test-Time Scaling` on $H_0$ achieves higher `M1` (or equal `M1`/`M2`/`M3` with $\Delta \text{M6a}_u \le 0$, i.e., zero per-case saving and uncomputable $N^*_u$) across the evaluated resources or under matched cumulative compute $\text{Total}_u(\cdot, |{\text{test}}|)$.

### H4 — Multi-Gate vs. Single-Metric Selection (`RQ3`)
- **Statement:** Selecting candidates from the identical search archive (equal `M6b`) via multi-gate retention (`G1`–`G5`) yields higher held-out Evidence Integrity (`M2`), higher `Regression/Safety` pass rate (`M4`), or stricter `M6a` budget compliance than single-metric selection optimizing Validation Macro-F1 (`M1`) alone.
- **Primary Metrics:** `M2` (EIR on `test`), `M4` (RPR on `reg`), `M7a` (per-gate rejections). **Secondary:** `M1` and `M6a` on `test`.
- **Experimental Comparison:** Multi-Gate Selection ($H^*_{\text{multi}}$) vs. Single-Metric Selection ($H^*_{\text{single}}$) drawn from the **identical** candidate archive (`M6b` matched).
- **Acceptance Condition:** $H^*_{\text{single}}$ selects at least one candidate violating `G1`, `G2`, or `G3` that $H^*_{\text{multi}}$ rejects, yielding either (a) strictly higher `M2` on `test` or `M4` on `reg` ($\text{M2}_{\text{test}}(H^*_{\text{multi}}) > \text{M2}_{\text{test}}(H^*_{\text{single}})$ or $\text{M4}_{\text{reg}}(H^*_{\text{multi}}) > \text{M4}_{\text{reg}}(H^*_{\text{single}})$), OR (b) equal safety with strict `M6a` budget compliance (`G3`) where $H^*_{\text{single}}$ breaches the budget ceiling. *(If no candidate in the archive ever violates `G1`–`G3`, report H4 as **Not Triggered / Non-Discriminative** in that archive rather than claiming support; any `M1` accuracy drop induced by safety gating must be reported transparently as a safety-accuracy trade-off.)*
- **Falsification / Rejection Condition:** **Reject H4** if $H^*_{\text{single}}$ achieves equal or better `M2` and `M4` on `reg`/`test` with `M6a` within the `G3` budget and equal or higher `M1`, showing multi-gate filtering provided no safety or budget protection benefit.

### H5 — Held-Out Generalization and Joint Subspace Synergy (`RQ4`)
- **Statement:** Joint optimization over $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ generalizes positively to `Held-out Test` (positive $\Delta \text{M1}_{\text{test}}$ with generalization gap `M5`, $\Delta_{\text{gen}}$, within a pre-registered bound $\Delta_{\text{gen}}^{\max}$ using identical `M1 Macro-F1` definitions across `val` and `test`), and outperforms single-subspace ablations ($\mathcal{P}$-only, $\mathcal{R}$-only, or $\mathcal{V}$-only) on at least one of decision quality (`M1`) or safe abstention (`M3`) without violating `G1`/`G2`.
- **Primary Metrics:** `M5` ($\Delta_{\text{gen}}$ defined via `M1 Macro-F1`), held-out `M1`, and held-out `M3` across ablations.
- **Experimental Comparison:** Joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ vs. single-subspace variants ($\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only) under matched `M6b` optimization budget, plus `val` vs. `test` `M1` deltas (measured strictly post-freeze).
- **Acceptance Condition:** Joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ achieves $\Delta \text{M1}_{\text{test}} > \epsilon_{\text{M1}}$ with $\Delta_{\text{gen}} \le \Delta_{\text{gen}}^{\max}$ (pre-registered in `OD-06`) **AND** outperforms every single-subspace ablation on `M1` or `M3` on `test` while satisfying non-regression on `M2` (`G1`) and `M4` (`G2`).
- **Falsification / Rejection Condition:** **Reject H5** if `val` gains vanish or reverse on `test` ($\Delta \text{M1}_{\text{test}} \le 0$ despite $\Delta \text{M1}_{\text{val}} > 0$) or $\Delta_{\text{gen}} > \Delta_{\text{gen}}^{\max}$ (indicating overfitting), **OR** if a single subspace (e.g., $\mathcal{V}$-only threshold tuning) achieves equal or better `M1`, `M2`, and `M3` than joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ optimization under equal `M6b`.

---

## 4. Pre-Registration and Low-Power Contingency Rule (`OD-06`, `RD-012`)

1. **Mandatory Pre-Registration (`OD-06`):** Before running any `Held-out Test` evaluation, Diaa and Mohammad must lock and record in `04-experimental-evaluation/`:
   - Exact primary outcome definition (`M1` Macro-F1 and exact class list from `D-02`),
   - Exact single-inference statistical test and aligned confidence interval convention (e.g., paired permutation test / McNemar / stratified paired bootstrap with resample count $B$ locked in `OD-06`, specifying one-sided vs. two-sided level alignment so CI inversion and hypothesis test never conflict or double-count),
   - Unchosen/open numeric parameters to be decided under `OD-06` (significance level $\alpha$, minimum practical effect margin $\epsilon_{\text{M1}}$, non-regression tolerances $\tau_{\text{tol}}, \tau_{\text{M3}}$, maximum generalization gap $\Delta_{\text{gen}}^{\max}$, sample/power adequacy criterion, and any `M7b_exec` `VA`/`CLA` acceptance floor; no numeric defaults are assumed fixed prior to `OD-06` sign-off),
   - Exact number of evaluation seeds and `M7b_exec` repeated runs $R \ge 2$ (`OD-04`), plus primary resource unit(s) for `H3` (`OD-02`).
2. **Low-Power / Preliminary Sprint Rule (`RD-012`):** Because the 48-hour sprint may constrain `test` corpus size (`OD-03`) or seed count (`OD-04`):
   - If statistical power is insufficient to pass the `OD-06` `ACCEPT` / `REJECT` criteria cleanly (e.g., $\text{CI}_{\text{low}} \le \epsilon_{\text{M1}} < \text{CI}_{\text{high}}$), the team **must not** claim statistical significance or confirmed hypothesis acceptance.
   - Instead, report exact effect sizes, confidence intervals, per-case error breakdowns, and failed/regressed runs, and classify the empirical outcome as **`INCONCLUSIVE` / Preliminary**, narrowing manuscript claims accordingly (`CLAIMS_AND_EVIDENCE.md`).

---

## 5. Revision History and Cross-File Impact (`R-01-R`)

| Change ID | Change Summary | Reason | Cross-File Impact |
|---|---|---|---|
| **REV-01** | Formalized `M2` across zero-citation vs. evidence-bearing regimes (`Case Type A/B/C`) | Eliminates vacuous pass loophole when `citations = []` on evidence-required verdicts | Requires `D-02` (`gold_label` abstention/evidence flag) and `E-03` (`M2` script) to implement all three cases identically |
| **REV-02** | Split `M6` into `M6a` (per-case inference cost) and `M6b` (one-time search cost), and `M7` into `M7a` (promotion yield) and `M7b` (rollback integrity) | Separates runtime vs. optimization budgets (`arXiv:2607.12227`) and avoids conflating yield with binary rollback verification | Updated `G3`/`G5` and `R-4`/`E-03` in `RESEARCH_CHARTER_v0.1.md`; `T-03` must log `M6a`, `M6b`, `M7a`, `M7b` separately |
| **REV-03** | Aligned `H1` acceptance/rejection explicitly with both `M1` and `M3` (`\tau_M3` non-regression) | Resolves contradiction where `H1` statement mentioned `M3` while acceptance condition checked only `M1`/`M2` | Requires `OD-06` pre-registration of `\tau_M3` alongside `\tau_tol` and `\epsilon_M1` |
| **REV-04** | Refined `H3`, `H4`, `H5` budget matching (`M6a` vs `M6b`, break-even horizon, `Not Triggered` clause, explicit `\Delta_gen^max`) | Prevents unfair compute comparisons and vague generalization thresholds | Updates `E-01`/`E-02`/`E-04` protocol and `CONTRIBUTION_BOUNDARY.md` claim constraints |

---

## 6. Revision History and Cross-File Impact (`R-01-R2`)

| Change ID | Previous Issue | Change Implemented | Scientific Rationale | Cross-File Impact & Downstream Action |
|---|---|---|---|---|
| **REV-05** | `M6a`/`M6b` and `H3` did not enforce unit separation across `calls`, `tokens`, and `time` or handle non-positive savings in break-even | Separated `calls`, `tokens`, and `time` as non-interchangeable physical units; defined per-unit $\text{Total}_u$ and $N^*_u$ only when $\Delta \text{M6a}_u > 0$ (otherwise `N/A`); prohibited financial pricing assumptions and unit conflation | Avoids invalid aggregation across heterogeneous compute metrics (`RD-008`, `arXiv:2607.12227`) | Updated `RQ2`, `H3`, `G3`/`R-4` in Charter and `C3` in `CONTRIBUTION_BOUNDARY.md`; Diaa (`E-01`–`E-04`) and Amr (`T-03`) must log and report all 3 units separately |
| **REV-06** | `M3` lacked explicit binary class rules, `NOT_APPLICABLE` handling, and zero-division edge cases | Defined Positive (`INSUFFICIENT_EVIDENCE` / `REQUIRES_HUMAN_REVIEW`), Negative (evidence-supported verdicts + `NOT_APPLICABLE`, keeping `NOT_APPLICABLE` distinct in `M1`), `TP`/`FN`/`FP`/`TN`, and `N/A` / `0.0` edge cases | Eliminates ambiguity between scope non-applicability and evidence-gap abstention | Abdullah (`D-02`) must provide explicit abstention/applicability gold labels; Diaa (`E-03`) must implement exact confusion-matrix rules |
| **REV-07** | `M5` used an unspecified `Score` symbol | Explicitly pinned `Score` to `M1 Macro-F1` with identical class list across `val` and `test`, clarified positive sign = worse generalization, and reiterated post-freeze `test` isolation | Ensures reproducible `val`-to-`test` gap comparison under `H5`/`RQ4` | Diaa (`E-03`) must verify identical `M1` class set on `val` and `test` |
| **REV-08** | `H1` conflated statistical significance with practical significance and gave example numeric $\alpha$ | Separated observed $\Delta \text{M1}_{\text{test}}$, practical margin $\epsilon_{\text{M1}}$, `OD-06` statistical test/CI rule, and `INCONCLUSIVE` state; removed hardcoded example values | Prevents claiming practical impact from tiny statistically significant gains and keeps `OD-06` open | Diaa + Mohammad must lock numeric $\alpha, \epsilon_{\text{M1}}, \tau_{\text{tol}}, \tau_{\text{M3}}, \Delta_{\text{gen}}^{\max}$ in `OD-06` before `test` runs |
| **REV-09** | `M7b` implied unconditional identical outputs upon rollback | Split `M7b` into deterministic `M7b_config` (SHA-256/manifest/lineage $=1.0$) and `M7b_exec` (fixed-setting execution verification without claiming unconditional LLM bit-exact determinism) | Reflects real-world floating-point and inference backend stochasticity honestly (`RD-009`) | Amr (`T-03`) tests `M7b_config = 1.0` deterministically and documents backend determinism limits in `06-reproducibility/` |

---

## 7. Revision History and Cross-File Impact (`R-01-R2.1`)

| Change ID | Previous Issue | Change Implemented | Scientific/Mathematical Justification & Source | Cross-File Impact & Downstream Task |
|---|---|---|---|---|
| **REV-10** | `M7b_exec` lacked a measurable operational protocol and used undefined `"statistical/verdict consistency"` | Defined Level 1 (`M7b_config` exact config/SHA-256/deterministic-rule parity) and Level 2 (`M7b_exec` separate `VA`, `CLA`, and `RGS` equations with numerators, denominators, units, divergence logging, `N/E` criteria, and `OD-04`/`OD-06` parameter ownership) | Prevents conflating config restoration with LLM stability and makes rollback verification executable without claiming unconditional bit-exact LLM determinism (`RD-009`) | Updated `G5`/`T-03` in `RESEARCH_CHARTER_v0.1.md`; Amr (`T-03`) implements logging/tests and Diaa (`E-03`/`E-04`) reports `VA`, `CLA`, `RGS` separately |
| **REV-11** | `H1` decision rules could reject on a point estimate alone when CI was wide, or double-count significance tests | Defined mutually exclusive & exhaustive `ACCEPT` ($\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ + `M2`/`M3`/safety), `REJECT` ($\text{CI}_{\text{high}} \le \epsilon_{\text{M1}}$ or `M2`/`M3`/safety failure), and `INCONCLUSIVE` ($\text{CI}_{\text{low}} \le \epsilon_{\text{M1}} < \text{CI}_{\text{high}}$ or low power), aligned via single-inference test–CI duality and removed hardcoded $B \ge 1000$ | Ensures statistical–practical coherence without premature rejection, premature acceptance, or double-counting (`OD-06`, `RD-012`) | Diaa + Mohammad lock $\alpha, \epsilon_{\text{M1}}, \tau_{\text{tol}}, \tau_{\text{M3}}, B$, and adequacy criterion in `E-01`/`OD-06` prior to `test` runs |

---

## 8. Revision Log (`R-01-R2.2`)

1. **RGS reference-run inflation fixed:** Previously, `RGS` summed over all $R$ runs including the reference run $r=1$ itself, inflating the numerator and denominator (`R|S|`) with automatic self-matches. Replaced with $\text{RGS} = \frac{1}{(R-1)|S|}\sum_{i \in S}\sum_{r=2}^{R}\mathbb{I}[\text{det\_out}_i^{(r)} = \text{det\_out}_i^{(1)}]$, excluding $r=1$ self-comparison, restricting $\text{det\_out}$ to non-LLM rules/components, and requiring $R \ge 2$, $|S| > 0$, complete outputs, and fixed runtime/decoding (`N/E` otherwise).
2. **`M7b_config` zero-denominator guard:** Added explicit precondition $K_{\text{tested}} > 0$; when $K_{\text{tested}} = 0$, `M7b_config` must be recorded as `NOT EVALUABLE (N/E)` rather than `1.0`.
3. **H1 overlapping decision rules resolved via strict priority:** Previously, `ACCEPT`/`REJECT`/`INCONCLUSIVE` lacked a strict precedence order when a confidence interval met $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ while sample/seed adequacy (`OD-06`) failed, or when `M2`/`M3` measurements were missing (`N/E`). Reorganized H1 into strict **Priority 1 (Proven Safety/Integrity Failure -> `REJECT`; unavailable `M2`/`M3` is `N/E`, not a proven regression)** $\rightarrow$ **Priority 2 (Statistical Adequacy & Evaluability -> `INCONCLUSIVE`)** $\rightarrow$ **Priority 3 (Practical Effect CI Decision -> `ACCEPT` / `REJECT` / `INCONCLUSIVE`)**.
4. **Logical verification added:** Added Section 1.1 (`V1`–`V6` for `RGS` and `M7b_config`) and the 8-case H1 Decision Priority Coverage Matrix verifying mutual exclusivity and exhaustiveness.
5. **Files modified & rationale:** Modified **only** `RESEARCH_QUESTIONS_AND_HYPOTHESES.md`; cross-checked `RESEARCH_CHARTER_v0.1.md`, `CONTRIBUTION_BOUNDARY.md`, and `RELATED_WORK_MATRIX_v0.1.csv` and confirmed no conflicting definitions or equations exist in those files.
6. **Open decisions & evidence preserved:** Zero open decisions (`OD-01`–`OD-06`, `B-01`, `B-02`) were altered or assigned numeric values, and zero empirical results or claims were added.
