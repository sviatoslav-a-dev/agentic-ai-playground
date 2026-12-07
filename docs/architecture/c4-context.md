---
level: context
status: current
date: 2026-12-07
---

# Context: ChatApi

## Scope

Who uses ChatApi and which external systems it depends on. It leaves out everything inside the system, including the SQLite database, which is part of ChatApi (see [c4-containers.md](c4-containers.md)).

## Diagram

```mermaid
flowchart TB
    developer["<b>Developer</b><br/>[Person]<br/>Calls the API through<br/>the .http files"]
    chatApi["<b>ChatApi</b><br/>[Software System]<br/>Chat through an AI model,<br/>class-session search, bookings"]
    ollama["<b>Ollama</b><br/>[External System]<br/>Local chat model host<br/>(default, qwen3:8b)"]
    gemini["<b>Gemini API</b><br/>[External System]<br/>Hosted chat model<br/>(optional)"]

    developer -- "Chats, searches sessions,<br/>lists and books classes<br/>[HTTP/JSON]" --> chatApi
    chatApi -- "Sends the conversation<br/>[HTTP, OpenAI-compatible]" --> ollama
    chatApi -. "Same, when configured<br/>[HTTPS, OpenAI-compatible]" .-> gemini

    classDef person fill:#08427b,stroke:#052e56,color:#fff
    classDef system fill:#1168bd,stroke:#0b4884,color:#fff
    classDef container fill:#438dd5,stroke:#2e6295,color:#fff
    classDef component fill:#85bbf0,stroke:#5d82a8,color:#000
    classDef external fill:#999999,stroke:#6b6b6b,color:#fff
    class developer person
    class chatApi system
    class ollama,gemini external
```

## Elements

| Element | Type | Responsibility | Code or doc |
|---------|------|----------------|-------------|
| Developer | person | Calls the API by hand to try the chat and the gym actions. There is no end-user interface yet. | [ChatApi_post_chat_message.http](../../src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http), [ChatApi_member_bookings.http](../../src/ChatApi/ChatApi.Web/sample-requests/ChatApi_member_bookings.http) |
| ChatApi | system | Forwards chat conversations to a model; searches class sessions; lists and creates a member's bookings in the gym database. | [src/ChatApi](../../src/ChatApi) |
| Ollama | external system | Serves the chat model locally at `http://localhost:11434/v1`. Default host. | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) |
| Gemini API | external system | Hosted alternative, reached through the same OpenAI-compatible client when `ChatModel:Endpoint`, `Model` and `ApiKey` point to it. | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) |

## Relationships

| From | To | What flows | Protocol |
|------|----|-----------|----------|
| Developer | ChatApi | Chat message with history; class-session search; booking list and booking requests | HTTP/JSON |
| ChatApi | Ollama | System prompt, history and new message; model reply | HTTP/JSON (OpenAI chat-completions) |
| ChatApi | Gemini API | Same as for Ollama, with an API key | HTTPS/JSON (OpenAI chat-completions) |

## Notes

* Only one model host is used at a time. Which one is decided by configuration, not code.
* With the default setup nothing leaves the developer's machine. Prompts sent to the Gemini free tier may be used by Google, which is acceptable only because the gym data is fictional.
* Gym members do not use the system yet. A member-facing chat client and authentication are future work; see Known Gaps in [overview.md](overview.md#known-gaps).
