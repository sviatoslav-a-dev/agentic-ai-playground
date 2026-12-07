#!/usr/bin/env bash
# Starts the Ollama server in the background if it is not already running.
# Run by devcontainer.json "postStartCommand" and by setup.sh.
set -euo pipefail

if curl -fsS http://localhost:11434/api/version >/dev/null 2>&1; then
  exit 0
fi

nohup ollama serve >/tmp/ollama.log 2>&1 &

for _ in $(seq 1 30); do
  if curl -fsS http://localhost:11434/api/version >/dev/null 2>&1; then
    exit 0
  fi
  sleep 1
done

echo "Ollama did not start within 30 s, see /tmp/ollama.log" >&2
exit 1
