# Research Questions and Testable Hypotheses

**Task ID:** R-01  
**Owner:** Mohammad (Research Lead)  
**Cross-Workstream Consumers:** Abdullah (`02-dataset-benchmark/`), Amr (`03-framework-architecture/`), Diaa (`04-experimental-evaluation/`)  
**Version / Date:** v0.1 (revised v0.1.2 under R-01-R2) — 2026-11-29  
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
| **`M7b`** | **Rollback & Versioning Integrity** | Two-layer reversibility verification (`T-03`, `RD-009`): (1) **Configuration Restoration ($\text{M7b}_{\text{config}}$):** fraction of tested rollbacks where restoring prior candidate $H_t$ reproduces the exact archived manifest, parameter tuple, version lineage, and candidate SHA-256 hash (must equal $1.0$); (2) **Fixed-Setting Execution Reproduction ($\text{M7b}_{\text{exec}}$):** re-running restored $H_t$ under identical checkpoint, fixed decoding settings, and pinned environment verifies deterministic parity of non-LLM rules/retrieval and statistical/verdict consistency—without claiming unconditional bit-exact LLM output determinism when hardware floating-point or backend stochasticity exists. | `val`, `reg` |

> **Evidence Integrity Rule (`RD-010`):** No metric value exists yet. All metrics below are pre-specified targets (`EXPERIMENT-PENDING` in [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md)).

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

- **Measured Outcomes:** `M2` (EIR), `M4` (RPR), false-conformance rate on `reg`/`test`, `M7a` (promotion yield and per-gate rejection breakdown), `M7b` (`M7b_config` and `M7b_exec` rollback verification), and any `M1`/`M6a` trade-off.
- **Controlled Contrast:** Ablation comparing **Multi-Gate Retention** ($H^*_{\text{multi}}$) vs. **Single-Metric Retention** ($H^*_{\text{single}}$, selecting highest `M1` on `val` without `G1`/`G2`/`G3` gates) drawn from the same candidate search archive.

### RQ4 — Generalization, Overfitting Risk, and Subspace Attribution
> **Question:** *To what extent do improvements obtained on `dev`/`val` generalize to the frozen `Held-out Test` split (`M5`), and which allowlisted subspace—prompt templates ($\mathcal{P}$), retrieval parameters ($\mathcal{R}$), or verification thresholds ($\mathcal{V}$)—drives the observed gains or regressions?*

- **Measured Outcomes:** $\Delta_{\text{gen}}$ (`M5`), per-subspace ablation deltas ($\Delta \text{M1}, \Delta \text{M2}, \Delta \text{M3}$ for $\mathcal{P}$-only, $\mathcal{R}$-only, $\mathcal{V}$-only vs. joint $(\mathcal{P}, \mathcal{R}, \mathcal{V})$), and categorized failure-mode counts.
- **Controlled Contrast:** Validation vs. Held-out deltas and controlled single-subspace ablations on `val` and `test`.

---

## 3. Testable Hypotheses (H1–H5)

