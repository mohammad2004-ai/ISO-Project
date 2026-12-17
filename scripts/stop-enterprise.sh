#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PIDS_FILE="$REPO_ROOT/scripts/.enterprise.pids"

if [[ ! -f "$PIDS_FILE" ]]; then
  echo "No running enterprise processes recorded ($PIDS_FILE not found)."
  exit 0
fi

while IFS=: read -r name pid; do
  [[ -z "$pid" ]] && continue
  if kill -0 "$pid" 2>/dev/null; then
    echo "Stopping $name (PID $pid)..."
    kill "$pid" 2>/dev/null || true
  fi
done < "$PIDS_FILE"

rm -f "$PIDS_FILE"
echo "Stopped."
