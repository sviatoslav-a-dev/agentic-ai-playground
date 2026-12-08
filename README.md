# agentic-ai-playground

A proof of concept (PoC) of **model tool calling** in a .NET 10 Web API. A chat endpoint sends the conversation to an LLM (local Ollama by default), the model decides which of the server's tools to call, the server runs them for the calling gym member and returns the result as structured data plus a short sentence. The domain is a fictional gym ERP (members, classes, bookings) on a seeded SQLite database.

It is a learning playground, not a product: no real authentication, no UI, no production setup, only fictional data.

## What the PoC shows

- **Tool calling through `IChatClient`** (Microsoft.Extensions.AI) with function-invocation middleware. The provider is swappable by configuration: any OpenAI-compatible host works, such as Ollama or the Gemini API free tier.
- **Results come from the server, not the model.** The reply sentences and data blocks are built from business-logic results, so the model cannot invent bookings or classes.
- **Predictable failures.** An unexpected tool error, an unknown tool or an unbindable argument gives a fixed 503. A model failure also gives 503. Nothing is sent back to the model to "retry".

### Token saving

- **One model call per message.** The model only picks the tools. The function-invocation middleware stops after the model's batch of tool calls, so there is no second "summarize the tool result" request.
- **Minimal data between the model and the server.** The model sends only a tool name and a few small arguments. The tool results (booking and class lists) go straight to the client and never back to the model, so the prompt does not grow with the data.
- **Several tools, still one request.** When a message needs both tools, the model returns both calls in one response and both run.
- **Thinking turned off** for the model by default, so no tokens go to hidden reasoning.
- **Small, bounded context.** The server keeps no conversation state. The client sends the history (at most 20 items) and keeps only the reply sentences in it, not the data blocks.
- **Short tool schemas.** Each tool has at most three optional arguments, and the server fills the defaults (range, scope) and resolves them itself.

### Security