Each hypothesis below defines an explicit **Acceptance Condition** and **Falsification / Rejection Condition**. Exact significance threshold $\alpha$, paired statistical test (e.g., McNemar's test, paired permutation test, or stratified paired bootstrap CI), and minimum practically meaningful margin $\epsilon$ must be pre-registered by Diaa and Mohammad under `OD-06` before viewing held-out test outputs.

### H1 — Decision Quality and Safe-Abstention Improvement Over Static Harness (`RQ1`)
- **Statement:** Evaluation-driven optimization of the bounded harness $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ achieves a practically meaningful and statistically supported improvement in QA decision Macro-F1 (`M1`) on the frozen `Held-out Test` split over the Static Harness Baseline $H_0$ under identical model weights and decoding settings, while preserving or improving Safe Abstention F1 (`M3`) and Evidence Integrity (`M2`).
- **Primary Metric:** Held-out `M1` (Macro-F1). **Co-evaluated Safety/Abstention Metrics:** Held-out `M3` (Safe Abstention F1) and `M2` (EIR).
- **Experimental Comparison:** $H^*$ vs. $H_0$ on `test` across all pre-registered seeds (`OD-04`).
- **Statistical vs. Practical Significance Framework (exact numeric thresholds locked in `OD-06`):**
  1. **Observed Effect:** $\Delta \text{M1}_{\text{test}} = \text{M1}_{\text{test}}(H^*) - \text{M1}_{\text{test}}(H_0)$.
  2. **Minimum Practically Meaningful Effect ($\epsilon_{\text{M1}}$):** Pre-registered in `OD-06`; ensures a negligible gain is never declared practically important solely due to statistical significance.
  3. **Pre-Registered Statistical Test & CI Rule:** Paired test at level $\alpha$ and $(1-\alpha)$ confidence interval $[\text{CI}_{\text{low}}, \text{CI}_{\text{high}}]$ for $\Delta \text{M1}_{\text{test}}$; exact decision rule (e.g., requiring $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$, or requiring both $\Delta \text{M1}_{\text{test}} > \epsilon_{\text{M1}}$ and $p < \alpha$ / $\text{CI}_{\text{low}} > 0$) must be locked in `OD-06` prior to inspecting `test`.
- **Acceptance Condition:** **Accept H1** iff all three hold: (1) $\Delta \text{M1}_{\text{test}}$ satisfies **both** the pre-registered practical margin ($\Delta \text{M1}_{\text{test}} > \epsilon_{\text{M1}}$, or $\text{CI}_{\text{low}} > \epsilon_{\text{M1}}$ per `OD-06`) **and** the pre-registered statistical test at $\alpha$; (2) non-regression on `M3` ($\text{M3}_{\text{test}}(H^*) \ge \text{M3}_{\text{test}}(H_0) - \tau_{\text{M3}}$); **and** (3) non-regression on `M2` ($\text{M2}_{\text{test}}(H^*) \ge \text{M2}_{\text{test}}(H_0) - \tau_{\text{tol}}$). Any positive gain $\Delta \text{M3}_{\text{test}}$ is also reported separately.
- **Falsification / Rejection / Inconclusive Conditions:**
  - **Reject H1** if $\Delta \text{M1}_{\text{test}} \le \epsilon_{\text{M1}}$ (including statistically significant but practically trivial gains $\le \epsilon_{\text{M1}}$), **OR** if `M3` degrades beyond $\tau_{\text{M3}}$, **OR** if `M2` degrades beyond $\tau_{\text{tol}}$, **OR** if the pre-registered test fails ($p \ge \alpha$ / CI fails the `OD-06` bound) under pre-registered adequate sample size/power.
  - **Mark H1 `INCONCLUSIVE` (`RD-012`)** if observed $\Delta \text{M1}_{\text{test}} > \epsilon_{\text{M1}}$ with no `M2`/`M3` regression, **but** statistical power (sample size or seeds under `OD-03`/`OD-04`) is insufficient to satisfy the `OD-06` test/CI bound; never report `INCONCLUSIVE` as accepted.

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
   - Exact statistical test (e.g., paired permutation test / McNemar / stratified paired bootstrap with $B \ge 1000$ resamples),
   - Unchosen/open numeric parameters to be decided under `OD-06` (significance level $\alpha$, minimum practical effect margin $\epsilon_{\text{M1}}$, non-regression tolerances $\tau_{\text{tol}}, \tau_{\text{M3}}$, maximum generalization gap $\Delta_{\text{gen}}^{\max}$, and exact CI-bound rule against $\epsilon_{\text{M1}}$; no numeric defaults are assumed fixed prior to `OD-06` sign-off),
   - Exact number of evaluation seeds (`OD-04`) and primary resource unit(s) for `H3` (`OD-02`).
2. **Low-Power / Preliminary Sprint Rule (`RD-012`):** Because the 48-hour sprint may constrain `test` corpus size (`OD-03`) or seed count (`OD-04`):
   - If statistical power is insufficient to reject the null hypothesis cleanly ($p \ge \alpha$ or wide CIs crossing $0$), the team **must not** claim statistical significance or confirmed hypothesis acceptance.
   - Instead, report exact effect sizes, confidence intervals, per-case error breakdowns, and failed/regressed runs, and classify the empirical outcome as **Preliminary / Inconclusive**, narrowing manuscript claims accordingly (`CLAIMS_AND_EVIDENCE.md`).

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
