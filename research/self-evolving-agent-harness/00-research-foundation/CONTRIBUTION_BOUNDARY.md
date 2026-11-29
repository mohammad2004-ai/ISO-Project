# Contribution Boundary and Claim Constraints

**Task ID:** R-01  
**Owner:** Mohammad (Research Lead)  
**Version / Date:** v0.1 (revised v0.1.1 under R-01-R) — 2026-11-29  
**Linked Matrix:** [`../01-literature-review/RELATED_WORK_MATRIX_v0.1.csv`](../01-literature-review/RELATED_WORK_MATRIX_v0.1.csv)  
**Linked Ledger:** [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md)  
**Governance Alignment:** `RD-002`, `RD-003`, `RD-004`, `RD-005`, `RD-006`, `RD-008`, `RD-010`, `RD-012`

---

## 1. Purpose of This Document

This document defines the exact boundary between:
1. **Established prior work** verified from primary sources,
2. **Our proposed research contribution** (scoped strictly to what our design and sprint can substantiate), and
3. **Prohibited or premature claims** that must not appear in internal docs, abstracts, or the manuscript without explicit experimental or comparative evidence.

All statements regarding our system's behavior remain **PROPOSED** or **EXPERIMENT-PENDING** until verified against inspected run artifacts in `04-experimental-evaluation/` and `06-reproducibility/`.

---

## 2. What Prior Work Has Already Established

Based on our primary-source review in [`RELATED_WORK_MATRIX_v0.1.csv`](../01-literature-review/RELATED_WORK_MATRIX_v0.1.csv), the following capabilities are **already established** in the literature and **must not be claimed as novel inventions of this study**:

1. **Automated Weight-Free Prompt & Multi-Stage Pipeline Optimization:**
   - **OPRO** (Yang et al., ICLR 2024), **EvoPrompt** (Guo et al., ICLR 2024), and **Promptbreeder** (Fernando et al., ICML 2024) established LLM-driven black-box discrete prompt optimization without updating model weights.
   - **DSPy** (Khattab et al., ICLR 2024) and **MIPRO** (Opsahl-Ong et al., EMNLP 2024) established declarative compilation and joint instruction/demonstration optimization for multi-stage LM programs.
   - **TextGrad** (Yüksekgönül et al., *Nature* 2025) established textual feedback backpropagation across compound AI computation graphs.
2. **Self-Evolving Agentic Workflows, Code-Space Evolution, and Harness Evaluation:**
   - **GPTSwarm** (Zhuge et al., ICML 2024), **ADAS** (Hu, Lu, Clune, ICLR 2025), **AFlow** (Zhang et al., ICLR 2025), **EvoMAC** (Hu et al., ICLR 2025), the **Darwin Gödel Machine** (Zhang et al., 2025 preprint), and **HarnessFlow** (Hong et al., `arXiv:2611.06254`, 2026 preprint) established automated evolution of agent code, graph topologies, and executable harnesses using empirical feedback (including MCTS-guided tree refinement in AFlow and HarnessFlow).
   - **HarnessOpt-Bench** (Ursekar et al., `arXiv:2608.06301`, 2026 preprint) established a standardized trusted-execution-environment (TEE) benchmark for evaluating frontier LLMs as harness optimizers under fixed evaluation budgets and inaccessible held-out test partitions.
   - **Rethinking the Evaluation of Harness Evolution for Agents** (Wang et al., `arXiv:2607.12227`, 2026 preprint) established that prior harness-evolution evaluations often conflate search compute with test-time scaling and leak benchmark evaluation signals, showing that matched-budget test-time scaling (parallel sampling) can match or outperform harness evolution on benchmarks such as Terminal-Bench 2.1 while harness evolution shows gains on hard long-horizon games with granular feedback.
3. **Verbal Self-Reflection, Tool-Interactive Critique, and Test-Time Scaling:**
   - **Self-Refine** (Madaan et al., NeurIPS 2023), **Reflexion** (Shinn et al., NeurIPS 2023), and **CRITIC** (Gou et al., ICLR 2024) established iterative self-feedback, episodic verbal reinforcement, and external-tool verification loops.
   - **Snell et al.** (ICLR 2025) established that compute-optimal test-time scaling against verifiers can outperform parameter scaling under matched FLOPs.
