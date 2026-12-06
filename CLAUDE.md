# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

A playground for building a .NET Web API that connects to an AI chatbot and performs actions. It is at an early stage: the chat endpoint currently echoes input and does not call any LLM yet.

## Commands

Run from the repo root (solution file is `ChatApi.slnx`, the new XML solution format; it needs a recent .NET SDK, and the project targets `net10.0`).

```bash
dotnet build ChatApi.slnx
dotnet run --project src/ChatApi          # http://localhost:5080 (launchSettings "http" profile, Development env)
```

- Manual request: [src/ChatApi/ChatApi_post_chat_message.http](src/ChatApi/ChatApi_post_chat_message.http) (`POST /chat/message` with `{ "message": "..." }`).
- OpenAPI document is served only in Development, at `/openapi/v1.json`.
- There is no test project yet.

## Architecture

- Single ASP.NET Core project, [src/ChatApi](src/ChatApi), using MVC controllers (`AddControllers` + `MapControllers`), not minimal APIs.
- DI registrations live in the local `ConfigureServices` function at the bottom of [Program.cs](src/ChatApi/Program.cs). Add new services there.
- Request and response DTOs are `sealed record`s in `Models/`. Validation is done with DataAnnotations on record parameters; `[ApiController]` returns a 400 `ValidationProblemDetails` automatically.
- `Services/` (`SingletonService`, `ScopedService`, `TransientService`) are a DI-lifetime experiment, not domain services. The commented-out constructor dependencies are deliberate: they show captive-dependency and circular-dependency cases. Don't "clean them up" unless asked.
- `UserSecretsId` is set in the csproj. Put secrets such as API keys in `dotnet user-secrets`, not in `appsettings.json`.

## Conventions

- `<Nullable>enable</Nullable>` with `<WarningsAsErrors>Nullable</WarningsAsErrors>`: nullable warnings fail the build.
- Use file-scoped namespaces and `sealed` classes and records, as the existing code does.
- Architecture Decision Records go in `docs/adr/` and follow the MADR template in [template/adr-template.md](template/adr-template.md). Always create them with the `adr` skill ([.claude/skills/adr/SKILL.md](.claude/skills/adr/SKILL.md)), which handles numbering, clarifying questions, alignment checks and superseding.
