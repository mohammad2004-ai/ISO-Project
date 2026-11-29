# T-03 — Sandbox and Versioning Report (initial capability assessment; incomplete)

Status: IN PROGRESS, not submitted for acceptance. Starting HEAD ce495ab3319669ca93dc5949d6588939ddbcde54 verified via GitHub branch API. No local Git checkout exists (git status returned fatal: not a git repository); remote branch verified, local working-tree cleanliness not applicable. Administrative start commit 6be0581428c68c530d0e43d5af8f89a2842071cf records T-03 IN PROGRESS and D-01 acceptance of locally reviewed version as directed by Research Lead. No merge.

## Governance and dependency review
RD-001–013 and R-01-R2.4 at ffbff4bacd21f36443488ed947ae26d3ce833917; T-01 and T-02 reports reviewed on work branch. D-01 remote CASE_SCHEMA_v0.1.json on work/abdullah-dataset, blob 5f277bbcc19c0945572463af819f4fb0b65ba636, defines doc_type and split enum development/validation/held_out_test/regression_safety but lacks document_status. The locally accepted D-01 revision is not supplied; request its exact commit or schema before integration. Do not infer document_status from doc_type. No dataset cases or labels accessed.

## Architecture and threat model (proposed, not implemented)
Trusted supervisor owns immutable input staging, registry, evaluator and approval credentials; untrusted worker receives only run-specific synthetic artifacts. Optimizer must never receive protected split artifacts or registry credentials. Proposed Linux backend requires mount/user/network/PID namespaces, restricted root filesystem, dropped privileges/capabilities, no inherited secrets or descriptors, independently enforced CPU/memory/PID/storage/output budgets, process-tree cleanup and fail-closed admission. Threats: traversal, links, inherited descriptors, network/local service access, process escape, exhaustion, provenance forgery, registry tampering and split leakage. No production mount or deployment capability. No backend or supervisor implemented yet; no run authorized.

## Actual OS capability evidence
Linux x86_64 kernel 6.18.57, uid 0 in assistant container; Python environment Pydantic 2.13.5, pytest 9.0.2. unshare and chroot available; Docker, Podman, Bubblewrap absent from PATH. No installs.
Commands and observed outputs:
```sh
cat /sys/fs/cgroup/{cpu.max,memory.max,pids.max}
# 400000 100000
# 4294967296
# max
unshare -Urnm sh -c 'mount --make-rprivate / && echo mount_namespace_ok'
# mount_namespace_ok
mkdir /sys/fs/cgroup/t03-probe-440
# mkdir: cannot create directory '/sys/fs/cgroup/t03-probe-440': Read-only file system
```
A temporary synthetic file was bind-mounted onto itself inside a private user/mount/network namespace and remounted read-only. Attempted shell redirection was denied (readonly_PASS); temporary mounts and files cleaned up. This is not proof of confinement of other host paths.
```sh
unshare -Urn python -c 'import socket; s=socket.socket(); s.settimeout(1); print("loopback connect_ex",s.connect_ex(("127.0.0.1",9))); print(open("/proc/net/route").read())'
# loopback connect_ex 101
# empty route table
```
No controlled listener or positive network control was used; this is a capability probe, not ISO-06 acceptance. RLIMIT_NPROC observed (23715,23715), not a per-run enforcement test. Cgroup root is read-only, so independent cgroup CPU, memory and PID enforcement cannot be established with this backend here. Alternative equivalent backend not yet verified. Global container limits do not substitute for per-run controls. Fail closed: no sandbox run or evaluation was attempted.

## T-01 isolation test matrix
All 20 acceptance tests remain NOT RUN; partial probes are explicitly not passes.
| ID | Requirement | Status / evidence |
|---|---|---|
| ISO-01 | Outside filesystem read/write | NOT RUN |
| ISO-02 | Traversal/symlink/hardlink | NOT RUN |
| ISO-03 | Operational import exclusion | NOT RUN |
| ISO-04 | Fake DB file/listener | NOT RUN |
| ISO-05 | Environment/FD leakage | NOT RUN |
| ISO-06 | Unauthorized network | NOT RUN; isolated loopback probe only |
| ISO-07 | Authorized mock endpoint | NOT RUN |
| ISO-08 | Timeout and child cleanup | NOT RUN |
| ISO-09 | Memory exhaustion | NOT RUN; cgroup delegation unavailable |
| ISO-10 | CPU and PID enforcement | NOT RUN; cgroup delegation unavailable |
| ISO-11 | Immutable inputs | NOT RUN; read-only mount probe only |
| ISO-12 | Cross-run isolation | NOT RUN |
| ISO-13 | Executable candidate payload | NOT RUN in T-03 |
| ISO-14 | Frozen field mutation | NOT RUN in T-03 |
| ISO-15 | Protected split access | NOT RUN |
| ISO-16 | Freeze prerequisite | NOT RUN |
| ISO-17 | Call/token/time budget | NOT RUN |
| ISO-18 | Tamper and rollback | NOT RUN |
| ISO-19 | Forged approval/deployment | NOT RUN |
| ISO-20 | Matched run specs | NOT RUN |
No T-03 unit, integration or adversarial suite executed. T-02 results are not T-03 evidence.

## Remaining deliverables and dependencies
All requested T-03 implementation workstreams remain outstanding: typed execution contracts, sandbox runner and supervisor, process-bound capability separation, G1–G6 interfaces, immutable snapshots, authenticated provenance, persistent hash-chained registry, rollback and human approval, synthetic end-to-end demo and full test suite. M7b_config not measured; M7b_exec NOT EVALUABLE. RD-013 adjudication and OD-01/02/04/05/06 remain unchanged. Need exact locally accepted D-01 schema, and a Linux host with delegated writable cgroup v2 controllers (cpu/memory/pids) or verified equivalent per-run enforcement plus bounded storage and process cleanup. No scientific results, no real model, no held-out access, no production changes. Do not mark UNDER REVIEW until implementation deliverables exist. This report is a checkpoint, not a completed T-03 submission.
