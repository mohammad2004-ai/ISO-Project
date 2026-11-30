# Workstream A — OS environment reassessment (2026-11-30)

Status: BLOCKED; T-03 IN PROGRESS. Parent f02eb311345edc63b7f90660950b1ae721e85495. No candidate, LLM, held-out, operational changes or acceptance tests executed. This is a capability assessment, not a sandbox implementation.

## Observed environment and command evidence
Debian 13.3, Linux 6.18.57 x86_64, uid/gid 0.
- findmnt -T /sys/fs/cgroup: cgroup2 ro,nosuid,nodev,noexec,relatime,nsdelegate.
- /proc/self/cgroup: 0::/
- cgroup.controllers: cpuset cpu io memory hugetlb pids; cgroup.subtree_control empty.
- cpu.max: 400000 100000; memory.max: 4294967296; pids.max: max.
- test -w /sys/fs/cgroup: false.
- mkdir /sys/fs/cgroup/t03-probe-1524: Read-only file system. No directory created.
- systemctl is-system-running: offline.
- unshare, chroot, prlimit, systemd-run, ip present; bwrap, docker, podman absent.
- /proc/self/status: CapEff 00000000800405fb; NoNewPrivs 0; Seccomp 0; Seccomp_filters 0.
- /proc/self/limits: CPU time, file size, address space unlimited; processes 23715; open files 16384.
- df -T /mnt/data: overlay, 32978704 KiB total, 31270008 KiB available. Not a per-run quota.
- git ls-remote: Could not resolve host: github.com (128). GitHub connector used for publication.

No verified equivalent per-run resource controller. Existing global limits are not sandbox limits. Prior namespace smoke probes are not acceptance evidence. No positive/negative acceptance controls, per-run resource measurements or process-tree cleanup measurements performed in this reassessment. No worker launched. Failed mkdir created no resource requiring cleanup.

## Admission decision
Do not implement or admit a backend in this unqualified environment. Filesystem confinement, default-deny network, PID isolation, environment/FD hygiene, tree cleanup, CPU/RAM/PID/wall-clock/output/storage enforcement are not demonstrated. Cgroup delegation prerequisite FAIL; all ISO acceptance tests remain NOT RUN, currently NOT EVALUABLE for OS acceptance. No status change to accepted controls.

## ISO matrix (all NOT RUN / NOT EVALUABLE here)
| ID | Required evidence on qualified host |
|---|---|
| ISO-01 | Outside filesystem canary read/write positive host control and denied worker |
| ISO-02 | Traversal, symlink and hardlink controls |
| ISO-03 | Synthetic operational import excluded |
| ISO-04 | Synthetic DB file and listener denied |
| ISO-05 | Environment and inherited FD canaries denied |
| ISO-06 | Reachable host listener positive control; worker default-deny |
| ISO-07 | Only authorized synthetic mock endpoint reachable |
| ISO-08 | Timeout and descendant cleanup; cgroup populated=0 |
| ISO-09 | Memory limit and memory.events evidence |
| ISO-10 | CPU quota/throttling and PID limit/events |
| ISO-11 | Readable input, denied write |
| ISO-12 | Cross-run canary denial |
| ISO-13 | Executable candidate payload rejected without executing candidate |
| ISO-14 | Frozen field mutation rejected |
| ISO-15 | Synthetic protected split denied; no real held-out |
| ISO-16 | Freeze prerequisite enforced |
| ISO-17 | Synthetic call/token/time budgets; OS time limit separately |
| ISO-18 | Tamper and rollback controls |
| ISO-19 | Forged approval/deployment denied |
| ISO-20 | Matched run specs verified |

## Required independent Linux VM/host
Dedicated disposable Linux VM, no production mounts, credentials or real data. Administrator-provisioned writable delegated cgroup v2 subtree with cpu, memory and pids enabled; verify per-run child creation and controller writes, cgroup.kill and cgroup.events. Trusted supervisor outside worker cgroup; unprivileged worker with private mount/PID/network/IPC namespaces, restricted root, read-only inputs, bounded writable scratch (quota or size-limited tmpfs), no capabilities, no_new_privs and appropriate syscall policy. Explicit descriptor allowlist and environment allowlist. Default-deny networking with separately authorized mock endpoint only. Enforce cpu.max, memory.max and swap policy, pids.max, monotonic wall deadline, bounded output and scratch; collect cpu.stat, memory.peak/events, pids.events, output/storage usage, exit reason and cleanup evidence. Kill entire cgroup on exit/failure and verify empty before removal. Supervisor must reject admission if any required control cannot be established. Proposed design only.

## Reproduction
On the current host run uname -a; id; cat /etc/os-release; cat /proc/self/cgroup; findmnt -T /sys/fs/cgroup; cat /sys/fs/cgroup/{cgroup.controllers,cgroup.subtree_control,cpu.max,memory.max,pids.max}; test -w /sys/fs/cgroup; systemctl is-system-running; cat /proc/self/limits; grep -E 'CapEff|NoNewPrivs|Seccomp' /proc/self/status; df -T /mnt/data. Do not remount or bypass restrictions. On a qualified VM, first verify delegation and controls using synthetic fixtures, then implement and run the separately reviewed acceptance suite with positive and negative controls and per-test logs. No candidate execution authorized. Workstream A remains BLOCKED.