- **No member id leakage.** The caller comes from the `X-Member-Id` header and is bound to the tools on the server. No message, tool schema or tool argument sent to the model contains it, so the model cannot pick, guess or leak another member's id. This is checked in the Trace log.
- **No internal ids in responses.** No response contains a member, class session or booking id.
- **The model only has read-only tools,** bound to the caller. It cannot book, cancel or touch another member's data, and it never receives tool output it could be talked into repeating.
- **Controlled errors.** Failures return a fixed message with no id and no exception text, and a bad header never echoes the value or reveals which members exist.
- **Known limits:** `X-Member-Id` is a stand-in for authentication and proves nothing, and the client controls the history. Both are acceptable only while the tools just read data. See the [known gaps](docs/architecture/overview.md#known-gaps).

## AI features

The model can use two read-only tools. It chooses them from the message text, so the wording can be natural.

| Tool | What it does | Arguments (all optional) | Example messages |
|------|--------------|--------------------------|------------------|
| `list_my_bookings` | Lists the caller's own bookings. Cancelled bookings are never listed. | `scope`: `upcoming` (default), `past`, `all` | "What are my bookings?", "Which classes did I attend?", "Show all my bookings" |
| `find_classes` | Finds class sessions with free places and whether the caller has booked them. | `class_name`: exact name, ignoring case. `from_day`, `to_day`: UTC days from today, inclusive. The default range is 7 days and the maximum 31. | "What classes are on this week?", "Any yoga classes?", "What's on tomorrow?", "What's on next week?" |

Notes:

- When one message needs both tools ("Show my bookings and this week's classes"), both run and you get both blocks.
- **Not supported yet:** booking a class and cancelling a booking. The assistant says so plainly when asked.
- Days are UTC days counted from today, and weekday names such as "Thursday" are not resolved to dates. `qwen3:8b` can answer "Is there yoga on Thursday?" with its own day range. See the known gaps in the [architecture overview](docs/architecture/overview.md#known-gaps).

## Sample run

Real answers from `qwen3:8b` on Ollama, run on 8 Dec 2026 against the seeded database. Each row is a separate request with no history. The "Tool call" column is what the model sent, taken from the Trace log. Every message made exactly one model request (13 messages, 13 requests). Counts depend on the seeding day.

| Member | Message | Tool call (from the model) | `blocks` | `response` |
|--------|---------|----------------------------|----------|------------|
| 1 | What are my bookings? | `list_my_bookings(scope: "upcoming")` | `MemberBookings`, 4 items | You have 4 upcoming bookings. |
| 1 | Which classes did I attend? | `list_my_bookings(scope: "past")` | `MemberBookings`, 3 items | You have 3 past bookings. |
| 1 | Show all my bookings | `list_my_bookings(scope: "all")` | `MemberBookings`, 7 items | You have 7 bookings. |
| 12 | What are my bookings? | `list_my_bookings(scope: "upcoming")` | `MemberBookings`, 0 items | You have no upcoming bookings. |
| 1 | What classes are on this week? | `find_classes(from_day: 0, to_day: 6)` | `ClassSessions`, 9 items | There are 9 classes from Tue 8 Dec to Mon 14 Dec. |
| 1 | Any yoga this week? | `find_classes(class_name: "Yoga", from_day: 0, to_day: 6)` | `ClassSessions`, 1 item | There is 1 Yoga class from Tue 8 Dec to Mon 14 Dec. |
| 1 | What's on tomorrow? | `find_classes(from_day: 1, to_day: 1)` | `ClassSessions`, 2 items | There are 2 classes on Wed 9 Dec. |
| 1 | What's on next week? | `find_classes(from_day: 7, to_day: 13)` | `ClassSessions`, 8 items | There are 8 classes from Tue 15 Dec to Mon 21 Dec. |
| 1 | Is there Zumba? | `find_classes(class_name: "Zumba")` | `ClassSessions`, 0 items | There is no class called Zumba. |
| 1 | Show my bookings and this week's classes | `list_my_bookings(scope: "upcoming")` and `find_classes(from_day: 0, to_day: 6)`, in one model response | `MemberBookings` (4), then `ClassSessions` (9) | You have 4 upcoming bookings.<br>There are 9 classes from Tue 8 Dec to Mon 14 Dec. |
| 1 | Hello | none | none | Hello! How can I assist you today? (the model's own text) |
| 1 | Book me a yoga class | none | none | I cannot book a class for you. Please use the gym's booking system or contact the front desk for assistance. (the model's own text) |
| 1 | Is there yoga on Thursday? | `find_classes(from_day: 3, to_day: 7)`, with no `class_name` | `ClassSessions`, 6 items | There are 6 classes from Fri 11 Dec to Tue 15 Dec. **Wrong:** this is the known `qwen3:8b` limitation. It ignored "yoga" and made up a day range. |

All 13 requests returned 200 in 0.3 to 1.2 seconds, apart from the first one (7 s, while the model loaded). The model's tool arguments decide the result, so a small model can pick the wrong ones, as in the last row. The server still returns only real data for what was asked.

## How to call them

Prerequisites: .NET 10 SDK and [Ollama](https://ollama.com) with the chat model. Details and other model hosts are in [docs/setup.md](docs/setup.md).

```bash
ollama pull qwen3:8b                           # once, about 5 GB
dotnet run --project src/ChatApi/ChatApi.Web   # http://localhost:5080, creates and seeds data/gym.db
```

Send a message as a seeded member (ids 1 to 12) with the `X-Member-Id` header:

```bash
curl -X POST http://localhost:5080/chat/message \
  -H "Content-Type: application/json" \
  -H "X-Member-Id: 1" \
  -d '{ "message": "Any yoga this week?" }'
```

The body is `{ "message": "...", "history": [ { "role": "User" | "Assistant", "text": "..." } ] }`. The server keeps no conversation state, so the client sends earlier turns in `history`, oldest first.

More ready-made requests, including error cases, are in [src/ChatApi/ChatApi.Web/sample-requests](src/ChatApi/ChatApi.Web/sample-requests). The first request after Ollama starts is slow while the model loads. To see each model request and tool call, start the app with `Logging__LogLevel__Microsoft.Extensions.AI=Trace`.

## What you get back

A `200` response always has the same shape:

| Field | Meaning |
|-------|---------|
| `response` | A short sentence per tool that ran, one per line, written by the server. When no tool ran, the model's own text. |
| `receivedAt` | UTC time of the request. |
| `blocks` | One block per tool run, in call order: `{ kind, items }`. Empty when no tool ran. A tool with no matches still returns its block with `items: []`. |
| `proposedAction` | Always `null` for now. Reserved for the booking features. |

Example for "Any yoga this week?" (member 1):

```json
{
  "response": "There are 2 Yoga classes from Tue 8 Dec to Mon 14 Dec.",
  "receivedAt": "2026-12-08T10:15:00Z",
  "blocks": [
    {
      "kind": "ClassSessions",
      "items": [
        {
          "className": "Yoga",
          "startsAt": "2026-12-08T18:00:00Z",
          "endsAt": "2026-12-08T19:00:00Z",
          "room": "Studio A",
          "trainerName": "Daniel Okafor",
          "capacity": 15,
          "freePlaces": 13,
          "isFull": false,
          "bookedByMe": true
        }
      ]
    }
  ],
  "proposedAction": null
}
```

Block kinds and item fields (times are UTC; the full contracts are in the specs):

| Block `kind` | From tool | Item fields |
|--------------|-----------|-------------|
| `MemberBookings` | `list_my_bookings` | `className`, `startsAt`, `endsAt`, `room` (or `null`), `trainerName`, `status` (`Booked`, `Attended`, `NoShow`) |
| `ClassSessions` | `find_classes` | `className`, `startsAt`, `endsAt`, `room` (or `null`), `trainerName`, `capacity`, `freePlaces`, `isFull`, `bookedByMe` |

Other statuses:

| Status | When |
|--------|------|
| 400 | Empty message or an invalid history role. `ValidationProblemDetails`. |
| 401 | `X-Member-Id` is missing, malformed, repeated or names no member. Always the same body, and the body is not validated. The model is not called. |
| 503 | The model host is down, or a tool failed, was unknown or got an argument it could not bind. A fixed `ProblemDetails` with no id or exception text. |

## Other endpoints

Plain REST endpoints over the same data, without the model: class-session search (`GET /class-sessions`) and a member's bookings (`GET` and `POST /members/{memberId}/bookings`). In Development the OpenAPI document is at `/openapi/v1.json`.

## Documentation

- [docs/README.md](docs/README.md): map of the documentation.
- [Architecture overview](docs/architecture/overview.md): principles, stack, known gaps and C4 diagrams.
- Feature specs: [member context](docs/features/chat-member-context/spec.md), [list my bookings](docs/features/chat-list-my-bookings/spec.md), [find classes](docs/features/chat-find-classes/spec.md).
- [Decisions (ADRs)](docs/adr/), especially [0005](docs/adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) (model call) and [0009](docs/adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) (tool calling).
- [CLAUDE.md](CLAUDE.md): build commands and the rules for working in this repo.
