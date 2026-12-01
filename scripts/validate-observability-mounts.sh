#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
COMPOSE_DIR="$ROOT/deploy/familyos"

require_file() {
  local path="$1"
  if [[ -d "$path" ]]; then
    echo "ERROR: expected a file but found a directory: $path" >&2
    exit 1
  fi
  if [[ ! -f "$path" ]]; then
    echo "ERROR: required bind-mounted file is missing: $path" >&2
    exit 1
  fi
  echo "OK file: ${path#"$ROOT"/}"
}

require_dir() {
  local path="$1"
  if [[ -f "$path" ]]; then
    echo "ERROR: expected a directory but found a file: $path" >&2
    exit 1
  fi
  if [[ ! -d "$path" ]]; then
    echo "ERROR: required bind-mounted directory is missing: $path" >&2
    exit 1
  fi
  echo "OK dir:  ${path#"$ROOT"/}"
}

# These paths are resolved relative to deploy/familyos/docker-compose.yml.
require_file "$COMPOSE_DIR/../observability/prometheus.yml"
require_file "$COMPOSE_DIR/../observability/alerts/familyos.yml"
require_file "$COMPOSE_DIR/../observability/alertmanager.yml"
require_file "$COMPOSE_DIR/../observability/loki.yml"
require_file "$COMPOSE_DIR/../observability/alloy.alloy"
require_dir  "$COMPOSE_DIR/../observability/grafana/provisioning"
require_dir  "$COMPOSE_DIR/../observability/grafana/dashboards"

echo "All repository-backed observability bind mounts have the expected file/directory types."
