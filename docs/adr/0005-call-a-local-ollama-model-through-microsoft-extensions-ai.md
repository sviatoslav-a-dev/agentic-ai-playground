---
status: accepted
date: 2026-12-06
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Call a local Ollama model through Microsoft.Extensions.AI, behind a switchable OpenAI-compatible endpoint

## Context and Problem Statement

The playground exists to learn how a .NET Web API connects to an AI chatbot that later performs gym actions. After [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) and [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) the solution has a BusinessLogic layer with real booking and session-search services, but `POST /chat/message` still goes to `ChatService`, which returns `"Echo: {message}"`. ADR-0003 left "calling an LLM and registering these services as tools" for a later ADR.

The next step is to replace the echo with a real model reply. This is the project's first external dependency, and the project requires it to be free of charge. It is a learning tool, not a product, so getting it running should take a few commands rather than an account, a billing setup and a cloud deployment.

Which model host and which .NET library should the chat endpoint use, and how should a conversation of several turns reach the model, so that the integration costs nothing, is easy to set up, and leaves a clear path to tool calling?

## Decision Drivers

* Free of charge: no paid API, no credit card, and no free trial that expires.
* Simple setup: one install and a few commands, with configuration in `appsettings.json` and secrets in `dotnet user-secrets`.
* Learning value: use the mainstream .NET abstractions, so that what is learned carries over to other projects and to the later tool-calling step.
* Provider independence: hosts can be swapped without code changes. Free offers come and go: GitHub Models, a common free option for .NET samples, was retired on 30 July 2026.
* Ready for tool calling: the chosen library and model must support function calling, so the next ADR can expose `IBookingService` and `IClassSessionService` as tools.
* Several turns: the agent must be able to ask a follow-up question ("which class?") and understand the answer.
* Fit ADR-0002 and ADR-0004: the model call lives in `ChatService` in BusinessLogic, controllers don't depend on AI types, BusinessLogic keeps its own types, and Web DTOs are mapped with `IMapper`.
* Small change: no schema change, no new project, and the response shape of `POST /chat/message` stays as it is.

## Considered Options

Model host:

* Local Ollama by default, behind a configurable OpenAI-compatible endpoint that can point to the Google Gemini API free tier
* Local Ollama only
* Hosted free tier only (Google Gemini API)
* Docker Model Runner
* A paid hosted API (for example OpenAI or Anthropic)

.NET library:

* Microsoft.Extensions.AI (`IChatClient`)
* Microsoft Agent Framework
* Semantic Kernel
* Raw HTTP against the OpenAI-compatible chat-completions API

Conversation history:

