# 03 — Framework Architecture and Development

**Owner:** Amr — Technical Lead

The proposed logical components are:
1. Failure Analyzer.
2. Harness Proposer.
3. Experiment Manager.
4. Evaluation Engine.
5. Version and Rollback Manager.
6. Human Approval / Controlled Deployment Gate.

The initial change space is allowlisted to prompt/instruction templates, retrieval configuration, and verification settings. Do not implement unrestricted code rewriting, modify model weights, alter institutional policies, or write to production.

Store architecture diagrams, interface contracts, source code, tests, sandbox instructions, candidate manifests, traces, and rollback evidence here. Include an explicit reuse/isolation assessment before reusing components from the existing application.

## T-02 synthetic optimizer
From this directory, with Python 3.11+ and installed Pydantic v2 / pytest:

```sh
python -m pytest -q
python -m examples.demo
```

The demo supplies an explicit synthetic-only policy, baseline and Development failure report. No defaults or real research parameters are approved. Use `src.canonicalization.load_json` before model validation for JSON inputs. `generate(baseline, report, policy, created_at)` returns validated proposals, not promoted candidates. See [T-02 report](T-02_MINIMAL_HARNESS_OPTIMIZER_REPORT.md) for schema, test evidence and limitations.
