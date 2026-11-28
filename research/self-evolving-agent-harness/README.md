# Self-Evolving Agent Harness Research Workspace

## Research title

**Building a Self-Evolving, Evaluation-Driven Multi-Agent System for Evidence-Based Quality Assurance**

## Purpose

This directory contains the research workstream, experimental artifacts, paper drafts, and reproducibility materials for the study above.

The research is maintained separately from the operational ZU-ISO V1 system. Existing application code and production behavior must not be changed as part of this research workspace. The study may reuse ideas, patterns, or isolated components from prior multi-agent work, but experiments must run in a separate research environment using synthetic, public, or explicitly authorized and de-identified data.

## Team and ownership

| Member | Role | Primary workspace |
|---|---|---|
| Mohammad | Research Lead — research foundation, literature review, research questions, integration and scientific review | `00-research-foundation/`, `01-literature-review/`, `05-paper/` |
| Abdullah | Dataset Lead — evaluation corpus, annotation, ground truth, data splits | `02-dataset-benchmark/` |
| Amr | Technical Lead — framework architecture, implementation, sandbox, versioning | `03-framework-architecture/` |
| Diaa | Evaluation Lead — experimental protocol, baselines, metrics, statistical analysis | `04-experimental-evaluation/` |

## Workspace map

- `00-research-foundation/` — research charter, scope, questions, hypotheses, and gap definition.
- `01-literature-review/` — verified papers, comparison matrix, and literature synthesis.
- `02-dataset-benchmark/` — dataset specification, examples, annotation guidance, labels, and split manifests.
- `03-framework-architecture/` — architecture, implementation, interfaces, sandbox and version management.
- `04-experimental-evaluation/` — protocol, baseline definitions, run manifests, metrics, analysis and plots.
- `05-paper/` — manuscript sections, IEEE formatting work, references and anonymized submission copy.
- `06-reproducibility/` — environment manifests, commands, seeds, hashes, run logs and reproduction instructions.
- `decisions/` — decision log and approved changes to the research scope.

## Working protocol

1. The shared integration branch is `research/self-evolving-agent-harness`.
2. Each member works on an individual branch:
   - `work/mohammad-foundation`
   - `work/abdullah-dataset`
   - `work/amr-framework`
   - `work/diaa-evaluation`
3. Open a pull request from the individual branch into `research/self-evolving-agent-harness`.
4. Do not commit directly to the shared integration branch.
5. Every task must include its deliverables, validation evidence, known limitations, and exact reproduction instructions.
6. A task is not complete merely because files were uploaded. It must pass review and be marked `ACCEPTED` in `MASTER_TRACKER.md`.
7. Do not merge this research branch into `main` without Mohammad's explicit approval.

## Status vocabulary

- `NOT STARTED`
- `IN PROGRESS`
- `UNDER REVIEW`
- `CHANGES REQUIRED`
- `ACCEPTED`
- `BLOCKED`

## Non-negotiable research integrity rules

- Never invent experimental results, metrics, citations, dataset properties, or implementation status.
- Clearly distinguish published findings, the proposed design, completed implementation, and measured results.
- Keep the model checkpoint and experimental conditions fixed within each controlled comparison.
- Do not expose the optimizer to held-out test examples or item-level held-out feedback during candidate search.
- Preserve failed runs and regressions; do not report only successful experiments.
- Keep a record of model version, harness version, dataset version, seed, budget, software environment, and run identifier.
- Candidate changes are evaluated in an isolated sandbox. No self-modification or autonomous deployment in production is permitted.
- Never use private institutional records without explicit authorization and appropriate de-identification.

## Two-day sprint rule

Prioritize a small, reproducible proof of concept over a broad but unverifiable implementation. If the available time or data does not support a robust claim, report the limitation honestly and narrow the conclusion. No deadline justifies fabricated or unverified results.
