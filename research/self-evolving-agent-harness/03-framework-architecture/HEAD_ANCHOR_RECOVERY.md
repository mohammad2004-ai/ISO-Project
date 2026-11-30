# Synthetic external head recovery

The separate SQLite TestAnchorStore is NOT INSTITUTIONALLY TRUSTED. Joint rollback of both databases is not detected. A real store must provide authenticated durable monotonic CAS, independent administration and anti-rollback protection.

Bootstrap commits a pending identity before creating genesis externally, then clears pending. Append verifies under BEGIN IMMEDIATE, commits the event and pending marker together, performs external CAS, then clears pending. Other writers reject while pending. Failure before the first commit rolls back that transaction; failure after it leaves pending, including after CAS succeeds. No automatic repair is provided.

Manual recovery: stop all writers; preserve both stores and logs as read-only copies and record hashes. Research Lead must authorize recovery with an independent trusted store administrator (not yet designated). Obtain independently authenticated head history and event backups; compare stream, sequence, generation, hashes and full chain. If evidence is missing or contradictory, keep the stream unavailable. Restore only independently verified matching state under an audited recovery procedure approved by both parties; never derive a replacement anchor from the suspect journal. Record incident, evidence, authorization and verification before reopening. This prototype intentionally provides no recovery mutation API.

Tests exercise synthetic restart, tampering, missing/corrupt anchor, stale CAS and injected CAS failure. Concurrent writers and transaction-boundary faults are covered below; no OS isolation or institutional trust is established.

## Deterministic fault injection and restart evidence

| Point | Journal sequence | Anchor sequence | Pending | Reopened verification |
|---|---:|---:|---:|---|
| bootstrap_pending | 0 | absent | 1 | reject |
| bootstrap_anchor | 0 | 0 | 1 | reject |
| bootstrap_clear | 0 | 0 | 1 | reject |
| append_pending | 1 | 0 | 1 | reject |
| append_anchor | 1 | 1 | 1 | reject |
| append_clear | 1 | 1 | 1 | reject |
| append_done | 1 | 1 | 0 | accept |

For every pending state, stop writers and follow the manual recovery procedure above. Missing genesis requires independent provisioning records and authorization; matching heads with pending still require independent confirmation of the committed operation and its provenance. Divergent heads require independently authenticated event backups and anchor history. Do not clear pending or recreate an anchor based solely on the journal. After append_done the operation is committed even if the caller did not receive success; verify before any retry, and do not assume exactly-once request delivery.

The deterministic two-connection test pauses the first writer after its pending commit. The second writer rejects; the first finishes and reopening verifies exactly one event. Exceptions injected at transaction boundaries and reopening test durable application state, not abrupt process termination or power loss. The local test store cannot establish institutional rollback resistance.

## Finalization integrity

Both operations reacquire BEGIN IMMEDIATE, require exactly the expected pending identity, recompute the complete journal chain (empty genesis for bootstrap), and compare it with the expected and external heads. The conditional pending update must affect exactly one row. Any failure rolls back finalization; an intact pending marker remains set. If an attacker deleted or altered the identity itself, its invalid state is preserved rather than automatically repaired. A committed CAS is not undone. Stop writers, preserve both stores and obtain independently authenticated anchor history, provisioning records and event backups before authorized manual recovery. No automatic repair or institutional trust is implied.