* The client sends the previous turns with every request; the server is stateless
* The server keeps the history in memory per conversation id
* Single turn only (today's `{ message }` contract)
* History persisted in SQLite

Keeping the echo is not considered: it is the state this ADR exists to change.

## Decision Outcome

Chosen options: "Local Ollama by default, behind a configurable OpenAI-compatible endpoint that can point to the Google Gemini API free tier", "Microsoft.Extensions.AI (`IChatClient`)" and "The client sends the previous turns with every request; the server is stateless".

* **Local Ollama** is the only option that is free with no account, no rate limits and no data leaving the developer's machine, and quantized 8B models that support tool calling run on common developer hardware. Talking to it through its **OpenAI-compatible endpoint** means the same code reaches the Gemini free tier, or any other OpenAI-compatible host, by changing configuration. This covers both the provider-independence driver and the case where the local model is too weak.
* **Microsoft.Extensions.AI** is the thinnest mainstream abstraction. `IChatClient` is the seam that every provider implements, and its `UseFunctionInvocation()` middleware is how the next ADR will add tools. Microsoft Agent Framework is built on the same `IChatClient`, but its added value (agents, sessions, tool orchestration) is unused while this step has no tools and no server-side state. Adopting it is deferred to the tool-calling ADR, and the migration is small because it wraps the same client.
* **Client-sent history** supports several turns with no storage, no expiry and no schema change. It is also how chat-completions APIs work, so the learner sees the real shape of the protocol.

This ADR covers the model call only. Tools, member identity for tools, streaming and server-side conversations are follow-up decisions.

### Implementation outline

* **Setup (once per machine):** install Ollama, then run `ollama pull qwen3:8b` (about 5 GB). Ollama serves an OpenAI-compatible API at `http://localhost:11434/v1`. `CLAUDE.md` gets these steps, and its "echoes input" statement is updated.
* **Configuration:** a new `ChatModel` section in `appsettings.json` with `Endpoint` (`http://localhost:11434/v1`), `Model` (`qwen3:8b`) and `TimeoutSeconds` (long enough for the first request, which loads the model into memory). `ApiKey` is never in `appsettings.json`. Ollama ignores the key, so a placeholder is used when none is configured. To switch to Gemini, set `ChatModel:Endpoint` to `https://generativelanguage.googleapis.com/v1beta/openai/`, `ChatModel:Model` to a current free-tier model, and `ChatModel:ApiKey` with `dotnet user-secrets set ... --project src/ChatApi/ChatApi.Web`.
* **BusinessLogic:**
  * Add the `Microsoft.Extensions.AI` and `Microsoft.Extensions.AI.OpenAI` packages. BusinessLogic still does not depend on ASP.NET Core.
  * Add a `Chat/ChatModelOptions` class (options pattern) with `Endpoint`, `Model`, `TimeoutSeconds` and `ApiKey`, validated with DataAnnotations. `AddBusinessLogic()` keeps its signature and registers one singleton `IChatClient` with `AddChatClient`: its factory reads `IOptions<ChatModelOptions>` and builds an `OpenAIClient` pointed at the configured endpoint, converted with `AsIChatClient()`, so that middleware such as logging (`UseLogging()`) and later `UseFunctionInvocation()` can be added in one place. Provider-specific types appear only in this registration. The client is built once, so a configuration change needs a restart.
  * Add `Chat/ChatTurn` (role and text) and a `ChatTurnRole` enum with `User` and `Assistant`. `IChatService.SendMessageAsync` takes the new message and the previous turns.
  * `ChatService` depends only on `IChatClient`. It builds the message list from a fixed system prompt (a gym assistant that cannot perform actions yet), the previous turns and the new user message, then calls `GetResponseAsync` and returns `ChatReply` with the reply text and a UTC timestamp.
  * Provider failures (endpoint unreachable, timeout, rate limit or other error responses) are returned as an outcome, following the pattern of `BookingOutcome`, and are not thrown to the controller.
* **Web:**
  * `ConfigureServices` in `Program.cs` binds the `ChatModel` section to `ChatModelOptions` with `AddOptions<ChatModelOptions>().Bind(...).ValidateDataAnnotations().ValidateOnStart()`, before it calls `AddBusinessLogic()`. Missing or invalid settings fail at startup.
  * `ChatMessageRequest` becomes `{ message, history? }`. `history` is an optional, size-limited array of `{ role, text }` items, validated with DataAnnotations. Roles are bound as strings, and only `User` and `Assistant` are accepted, so a client cannot replace the system prompt. Existing requests with only `message` keep working.
  * The history items are mapped to `ChatTurn` with `IMapper`, with the rules in `WebMappingRegister` (ADR-0004).
  * The response stays `{ response, receivedAt }`. A provider failure becomes a 503 `ProblemDetails` that suggests checking that the model host is running.
  * `ChatApi_post_chat_message.http` gets a request with several turns.
* **DataAccess:** unchanged: no entities, no migration.

### Consequences

* Good, because the chat endpoint returns real model replies at no cost, and with the default setup nothing leaves the developer's machine.
* Good, because the provider is configuration: Ollama, Gemini, LM Studio or Docker Model Runner, and later a paid API, need no code change.
* Good, because `IChatClient` is the hook for the next step: tools are added with `UseFunctionInvocation()` and `AIFunctionFactory` in the same registration, and Agent Framework can wrap the same client.
* Good, because the server stays stateless: no storage, no session expiry, and every request can be reproduced from the `.http` file.
* Good, because `ChatService` depends only on `IChatClient`, so a fake client can test it without a model once a test project exists.
* Bad, because local 8B models are noticeably weaker than hosted frontier models. Replies can be wrong or ignore instructions, and tool calling will be less reliable.
* Bad, because each developer machine needs Ollama installed and the model downloaded, and the first request after Ollama starts is slow while the model loads.
* Bad, because the client controls the history and can invent assistant turns. That is harmless while the model cannot act, but it must be revisited before tools act on behalf of a member.
* Bad, because the requests grow with the conversation, and the model's context window limits how long a conversation can be.
* Bad, because the OpenAI-compatible layers of Ollama and Gemini are not identical to OpenAI, so some features (for example thinking output or details of tool calling) can behave differently per host.
* Neutral, because the Gemini fallback depends on Google's free-tier terms, which change often. Free-tier prompts may be used to improve Google's products, which is acceptable only because the gym data is fictional.

### Confirmation

* Build: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
* Schema unchanged: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes.
* Code review checks the following:
  * `ChatService` depends on `IChatClient`, not on `OpenAIClient` or any other provider type.
  * Controllers do not use Microsoft.Extensions.AI types.
  * No API key is in `appsettings.json` or any committed file.
  * The `IChatClient` registration lives in `AddBusinessLogic`, and `ChatModelOptions` is bound and validated on start in `ConfigureServices`.
* Manual checks through `ChatApi_post_chat_message.http`, with Ollama running and `qwen3:8b` pulled:
  * `{ "message": "hi" }` returns 200 with a model reply, not an echo.
  * A request whose `history` states a fact ("my name is Ann"), followed by a message that asks about it, gets an answer that uses the fact.
  * An empty message, and a history item with a role other than `User` or `Assistant`, return a 400 `ValidationProblemDetails`.
  * With Ollama stopped, the request returns a 503 `ProblemDetails` (after the OpenAI client's retries, about 15 s).
  * With `ChatModel:Model` empty, the app does not start.
  * After setting the Gemini endpoint, model and API key with user-secrets, the same requests work without a code change.
* Once a test project exists, add `ChatService` tests with a fake `IChatClient`, covering the message order (system prompt, history, new message) and the failure outcome.

## Pros and Cons of the Options

### Local Ollama by default, behind a configurable OpenAI-compatible endpoint that can point to the Google Gemini API free tier

* Good, because the default is free, needs no account, has no rate limits and works offline.
* Good, because one code path serves every OpenAI-compatible host, so a free host disappearing (as GitHub Models did) costs a config change.
* Good, because Gemini can be switched in when a stronger model is needed for an experiment.
* Neutral, because the OpenAI-compatible endpoint of Ollama exposes a subset of its native API, which is enough for chat and tools.
* Bad, because two hosts mean two sets of quirks to test against.

### Local Ollama only

* Good, because it has the fewest settings and no API key at all.
* Good, because data never leaves the developer's machine.
* Bad, because the playground is limited to models that fit on local hardware, with no way to try a stronger model without code changes.

### Hosted free tier only (Google Gemini API)

* Good, because nothing has to be installed and the models are much stronger than a local 8B model.
* Bad, because it needs a Google account and an API key, and the free-tier limits are low and change without notice.
* Bad, because free-tier prompts may be used by the provider, and the app stops working offline.

### Docker Model Runner

* Good, because it runs models with Docker, which many developers already have, and it also exposes an OpenAI-compatible API, so it remains usable through the chosen endpoint setting.
* Neutral, because it is equivalent to Ollama for this decision.
* Bad, because fewer .NET guides and samples use it, which makes learning and troubleshooting harder.

### A paid hosted API (for example OpenAI or Anthropic)

* Good, because it offers the strongest models and the most reliable tool calling.
* Bad, because it costs money, which fails the free-of-charge driver. It stays reachable through the endpoint setting if that ever changes.

### Microsoft.Extensions.AI (`IChatClient`)

* Good, because it is the standard .NET abstraction for chat models, with a small API: `GetResponseAsync`, `ChatMessage` and `ChatRole`.
* Good, because it supports tools through `UseFunctionInvocation()` and `AIFunctionFactory`, and Agent Framework builds on it.
* Good, because the OpenAI adapter works with any OpenAI-compatible endpoint.
* Bad, because history, agent instructions and tool orchestration beyond automatic invocation are left to the application.

### Microsoft Agent Framework

* Good, because it reached version 1.0 in April 2026 and is Microsoft's framework for agents, sessions, middleware and multi-agent workflows.
* Good, because it accepts any `IChatClient`, so it can be adopted later without changing the provider setup.
* Bad, because in this step, with no tools and a stateless server, it adds a package and concepts (agents, sessions) without adding behaviour.

### Semantic Kernel

* Good, because many existing .NET AI samples use it.
* Bad, because Agent Framework replaces it as Microsoft's agent framework, so learning it now teaches an API on its way out.
* Bad, because it brings its own abstractions (kernel, plugins) on top of Microsoft.Extensions.AI.

### Raw HTTP against the OpenAI-compatible chat-completions API

* Good, because it shows the wire protocol, including the tool-call loop, with no abstraction in between.
* Bad, because the request and response types, error handling and later the tool-call loop must all be written and maintained by hand.
* Bad, because what is learned is less reusable than the standard abstraction.

### The client sends the previous turns with every request; the server is stateless

* Good, because there is nothing to store or expire, and every conversation can be replayed from a request file.
* Good, because it matches how chat-completions APIs work.
* Bad, because the client can alter the history, and requests grow with every turn.

### The server keeps the history in memory per conversation id

* Good, because requests stay small and the client cannot alter earlier turns.
* Bad, because history is lost on restart, and the server needs ids, expiry and memory limits.

### Single turn only (today's `{ message }` contract)

* Good, because it needs no contract change.
* Bad, because the agent cannot ask a follow-up question and understand the answer, which the booking flow from ADR-0003 needs.

### History persisted in SQLite

* Good, because conversations survive restarts and can be inspected.
* Bad, because it needs new entities and a migration, which is more than the first model call justifies.

## More Information

* Builds on [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) (the model call lives in `ChatService` in BusinessLogic), [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) (this ADR covers the "call an LLM" half of its follow-up) and [ADR-0004](0004-use-mapster-for-object-mapping-between-layers.md) (history items are mapped with `IMapper`). None of them is superseded.
* Follow-up decisions this ADR leaves open:
  * Tool calling: exposing `IClassSessionService` and `IBookingService` as tools, and whether to adopt Microsoft Agent Framework at that point.
  * Member identity for tool calls, until the authentication ADR from ADR-0003 exists.
  * Whether client-sent history is still acceptable once tools can change data.
  * Streaming replies.
  * A gym time-zone setting, so the agent can turn "tomorrow at noon" into UTC.
* Revisit the host if `qwen3:8b` proves too unreliable for tool calling (try a larger local model or the Gemini setting first), or if the Gemini free tier changes in a way that breaks the fallback.
* Points to check during implementation:
  * Qwen3 is a thinking model. If its reasoning text appears in replies through the OpenAI-compatible endpoint, turn thinking off or choose another model.
  * Pin the latest stable versions of `Microsoft.Extensions.AI` and `Microsoft.Extensions.AI.OpenAI` from NuGet.
* References:
  * [Microsoft.Extensions.AI `IChatClient`](https://learn.microsoft.com/dotnet/ai/ichatclient)
  * [Tool calling in Microsoft.Extensions.AI](https://learn.microsoft.com/dotnet/ai/conceptual/calling-tools)
  * [Microsoft Agent Framework 1.0](https://devblogs.microsoft.com/agent-framework/microsoft-agent-framework-version-1-0/)
  * [Gemini API OpenAI compatibility](https://ai.google.dev/gemini-api/docs/openai)
  * [GitHub Models retirement](https://github.blog/changelog/month/07-2026/)
