#!/usr/bin/env bash
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
OUT="$ROOT/deploy/familyos/docker-compose.yml"
DIR="$(cd "$(dirname "$0")" && pwd)"
B64=$(cat "$DIR"/gzpart0a.b64 "$DIR"/gzpart0b.b64 "$DIR"/gzpart1.b64 | tr -d '\n\r ')
echo "$B64" | base64 -d | gzip -d > "$OUT"
test -s "$OUT"
grep -q 'prometheus:' "$OUT"
grep -q 'EMAIL_RESEND_API_KEY' "$OUT"
echo "Restored $OUT ($(wc -c < "$OUT") bytes)"