4. **RAG Evaluation, Self-Correction, Automated RAG Tuning, and Compliance Multi-Agent RAG:**
   - **FActScore** (Min et al., EMNLP 2023) and **RAGAS** (Es et al., EACL 2024) established atomic factuality and reference-free RAG faithfulness/context metrics.
   - **Self-RAG** (Asai et al., ICLR 2024) and **CRAG** (Yan et al., *Findings of IJCNLP-AACL 2026*; initial 2024 preprint `arXiv:2401.15884`) established critique/reflection and agentic corrective retrieval refinement (with Self-RAG relying on model-weight fine-tuning, whereas CRAG operates as a plug-and-play context refinement loop).
   - **AutoRAG** (Kim et al., 2024 preprint) and **Agentic AutoRAG** (Strand et al., 2026 preprint) established automated RAG hyperparameter search and diagnose-then-propose optimization over RAG pipelines with cost-accuracy Pareto tracking.
   - **Das et al.** (*ACM TOSEM* 2026) established multi-agent RAG with prompt engineering and human-in-the-loop review for regulatory compliance checking of software requirements.

---

## 3. Scoped Proposed Research Contribution

Rather than inventing general prompt optimization or unrestricted self-modifying agents, this study investigates a **narrow, safety-governed, and empirically testable niche** at the intersection of evaluation-driven harness optimization and evidence-based quality assurance (QA):

### Contribution C1 — Bounded Joint Harness Optimization ($\mathcal{P}, \mathcal{R}, \mathcal{V}$) Under Fixed Topology and Frozen Weights
- **What we propose:** Formulating harness evolution for multi-agent evidence-based QA as a schema-constrained search over the joint tuple $H = (\mathcal{P}, \mathcal{R}, \mathcal{V})$—simultaneously tuning agent prompt templates ($\mathcal{P}$), retrieval cutoffs/depth ($\mathcal{R}$), and deterministic/LLM verification and abstention thresholds ($\mathcal{V}$)—while keeping model weights $\theta$, decoding settings $\delta$, and workflow topology/code strictly frozen (`RD-004`, `RD-005`).
- **Differentiation from prior work:** Unlike **ADAS/AFlow/DGM/EvoMAC/HarnessFlow** (which mutate executable code or graph topology), we lock workflow code and provenance invariants. Unlike **OPRO/EvoPrompt/Promptbreeder** (which optimize prompt strings alone), we jointly optimize prompts alongside retrieval and verification/abstention gates. Unlike **Self-RAG** (which fine-tunes weights), we keep the base checkpoint frozen. Unlike **AutoRAG / Agentic AutoRAG** (which tune RAG retrieval/generation pipelines for open-domain or multi-hop QA), our search space explicitly incorporates **multi-agent critic verification and abstention/human-escalation thresholds** ($\mathcal{V}$) in a compliance-auditing workflow.

### Contribution C2 — Multi-Gate Governance and Anti-Regression Retention Policy
- **What we propose:** Replacing single-scalar candidate selection with an explicit **multi-gate sandbox promotion protocol** (`G1` Evidence Integrity, `G2` Regression/Safety Suite Invariants, `G3` Compute Budget, `G4` Validation Utility, `G5` Reproducibility Manifest, `G6` Mandatory Human Approval) combined with hard `dev`/`val`/`reg`/`test` split isolation (`RD-006`, `RD-007`).
- **Differentiation from prior work (distinguishing published findings from study-specific risk hypotheses):**
  - *What prior literature has empirically shown:* Unconstrained or single-benchmark harness/agent optimization risks overfitting to evaluation benchmarks, memorizing task-specific paths, and failing to generalize to held-out tasks unless strict split isolation and matched-budget baselines are enforced (**Wang et al., `arXiv:2607.12227`**, 2026 preprint); similarly, sensitivity to evaluation dataset quality and validation-batch overfitting/instability are noted limitations in **TextGrad** (Yüksekgönül et al., 2025), **GPTSwarm** (Zhuge et al., 2024), and **AutoRAG** (Kim et al., 2024 preprint), while **HarnessOpt-Bench** (`arXiv:2608.06301`, 2026 preprint) demonstrates the necessity of TEE-enforced held-out isolation and audit trails.
  - *What this study hypothesizes and tests specifically in evidence-based QA (`RQ3`/`H4`):* None of those prior general-domain or coding papers investigated compliance-specific invariants such as conflating draft documents with operational evidence or suppressing required human escalations. We treat single-metric trade-offs against Evidence Integrity (`M2`) and Regression/Safety (`M4`) as an explicit **methodological risk hypothesis (`H4`)** to be tested empirically in our QA domain, rather than attributing QA-specific failures to prior authors.

