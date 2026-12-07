#!/usr/bin/env bash

set -e

pids=()

cleanup() {
  trap - EXIT INT TERM
  for pid in "${pids[@]}"; do
    kill "$pid" 2>/dev/null || true
  done
  wait 2>/dev/null || true
}

trap cleanup EXIT INT TERM

dotnet run --project src/Finora.Api --launch-profile http &
pids+=("$!")

npm --prefix erp-frontend start &
pids+=("$!")

npm --prefix license-frontend start &
pids+=("$!")

npm --prefix storefront-frontend start &
pids+=("$!")

npm --prefix pos-frontend start &
pids+=("$!")

wait
