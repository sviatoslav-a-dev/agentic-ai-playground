# Local setup

Commands for building and running are in [CLAUDE.md](../CLAUDE.md). This file holds the one-time and optional setup steps.

## Chat model (Ollama)

Chosen in [ADR 0005](adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md).

1. Install [Ollama](https://ollama.com) once per machine and run `ollama pull qwen3:8b` (about 5 GB).
2. Ollama serves an OpenAI-compatible API at `http://localhost:11434/v1`, which `ChatModel` in `appsettings.json` points to.
3. The first request after Ollama starts is slow while the model loads. If the host is not running, `POST /chat/message` returns 503 after the OpenAI client's retries (about 15 s).

## Another OpenAI-compatible host (for example the Gemini API free tier)

Override the settings with user secrets. Never put the key in `appsettings.json`.

```bash
dotnet user-secrets set ChatModel:Endpoint https://generativelanguage.googleapis.com/v1beta/openai/ --project src/ChatApi/ChatApi.Web
dotnet user-secrets set ChatModel:Model <current free-tier model> --project src/ChatApi/ChatApi.Web
dotnet user-secrets set ChatModel:ApiKey <key> --project src/ChatApi/ChatApi.Web
```

## Gym database

SQLite file at `<repo root>/data/gym.db` (gitignored). In Development, startup applies migrations and seeds an empty database. To reset the sample data, stop the app, delete `data/gym.db*` and start it again.

## Manual requests

Use the `.http` files in [src/ChatApi/ChatApi.Web/sample-requests](../src/ChatApi/ChatApi.Web/sample-requests). In the bookings file, set the session id variables from a search first, since ids depend on the seeding day.
