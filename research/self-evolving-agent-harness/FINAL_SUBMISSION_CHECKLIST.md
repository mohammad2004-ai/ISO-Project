# Final Research and Contest Submission Checklist

Use this checklist as a release gate. Do not mark an item complete without checking the artifact.

## A. Research integrity

- [ ] Research question and contribution are stated precisely.
- [ ] Related-work claims are checked against primary sources.
- [ ] Novelty is framed cautiously and supported by the comparison matrix.
- [ ] Proposed mechanisms are not described as completed implementations unless implemented.
- [ ] Every experimental number is traceable to study-specific run artifacts.
- [ ] Failed runs, regressions, and limitations are documented.
- [ ] Existing project test counts are not misrepresented as study results.
- [ ] No fabricated references, results, statistical significance, or dataset properties.

## B. Dataset and methodology

- [ ] Data sources, permissions, and provenance are documented.
- [ ] Annotation labels and ground-truth rules are documented.
- [ ] Ground truth has an identified reviewer/adjudication process.
- [ ] Development, Validation, Held-out Test, and Regression/Safety splits are separated.
- [ ] Held-out items and detailed labels were not exposed during optimizer tuning.
- [ ] Data leakage checks and file/dataset hashes are recorded.
- [ ] Model, decoding settings, runtime environment, and budgets are documented.
- [ ] Baselines are implemented or omissions are explicitly justified.
- [ ] Repetitions and statistical procedures are selected before final result inspection.

## C. System and reproducibility

- [ ] The research implementation is isolated from operational project code and data.
- [ ] Candidate changes are limited to the approved allowlist.
- [ ] Sandbox execution is demonstrated.
- [ ] Candidate versions and hashes are recorded.
- [ ] Logs preserve failed runs and regressions.
- [ ] Rollback/version history is demonstrated where implemented.
- [ ] Human approval is required for any proposed operational adoption.
- [ ] Reproduction instructions work in a clean environment.

## D. Manuscript quality

- [ ] Title matches the actual implemented and evaluated contribution.
- [ ] Abstract is no more than 100 words for the contest form.
- [ ] Abstract reports only results that have actually been measured.
- [ ] Introduction, Related Work, Problem Formulation, Framework, Methodology, Results, Ablation/Error Analysis, Governance/Limitations, and Conclusion are consistent.
- [ ] Every table and figure has a number, caption, and source or run reference.
- [ ] All citations are checked for title, authors, year, venue/status, and DOI/URL.
- [ ] The conclusion does not exceed what the data supports.
- [ ] IEEE template and current contest page limit are checked before PDF export.

## E. Form and upload requirements captured from the supplied contest screenshots

- [ ] Title entered.
- [ ] Abstract entered (under 100 words).
- [ ] Keywords entered.
- [ ] Problem and importance answer entered.
- [ ] Original contribution answer entered.
- [ ] Verification/extension of prior work answer entered.
- [ ] Difference/alignment with prior work answer entered.
- [ ] Most appropriate IEEE Transactions journal answer entered and justified.
- [ ] Anonymized paper PDF uploaded; remove author names, affiliations, institution, country, and identifying acknowledgements from the anonymized copy.
- [ ] PDF file size is no more than 10 MB.
- [ ] Counselor certificate PDF is signed and uploaded.
- [ ] Privacy acknowledgment is completed.
- [ ] Final uploaded PDF has been visually inspected after export.

## F. Final sign-off

| Review area | Reviewer | Status | Evidence / notes |
|---|---|---|---|
| Scientific claims and related work | Mohammad | PENDING | — |
| Dataset, labels and leakage | Abdullah + Mohammad | PENDING | — |
| Implementation and reproducibility | Amr + Diaa | PENDING | — |
| Experimental analysis and statistics | Diaa + Mohammad | PENDING | — |
| Anonymization and contest form | Mohammad + team | PENDING | — |

**Release rule:** Submission is not ready while any required item is unchecked, any critical issue is open, or any empirical claim lacks supporting evidence.