### Contribution C3 — Leakage-Controlled QA Benchmark & Budget-Matched Empirical Comparison
- **What we propose:** Providing (a) a versioned, provenance-tracked QA benchmark covering supported, insufficient, missing, conflicting, bad-locator, source-mismatch, draft/template, and OCR-pending cases (`D-01`–`D-03`), and (b) a controlled empirical evaluation separating one-time search cost (`M6b`) from per-case inference cost (`M6a`), comparing failure-diagnosed harness evolution against a `Static Harness Baseline`, uninformed `Simple Search`, and `Test-Time Compute Scaling` under equalized model checkpoints (`RD-008`), preserving failed and regressed runs (`RD-009`).

---

## 4. Direct Comparison: Prior Paradigms vs. This Study

| Axis | Prompt Optimizers (OPRO, EvoPrompt, Promptbreeder, MIPRO) | Code/Graph/Executable Harness Evolution (ADAS, AFlow, GPTSwarm, EvoMAC, DGM, HarnessFlow) | RAG Pipeline Tuning (AutoRAG, Agentic AutoRAG) | Multi-Agent Compliance RAG (Das et al., TOSEM 2026) | **This Study (Proposed)** |
|---|---|---|---|---|---|
| **Model Weights Frozen?** | Yes | Yes | Yes | Yes | **Yes** (`RD-004`) |
| **Mutable Space** | Prompts / demos | Executable code / graph edges / harness files | RAG modules & LLM/prompt choices | Static prompts + RAG + HitL | **Bounded $(\mathcal{P}, \mathcal{R}, \mathcal{V})$: Prompts + Retrieval + Verification thresholds** (`RD-005`) |
| **Workflow Topology** | Fixed | Dynamically mutated | Fixed sequential RAG | Fixed multi-agent | **Fixed & code-locked** (provenance invariants preserved) |
| **Verification / Abstention Thresholds in Search Space** | No | Implicit if coded | No (RAG retrieval/gen focus) | Static | **Explicit first-class subspace $\mathcal{V}$** |
| **Multi-Gate Safety & Regression Suite** | Usually single scalar | Usually single task metric | Accuracy vs. cost Pareto | HitL at inference time | **Explicit `G1`–`G6` gates + Regression/Safety Suite** (`RD-006`) |
| **Held-Out Leakage Guard** | Standard val/test | Standard val/test (often criticized in `2607.12227`; TEE-enforced in `2608.06301`) | Frozen corpus exam | Train/test evaluation | **Code-enforced optimizer isolation from `test`** (`RD-007`) |
| **Target Domain** | General QA, math, reasoning | Coding, reasoning, web/agentic tasks | Multi-hop & domain RAG | Software requirement compliance | **Evidence-based QA & audit verification** |

---

## 5. Forbidden and Premature Claims (Strict Guardrails)

Per [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md) and `RD-010`, the team **MUST NOT** make any claim in Column 1 unless the corresponding condition in Column 3 is satisfied and logged:

