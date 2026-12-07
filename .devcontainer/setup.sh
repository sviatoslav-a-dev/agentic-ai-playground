#!/usr/bin/env bash
# One-time setup, run by devcontainer.json "postCreateCommand".
set -euo pipefail

cd "$(dirname "$0")/.."

echo "==> Installing Ollama"
sudo apt-get update -qq
sudo apt-get install -y -qq zstd curl
curl -fsSL https://ollama.com/install.sh | sh

echo "==> Starting Ollama and pulling ${OLLAMA_MODEL:-qwen3:4b}"
bash .devcontainer/start-ollama.sh
ollama pull "${OLLAMA_MODEL:-qwen3:4b}"

echo "==> Restoring .NET tools and packages"
dotnet tool restore
dotnet restore src/ChatApi/ChatApi.slnx

echo "==> Done. Run: dotnet run --project src/ChatApi/ChatApi.Web"
