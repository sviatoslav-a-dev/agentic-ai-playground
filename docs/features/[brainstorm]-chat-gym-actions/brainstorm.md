---
status: draft
date: 2026-12-07
---

# Chat gym actions: brainstorm

A working note, not a spec, design or ADR. It records the options and early choices for letting the chatbot act for the calling member. This work will not be delivered as one feature. It will be split into several features (see [Next steps](#next-steps)), each with its own `/spec`, `/tech-design` and any ADRs it needs. Delete this folder once those documents exist: every fact should have one home.

## Goal

Through `POST /chat/message`, a member can:

1. **Book a class for themselves.** The member id is never in the chat message or in a tool argument.
2. **List their bookings.**
3. **List the classes in the next 7 days.**

The chatbot should use few tokens, and data that does not depend on the member should be cached and shared between members.

## Early choices

These choices come from the brainstorm. Each one still goes through `/spec`, `/adr` or `/tech-design` before it counts.

| Topic | Choice | Rejected for now |
|---|---|---|
| Identity | An `X-Member-Id` request header, **required**: a missing or invalid header returns 400 and the chat does not run. The controller turns it into a `ChatRequestContext` that it passes to `ChatService`. A JWT claim replaces the header later; nothing below Web changes. | Real JWT now; `/members/{id}/chat` route |
| Request context | `ChatRequestContext` is a BusinessLogic record holding only `MemberId` for now. Later it can carry the member's role, gym id and similar facts without changing any signatures. | A bare `int memberId` parameter |
| Orchestration | Tool calling through `UseFunctionInvocation()`, with **server short-cuts**: tools are shaped around what the member wants, and read results go straight to the client, without a second model pass. | Pure agent loop; intent extraction with JSON only; Microsoft Agent Framework |
| How tools reach data | Tools call `IBookingService` and `IClassSessionService` **in-process**, never the HTTP endpoints. The REST endpoints and the chat tools are two front doors to the same services, so the same booking rules apply to both. | Calling our own HTTP API; MCP |
| REST endpoints | Stay as they are (`/members/{memberId}/bookings`, `/class-sessions`). | `/me/...` routes now |
| "My gym" | One gym, plus a configured **gym time zone** (IANA id) so "Thursday 6 pm" and "the next 7 days" resolve correctly. This also closes the time-zone gap in the [overview](../../architecture/overview.md#known-gaps). | Several clubs (a new entity and a migration) |
| "This week" | **The next 7 days** from today in the gym time zone. | Calendar week (Monday to Sunday) |
| Class list | Shows **every** session that is not cancelled. Full sessions and sessions the member has booked appear in the list with a note ("full", "booked by you"). | Hiding full or booked sessions |
| Writes | **Confirm before booking.** The model only proposes a booking. A typed reply such as "yes", "confirm" or "book" makes the booking (see [Confirming by text](#confirming-by-text)). | Booking as soon as the model decides |
| Ids | **No internal ids in text the member sees.** Proposals and lists describe sessions by class, day, time and room. | A visible `(ref B42)` |
| Confirmation fast path | **Deferred.** It is documented in [Confirming by text](#options-considered) for later. | Building it now |
| Scope | No cancelling. `MembershipPlan.MaxBookingsPerWeek` stays unenforced. | |

## How it fits the layers

```mermaid
sequenceDiagram
    actor M as Member (client)
    participant C as ChatController (Web)
    participant S as ChatService (BusinessLogic)
    participant L as IChatClient + UseFunctionInvocation
    participant T as GymChatTools (per request, holds ChatRequestContext)
    participant B as IBookingService / IClassSessionService

    M->>C: POST /chat/message { message: "Book yoga Thursday 6 pm", history }<br/>X-Member-Id: 7
    C->>S: SendMessageAsync(ChatRequestContext(MemberId: 7), message, history)
    S->>T: build tools for this context
    S->>L: system prompt + history + message, tools
    L-->>L: model picks propose_booking("Yoga", "2026-12-10", "18:00")
    L->>T: invoke tool
    T->>B: resolve the session in the gym time zone and check the booking rules
    T-->>L: result, Terminate after the last call of the batch
    L-->>S: response with the tool result
    S-->>C: ChatResult { text, proposedAction }
    C-->>M: 200 { response: "Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it." }
    M->>C: POST /chat/message { message: "yes", history }
    C->>S: SendMessageAsync(context, "yes", history)
    S->>L: same tools, Reasoning.Effort = None
    L-->>L: model picks confirm_pending_booking() (about 17 output tokens)
    L->>T: invoke tool
    T->>T: match the last assistant turn against the proposal template:<br/>Yoga, 2026-12-10 18:00 gym time, Studio A
    T->>B: find that session again (session 42), then BookClassAsync(7, 42)
    C-->>M: 200 { response: "Booked: Yoga, Thu 10 Dec 18:00." }
```

- **Web.** `ChatController` reads `X-Member-Id` (a token claim later), builds the `ChatRequestContext` and passes it to `ChatService`. It maps `ChatResult` to the response DTO. A missing or invalid header returns 400. The header only identifies the caller and proves nothing, which is acceptable while there is no authentication anywhere in the API.
- **BusinessLogic, `Chat/`.**
  - `IChatService.SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history)`. `ChatRequestContext` is a `sealed record` in `Chat/Models/`.
  - `ChatService` builds the tools **per request**, using `AIFunctionFactory` over a small `GymChatTools` class that holds the context.
  - The tools pass `context.MemberId` to the existing services as a parameter, as [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) requires.
  - No tool schema contains a member id, so neither the model nor a forged history can act for another member.
- **BusinessLogic, gym time.** A `GymOptions` section (time-zone id), plus `TimeProvider`, turns "Thursday" or "the next 7 days" into the UTC ranges that the services already take.
- **Composition.**
  - `UseFunctionInvocation()` goes into `AddChatModel` in `ConfigureBusinessLogic`, which is the place [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) set aside for it.
  - It is configured with the batch-aware `FunctionInvoker` described in [Findings](#terminate-with-several-tool-calls-in-one-response).
  - `Reasoning.Effort = None` is set on every call ([Findings](#thinking)).
  - `AllowConcurrentInvocation` stays `false`, because the tools share one scoped `GymDbContext`, which is not thread-safe.
  - The `IChatClient` stays a singleton; tools travel per call in `ChatOptions.Tools`.
- **DataAccess.** Probably unchanged. A repository method may be needed to load a range of sessions with their booking counts and the member's own bookings in one query.

### Tools

| Tool | Arguments (no member id) | What the server does |
|---|---|---|
| `list_my_bookings` | `scope`: `upcoming` \| `past` \| `all` | Calls `GetMemberBookingsAsync` and returns the list as data. |
| `find_classes` | `from?`, `to?` (gym-local dates; the description tells the model to leave them out unless the member names days), `class_name?` | Defaults to the next 7 days and clamps the range to start no earlier than today. Searches sessions, marks "full" and "booked by you", and returns the list as data. |
| `propose_booking` | `class_name`, `date`, `time?` | Resolves the session. One match returns a proposal written from the fixed template, with no ids. Several matches return the candidates. No match returns a reason. |
| `confirm_pending_booking` | none | Matches the last assistant turn against the proposal template, finds that session again and books it. |

Every tool treats an empty string as a missing argument, because the model sometimes sends `""` instead of leaving an argument out.

The model passes the class name and a date, not a session id. The server resolves the session, so a booking does not need a "search, then book" round trip.

### "In a single API request"

- **One endpoint for all intents.** `POST /chat/message` covers chat, bookings, the class list and booking proposals. The model chooses the tool.
- **Several intents in one message.** "Show my bookings and this week's classes" comes back as two tool calls in one model response. Both run and the response holds two data blocks. See the findings for how reliably qwen3:8b does this.
- **Confirming is a second request by design.** It usually costs no model tokens.

### Response shape (draft)

```json
{
  "response": "You have 2 upcoming bookings.",
  "receivedAt": "2026-12-07T10:00:00Z",
  "blocks": [ { "kind": "MemberBookings", "items": [ /* ... */ ] } ],
  "proposedAction": { "kind": "BookClass", "summary": "Yoga, Thu 10 Dec 18:00, Studio A" }
}
```

- `response` is a short sentence, and the client keeps only it in `history`, so long lists never go back to the model.
- `blocks` and `proposedAction` are new and optional, so existing clients keep working.
- `proposedAction` lets a UI show Yes/No buttons. A button just sends the text "yes", so there is one confirmation path for text clients and UIs.
- No internal ids anywhere in the chat response, including `blocks` items and `proposedAction`. Sessions and bookings are described by class, day, time and room. The REST endpoints keep their ids.
- [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) kept the response shape unchanged, so this change needs a new ADR.

## Confirming by text

The server is stateless and the history holds plain text turns, so the confirmation has to work with what the next request carries: the member's reply and the earlier turns.

**The key idea: no ids in the text.** The server writes the proposal text itself (`propose_booking` ends the loop) from one fixed template, for example:

> Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it.

The template holds exactly what identifies the session: the class name, the gym-local date and start time, and the room. When the member confirms, `confirm_pending_booking()` (no arguments) does the following:
1. Takes the **last assistant turn** from the history.
2. Matches it against the same template. The server wrote it, so a regex that mirrors the template is enough.
3. Finds the session again: class by name (`GymClass.Name` is unique), start time converted from the gym time zone to UTC, and the room.
4. Books it through `BookingService`, so all booking rules run again.

The model only decides *whether* the reply means yes. It never passes or sees a session id, and the member never sees one either.

### Options considered

| Option | How "yes" becomes a booking | Ids shown to the member | Model calls | Verdict |
|---|---|---|---|---|
| B1. Model path, re-resolve from the proposal text | As described above. | None | 1 (about 17 output tokens) | **Chosen.** 30 of 30 test replies were correct, with and without an id in the text ([Findings](#typed-confirmation-real-model-effort--none)) |
| B2. Model path, `(ref B42)` at the end of the proposal | The same, but the tool reads the session id from a visible reference instead of matching the details again. | The session id | 1 | Rejected: shows an internal id. Simpler, and exact even if two sessions ever share the class, time and room. |
| A. Fast path | `ChatService` checks two things before calling the model: the last assistant turn matches the proposal template, and the new message, normalized, is a confirmation word (`yes`, `y`, `confirm`, `book`, `book it`, `ok`, `sure`, `так`, `tak`…). If both hold, it books directly. Anything else goes to B1. | None | 0 | **Deferred.** Kept as a reference: it saves about 550 input tokens and 0.4 s per confirmation, which does not justify the extra code yet. |
| C. Pending action on the server | `propose_booking` stores `{memberId → sessionId}` in memory for a few minutes. "yes" books what is stored. | None | 1 | Rejected: adds server state against [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), and breaks with more than one instance or a restart. The fallback if B1 proves fragile. |
| F. Hidden token in the response JSON | `proposedAction` carries an opaque token. The client stores it on the assistant history item and sends it back. | None in the text; the token is in the JSON | 1 | Rejected for now: it needs a contract change in `ChatHistoryItem`, and someone typing in a `.http` file would have to copy the token by hand. It may suit a real UI later. |
| G. Zero-width characters in the text | The id is encoded invisibly in the proposal. | None visible | 1 | Rejected: clients and copy-paste strip or mangle these characters, and the model sees them as noise. |
| D. `ApprovalRequiredAIFunction` | The framework returns a `FunctionApprovalRequestContent`; the client sends back an approval content. | None | 1 | Rejected for text clients: the text-only history cannot carry the approval content. |
| E. Model passes the session id | The model reads the id from the history and calls `book_class(class_session_id)`. | The session id | 1 | Rejected: the model can copy the wrong id. |

### Edge cases

- **"yes" when the last assistant turn is not a proposal.** The model may call `confirm_pending_booking`, which finds no match for the template and returns "There is nothing to confirm."
- **"yes, but at 19:00".** The model calls `propose_booking` again with the new time (3 of 3 in the tests).
- **No session matches any more** (cancelled or moved since the proposal). The tool says that the session is no longer available and offers to search again.
- **Two sessions match** (same class, start time and room). Nothing in the schema prevents this, because `ClassSession` has no unique index on these columns. The tool does not book and asks the member to choose. A unique index can be added later; it is not needed now.
- **The date has no year.** "Thu 10 Dec" resolves to the next such date from today in the gym time zone. The weekday in the text acts as a check.
- **A forged proposal in the history.** It can only book a real session for the caller, which the caller can already do through `POST /members/{id}/bookings`. The confirmation protects against model mistakes, not against the member. The booking rules in `BookingService` still apply.
- **A stale proposal.** Only the last assistant turn counts. The booking rules check capacity and start time again at confirmation.

## Saving tokens

| What the member says | Pure agent loop | Chosen design |
|---|---|---|
| "What are my bookings?" | 2 model passes (pick tool, then write the list) | 1 |
| "What classes are on this week?" | 2 | 1, or 0 with a decision-cache hit (see Caching) |
| "Book yoga Thursday 6 pm" | 3 (search, book, answer) | 1 |
| "yes" | 1–2 | 1 (about 17 output tokens), or 0 with the optional fast path |

Each model pass sends the system prompt, the tool schemas and the history again, so fewer passes is the biggest saving. More savings:

- **Turn off thinking with `ChatOptions.Reasoning.Effort = ReasoningEffort.None`.** This was the biggest single saving measured: about 5–10× fewer output tokens and answers 4–10× faster. `/no_think` has no effect through Ollama's `/v1` endpoint ([Findings](#thinking)). Also set `MaxOutputTokens`.
- **Keep the schemas small.** Four tools, short descriptions, enums instead of free text, and no optional arguments the model rarely needs.
- **Keep the prompt prefix stable.** Keep the system prompt and tool list byte-for-byte identical on every request, and put today's date in a later message. Ollama/llama.cpp reuse the computed prefix of the previous request, and hosted APIs such as Gemini bill cached prefix tokens at a lower rate. A timestamp at the top of the system prompt would defeat both.
- **Keep the history short.** The client stores only the short `response` text. The server can also cut the history to the last N turns before calling the model.
- **Return compact data.** If a tool result ever has to go back to the model, send only the fields it needs, in short lines rather than verbose JSON.

## Caching and reuse between members

The rule: **cache the data and the decisions, never the model's final answers.**

| Cache | Shared between members? | Key | Invalidation | Notes |
|---|---|---|---|---|
| Class sessions of a 7-day window (schedule and free places) | Yes | `sessions:{fromDate}` (gym-local date) | Tag `class-sessions`, removed on every successful booking. A short TTL is the safety net. | `HybridCache` in BusinessLogic. The single process makes in-memory invalidation exact. |
| "Booked by you" marks | No | Not cached | Not cached | Computed per request from the member's bookings and laid over the shared list. |
| Decision cache: normalized first message to a read-only tool call | Yes | Normalized message text, first turn only (no history) | Prompt or tool version | "what classes are on this week" maps to `find_classes()` with no model pass. The data is still fetched fresh. Phase 2. |
| Semantic decision cache (embeddings) | Yes | Embedding similarity | Prompt or tool version | Catches paraphrases. Needs an embedding model and a threshold. Later, if at all. |
| Whole responses (`UseDistributedCache()`) | No | Not used | Not used | The key is the whole conversation, so cross-member hits are rare. A cached reply could skip a write or show stale personal data. Do not put it on the tool-enabled client. |

With local Ollama the tokens are free, so caching mainly saves time. With a hosted model it also saves money.

## Findings from the spike

Run on 2026-12-07 with Microsoft.Extensions.AI 11.0.1 and `qwen3:8b` (Q4_K_M) on local Ollama through its OpenAI-compatible `/v1` endpoint. The throwaway spike was not committed. The [re-check](#how-to-re-check) below repeats its main results.

### `Terminate` with several tool calls in one response

The test used a fake model that returns two tool calls in one response. Results were deterministic.

| Setup | Tools run | Model calls |
|---|---|---|
| No `Terminate` | both | 2 (the model writes a final answer) |
| The first tool sets `Terminate`; calls run one after another (default) | **only the first** | 1 |
| The second tool sets `Terminate` | both | 1 |
| The first tool sets `Terminate`, with `AllowConcurrentInvocation = true` | both | 1 |
| `MaximumIterationsPerRequest = 1` | both | 2 |
| **A custom `FunctionInvoker` sets `Terminate` after the last call of the batch** (`FunctionCallIndex == FunctionCount - 1`) | **both** | **1** |

**Consequence:** a tool must not set `Terminate` itself, or a second intent in the same message is silently dropped. Use the batch-aware `FunctionInvoker` and keep calls running one after another, because the tools share the scoped `GymDbContext`.

### Several intents in one message (real model)

| Prompt | Runs | Two calls (`list_my_bookings` + `find_classes`) |
|---|---|---|
| "Show me my bookings and the classes for the next 7 days." | 9 | 9 |
| "What have I booked, and what yoga classes are on this week?" | 9 | 9 (`class_name = Yoga` every time) |

The model reliably returns several tool calls in one response. It is not reliable at computing dates:
- **"this week":** it chose `12-07..12-13`, `12-07..12-14`, `12-05..12-12` and `12-02..12-08`, so the range sometimes started in the past.
- **"the next 7 days":** it chose `12-07..12-14` or no dates at all.
- **Empty values:** it once sent `class_name = ""` instead of leaving the argument out.

**Consequences:**
- **Dates:** the server owns the date range. `find_classes` defaults to the next 7 days, its description tells the model to leave out dates unless the member names specific days, and the server clamps the range to start no earlier than today.
- **Empty strings:** the tools treat an empty string as a missing argument.

### Thinking

| Switch | Output tokens (multi-intent prompt) | Time |
|---|---|---|
| Default (thinking on) | 261–729 | 6–16 s |
| `/no_think` at the end of the system prompt | 282–779 | 6–25 s, **no saving** |
| `ChatOptions.Reasoning = new() { Effort = ReasoningEffort.None }` | **67–74** | **1.5–1.7 s** |

The reasoning text is not returned through `/v1`, but it is generated and counted. `/no_think` has no effect through this endpoint. `Reasoning.Effort = None` (sent as `reasoning_effort: "none"`) turns thinking off. It cuts output about 5–10× and gave the more consistent answers. Set it in `ChatService` options, or as a default in the `IChatClient` registration.

### Typed confirmation (real model, `Effort = None`)

The history held "Book yoga on Thursday at 6 pm.", followed by a proposal. Each reply was run 3 times with each of two proposals:
- With an id: "Yoga, Thu 10 Dec 18:00, Studio A, 3 places left. Reply yes to book it. (ref B42)"
- Without ids: "Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it."

The results were the same for both proposals.

| Member's reply | Result (3 of 3 each) |
|---|---|
| `yes`, `confirm`, `book`, `ok`, `sure, go ahead`, `так`, `tak, poproszę` | `confirm_pending_booking()`: 17 output tokens, about 0.4 s |
| `yes but at 19:00 instead` | `propose_booking(Yoga, 2026-12-10, 19:00)` |
| `no thanks` | No tool; a short text reply ("Okay, no problem…") |
| `what about pilates?` | `find_classes(class_name = Pilates)` |

With thinking on, the same tests chose the right tool, but they sometimes invented arguments for `confirm_pending_booking` and wrote misleading text for "no thanks" ("Your booking … has been canceled").

**Consequences:**
- With `Effort = None`, the model path alone handled every reply correctly at almost no cost.
- The proposal does not need an id for the model to recognize a confirmation, so option B1 (re-resolve from the proposal text) works.
- The fast path (option A) would only save about 550 input tokens and 0.4 s per confirmation, so it is deferred.

### How to re-check

With Ollama running and `qwen3:8b` pulled, put this request in any `.http` file and send it:

```http
POST http://localhost:11434/v1/chat/completions
Content-Type: application/json

{
  "model": "qwen3:8b",
  "reasoning_effort": "none",
  "messages": [
    { "role": "system", "content": "You are a gym assistant. The member is already identified. Use the tools." },
    { "role": "system", "content": "Today is Monday 7 December 2026 in the gym's time zone." },
    { "role": "user", "content": "Show me my bookings and the classes for the next 7 days." }
  ],
  "tools": [
    { "type": "function", "function": { "name": "list_my_bookings", "description": "Lists the calling member's bookings.",
      "parameters": { "type": "object", "properties": { "scope": { "type": "string", "enum": ["upcoming", "past", "all"] } } } } },
    { "type": "function", "function": { "name": "find_classes", "description": "Lists class sessions. Default range: the next 7 days.",
      "parameters": { "type": "object", "properties": { "class_name": { "type": "string" } } } } }
  ]
}
```

Expected:
- `choices[0].message.tool_calls` holds **two** entries, `list_my_bookings` and `find_classes`.
- `usage.completion_tokens` is under about 100.

Then remove the `reasoning_effort` line and send it again: `completion_tokens` rises to several hundred. Send it 3–5 times, because the model is not deterministic.

To re-check the confirmation:
1. Replace the user message with three messages: the user turn, the assistant proposal and the reply, as in the table above.
2. Add a `confirm_pending_booking` tool with empty `properties`.
3. Expect one `confirm_pending_booking` call.

## Open questions

None for now. Answered in the brainstorm:

- **Unique sessions.** No unique index on (`GymClassId`, `StartsAt`, `Room`) for now. When two sessions match, the confirm tool asks the member to choose. The index can be added later with a migration.
- **Proposal wording.** The template "Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it." is accepted. Once the confirm tool parses it, later wording changes must stay parseable or keep the old pattern too.

## Next steps

A possible split into features, in delivery order:

1. **`chat-member-context`**: the `X-Member-Id` header, `ChatRequestContext`, the gym time zone, and the tool plumbing (`UseFunctionInvocation`, the batch-aware invoker, the response `blocks`). Needs an ADR for tool calling and the new response shape.
2. **`chat-list-my-bookings`**: the `list_my_bookings` tool.
3. **`chat-find-classes`**: the `find_classes` tool, the "full" and "booked by you" notes, and the shared `HybridCache`. The cache may need its own ADR.
4. **`chat-book-class`**: `propose_booking` and `confirm_pending_booking` (typed confirmation through the model; the session is found again from the proposal text). The fast path is deferred.
5. Later: the decision cache.

For each feature: `/spec`, then any `/adr`, then `/tech-design`, then `/implement`. Delete this brainstorm folder once the features have their own documents.
