---
level: containers
status: current
date: 2026-12-07
---

# Containers: ChatApi

## Scope

The processes and data stores that make up ChatApi, and how they reach the external chat model hosts. It leaves out the projects and services inside the API process (see [c4-components.md](c4-components.md)).

## Diagram

```mermaid
flowchart TB
    developer["<b>Developer</b><br/>[Person]<br/>Calls the API through<br/>the .http files"]

    subgraph chatApi["ChatApi [Software System]"]
        api["<b>ChatApi API</b><br/>[Container: ASP.NET Core, .NET 10]<br/>Chat, session search<br/>and booking endpoints"]
        gymDb[("<b>Gym database</b><br/>[Container: SQLite file]<br/>data/gym.db")]
    end

    ollama["<b>Ollama</b><br/>[External System]<br/>Local chat model host"]
    gemini["<b>Gemini API</b><br/>[External System]<br/>Hosted chat model"]

    developer -- "Sends requests<br/>[HTTP/JSON, localhost:5080]" --> api
    api -- "Reads and writes gym data;<br/>migrates and seeds in Development<br/>[EF Core, SQLite]" --> gymDb
    api -- "Sends the conversation<br/>[HTTP, OpenAI-compatible]" --> ollama
    api -. "Same, when configured<br/>[HTTPS, OpenAI-compatible]" .-> gemini

    classDef person fill:#08427b,stroke:#052e56,color:#fff
    classDef system fill:#1168bd,stroke:#0b4884,color:#fff
    classDef container fill:#438dd5,stroke:#2e6295,color:#fff
    classDef component fill:#85bbf0,stroke:#5d82a8,color:#000
    classDef external fill:#999999,stroke:#6b6b6b,color:#fff
    class developer person
    class api,gymDb container
    class ollama,gemini external
    style chatApi fill:none,stroke:#0b4884,stroke-width:2px,stroke-dasharray:6 4
```

## Elements

| Element | Type | Responsibility | Code or doc |
|---------|------|----------------|-------------|
| Developer | person | Calls the API by hand. | [c4-context.md](c4-context.md) |
| ChatApi API | container | One ASP.NET Core process built from the three projects. Hosts the controllers, services and data access. Serves `/openapi/v1.json` in Development. | [ChatApi.Web/Program.cs](../../src/ChatApi/ChatApi.Web/Program.cs) |
| Gym database | container (data store) | Single SQLite file at `<repo root>/data/gym.db`, gitignored. Created, migrated and seeded by the API on startup in Development. | [ChatApi.DataAccess](../../src/ChatApi/ChatApi.DataAccess), [ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) |
| Ollama | external system | Local chat model host, default. | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) |
| Gemini API | external system | Hosted chat model host, optional. | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) |

## Relationships

| From | To | What flows | Protocol |
|------|----|-----------|----------|
| Developer | ChatApi API | `POST /chat/message`, `GET /class-sessions`, `GET`/`POST /members/{memberId}/bookings` | HTTP/JSON on `http://localhost:5080` (launch profile `http`) |
| ChatApi API | Gym database | Queries and inserts; migrations and seed data in Development | EF Core over SQLite (in-process file access) |
| ChatApi API | Ollama | Chat-completion request and reply | HTTP/JSON, `http://localhost:11434/v1` |
| ChatApi API | Gemini API | Chat-completion request and reply, with an API key from user secrets | HTTPS/JSON |

## Notes

* SQLite runs inside the API process; the "container" is the database file, not a server. It allows one writer at a time.
* The connection string `Data Source=../../../data/gym.db` is relative to the Web content root (`src/ChatApi/ChatApi.Web`), so the file always lands in `<repo root>/data/`. Deleting `data/gym.db*` and restarting resets the data.
* The model host must run before chat requests are sent. If it does not answer, `POST /chat/message` returns 503 after the OpenAI client's retries (about 15 s). The other endpoints do not need it.
* Only the local Development setup exists. There is no container image, deployment or production configuration.