| Prohibited / Premature Claim | Why It Violates Scientific Integrity | Required Evidence Before Any Claim Is Allowed | Permitted Wording Right Now (v0.1) |
|---|---|---|---|
| *"We introduce the first self-evolving multi-agent system / harness."* | False; contradicted by GPTSwarm, ADAS, AFlow, EvoMAC, DGM, HarnessFlow, DSPy, TextGrad. | Never claim "first self-evolving system"; only state specific boundary differences supported by `RELATED_WORK_MATRIX_v0.1.csv`. | *"Building on weight-free harness and pipeline optimization methods, we investigate a bounded, multi-gate formulation for evidence-based QA."* |
| *"Our optimizer is a novel optimization algorithm superior to DSPy / TextGrad / AFlow / HarnessFlow."* | Unsupported without direct head-to-head controlled experiments on identical tasks and budgets (`RD-008`). | Controlled experimental run on identical `test` split and matched budget (`M6a`/`M6b`) against those exact implementations (`E-04`). | *"We evaluate failure-diagnosed search over $(\mathcal{P}, \mathcal{R}, \mathcal{V})$ against a Static Harness Baseline, Simple Search, and Test-Time Scaling; DSPy, TextGrad, AFlow, and HarnessFlow are contrasted structurally in Related Work (and tested only if fairly formulated)."* |
| *"The system autonomously self-improves and deploys safely in production."* | Contradicts `RD-002`, `RD-003`, `RD-006`: autonomous production modification is explicitly prohibited. | Never claim autonomous deployment; human approval (`G6`) is mandatory by design. | *"Candidate updates are confined to an isolated research sandbox and require multi-gate verification plus human approval before any operational adoption."* |
| *"Our framework improves QA accuracy / citation integrity / generalization."* | `EXPERIMENT-PENDING` (`C-003`, `C-004`, `C-005` in `CLAIMS_AND_EVIDENCE.md`). | Completed `E-04` run artifacts on frozen `test` split, inspected metrics (`M1`–`M7b`), and pre-registered `OD-06` statistical analysis. | *"We hypothesize (`H1`–`H5`) that bounded harness evolution improves `M1` without degrading `M2`/`M3`/`M4`; empirical evaluation is pending."* |
| *"ZU-ISO V1 tests prove our multi-agent system achieves X% accuracy."* | Explicit violation of `RD-010` and `CLAIMS_AND_EVIDENCE.md` Rule 6. | Existing ZU-ISO V1 software tests verify engineering behavior, **not** research hypotheses. | *Do not cite operational V1 test counts as research evidence.* |
| *"Improvements are statistically significant and generalize broadly."* | `RD-012`: 48-hour sprint corpus/seeds may be underpowered; domain is restricted to evaluated QA tasks. | `OD-06` test achieving $p < \alpha$ (or CI excluding $0$) across sufficient held-out items and seeds. | *If underpowered, explicitly state: "In this preliminary proof-of-concept evaluation..." and narrow claims to the tested corpus/model.* |

---

## 6. Relationship to `CLAIMS_AND_EVIDENCE.md`
Every empirical claim later added to `05-paper/` must map 1-to-1 to a row in [`../CLAIMS_AND_EVIDENCE.md`](../CLAIMS_AND_EVIDENCE.md) with:
- Exact `run_id`(s) and artifact path in `04-experimental-evaluation/` and `06-reproducibility/`,
- Exact dataset split version and SHA-256 hash (`D-03`),
- Exact model checkpoint and decoding config (`OD-01`),
- Exact candidate manifest hash (`T-02`), and
- Explicit disclosure of failed/regressed runs and statistical limitations (`RD-009`, `RD-012`).

---

## 7. Revision Log (`R-01-R`)
- **v0.1.1 (2026-11-29):** Updated Section 2 and Section 4 to reflect the published `CRAG` record (Findings of IJCNLP-AACL 2026) and three new harness-evolution studies (`arXiv:2607.12227`, `arXiv:2608.06301`, `arXiv:2611.06254`); revised Section 3 (`C2`) to strictly separate published overfitting/evaluation findings from our domain-specific QA risk hypothesis (`H4`); added `HarnessFlow` alongside `DSPy`/`TextGrad`/`AFlow` in Section 5 guardrails.
