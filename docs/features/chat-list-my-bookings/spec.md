---
status: implemented
date: 2026-12-08
owner: Sviatoslav.A
tech-design: tech-design.md
adrs: [ADR-0003, ADR-0005, ADR-0007, ADR-0008, ADR-0009]
---

# Chat: list my bookings

## Problem and Goal

A member who chats through `POST /chat/message` cannot ask about their own bookings: the assistant says it cannot look up gym data. This feature lets the member ask "What are my bookings?" in the chat and get their upcoming, past or all bookings as data the client can show, with a short sentence as the reply. It is also the first chat feature that lets the model call a tool, so it brings tool calling to the chat. It is done when a booking question returns the caller's bookings in a `MemberBookings` block, with one model call per message and no internal ids in the response.

## Non-goals

* No gym time zone. Everything stays UTC; the gym time zone moves to `chat-find-classes`.
* No other tools: no class search, no booking and no cancelling through the chat.
* No filters besides `scope`: no date ranges, no class-name filter and no status filter.
* No paging and no item limit.
* No caching.
* No change to the REST endpoints (`/members/{memberId}/bookings`, `/class-sessions`).
* No change to the request, to the `X-Member-Id` checks or to the 400 and 401 responses of `POST /chat/message`.
* No proposed actions: `proposedAction` stays `null`.

## Users and Scenarios

* Member, through an HTTP client: asks the chat for their upcoming, past or all bookings and gets them as a list.
* Member: asks something that is not about bookings and gets a model reply as today.
* Developer: sends chat requests from the `.http` files and checks the blocks and the replies.

## Requirements

| ID | Requirement |
|----|-------------|
| R1 | The chat must offer the model one tool, `list_my_bookings`, whose only argument is an optional `scope` with the values `upcoming`, `past` and `all`. The tool must list the bookings of the calling member, and its schema must contain no member id. |
| R2 | `upcoming` must select the bookings whose session starts strictly after the current UTC instant. `past` must select the bookings whose session starts at or before it, including a session in progress. `all` must select both. Cancelled bookings must never be listed. A missing, empty or unknown `scope` must be treated as `upcoming`. |
| R3 | Bookings of `upcoming` and `all` must be ordered by session start, earliest first. Bookings of `past` must be ordered by session start, latest first. Every matching booking must be listed; there is no item limit. |
| R4 | Each run of the tool must add one block with `kind` `MemberBookings` whose items are `{ className, startsAt, endsAt, room, trainerName, status }`. `startsAt` and `endsAt` are UTC, `room` may be `null`, and `status` is `Booked`, `Attended` or `NoShow`. When no booking matches, the block must still be present with `items: []`. No item may contain a member, class session or booking id. `proposedAction` must be `null`. |
| R5 | For each run of the tool, the server must write one sentence from these templates, where N is the number of items: `upcoming`: "You have N upcoming bookings.", "You have 1 upcoming booking.", "You have no upcoming bookings."; `past`: "You have N past bookings.", "You have 1 past booking.", "You have no past bookings."; `all`: "You have N bookings.", "You have 1 booking.", "You have no bookings." |
| R6 | When one model response holds several tool calls, every call must run, in call order. Each call must add its own block, even when two calls are identical, and `response` must hold the calls' sentences in call order, one per line. Any text the model wrote beside the tool calls must be dropped. |
| R7 | The model must be called exactly once per chat message, whether or not a tool runs. |
| R8 | When the model answers without a tool call, the response must hold the model's text, `blocks: []` and `proposedAction: null`, as today. When the model call fails, the response must be today's 503 `ProblemDetails`. |
| R9 | When a tool fails unexpectedly (for example a database error, or the member no longer exists when the tool runs), the response must be 503 `ProblemDetails` with `detail` "The assistant could not complete the request. Try again later." The body must contain no id and no exception text. |
| R10 | The assistant must tell the member that it can show their bookings, and must say plainly that it cannot find classes, book a class or cancel a booking when asked to. |
| R11 | Nothing sent to the model may contain the member id: not the messages and not the tool schema. |
| R12 | When the model calls a tool that does not exist, or sends an argument that cannot be bound to the tool's parameters (for example `scope` as a number), the response must be the R9 503 with the same `detail`, and no id or exception text in the body. The model must not be called again. |

## Acceptance Criteria

The criteria use the seeded sample data (members 1 to 9 have bookings, member 12 has none). "The model answers with …" means a scripted model that returns exactly that answer, so the criteria do not depend on the real model's choices. The last criterion checks the real model by hand.

### Upcoming bookings (R1, R2, R4, R5)

* **Given** member 1 exists with bookings, and the model answers with `list_my_bookings(scope: "upcoming")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "What are my bookings?" }`
* **Then** the status is 200; `blocks` holds one `MemberBookings` block whose items are exactly member 1's bookings that are not cancelled and whose session starts after now; `response` is "You have N upcoming bookings." (or the singular or "no" form) with N equal to the number of items; and `proposedAction` is `null`

### Past bookings (R2, R4, R5)

* **Given** member 1 exists with bookings, and the model answers with `list_my_bookings(scope: "past")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Which classes did I attend?" }`
* **Then** the block's items are exactly member 1's bookings that are not cancelled and whose session started at or before now, and `response` uses the `past` template with the matching count

### All bookings (R2, R4, R5)

* **Given** member 1 exists with bookings, and the model answers with `list_my_bookings(scope: "all")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Show all my bookings" }`
* **Then** the block's items are exactly member 1's bookings that are not cancelled, past and upcoming, and `response` uses the `all` template with the matching count

### Cancelled bookings are not listed (R2)

* **Given** a seeded member who has a cancelled booking, and the model answers with `list_my_bookings(scope: "all")`
* **When** `POST /chat/message` is sent with that member's `X-Member-Id`
* **Then** no item of the block has the class and start time of the cancelled booking, and no item has `status` `Cancelled`

### Session in progress counts as past (R2)

* **Given** member 1 has a booking that is not cancelled for a session that started before now and ends after now
* **When** the model answers with `list_my_bookings(scope: "past")`, and in a second request with `list_my_bookings(scope: "upcoming")`
* **Then** the booking is an item of the `past` block and not of the `upcoming` block

### Order of the items (R3)

* **Given** member 1 has several bookings that are not cancelled, past and upcoming
* **When** the model answers with `list_my_bookings` for `upcoming`, `past` and `all`, in three requests
* **Then** the `upcoming` and `all` items are ordered by `startsAt` ascending, and the `past` items by `startsAt` descending

### No bookings (R4, R5)

* **Given** member 12 exists and has no bookings, and the model answers with `list_my_bookings(scope: "upcoming")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 12` and `{ "message": "What are my bookings?" }`
* **Then** the status is 200, `blocks` is `[{ "kind": "MemberBookings", "items": [] }]` and `response` is "You have no upcoming bookings."

### Singular sentence (R5)

* **Given** a member with exactly one booking in the scope that the model asks for
* **When** the tool runs
* **Then** `response` is the singular form of that scope's template, for example "You have 1 past booking."

### Missing, empty or unknown scope (R2)

* **Given** member 1 exists with bookings
* **When** the model answers, in separate requests, with `list_my_bookings()`, `list_my_bookings(scope: "")` and `list_my_bookings(scope: "future")`
* **Then** each response has the same block and `response` as for `scope: "upcoming"`

### Item fields and no ids (R4)

* **Given** the requests of "All bookings"
* **When** the response body is read
* **Then** every item has exactly the fields `className`, `startsAt`, `endsAt`, `room`, `trainerName` and `status`; `startsAt` and `endsAt` are UTC; `status` is `Booked`, `Attended` or `NoShow`; and the body contains no member, class session or booking id

### Two calls in one model response (R6)

* **Given** member 1 exists with bookings, and the model answers with two calls in one response: `list_my_bookings(scope: "upcoming")`, then `list_my_bookings(scope: "past")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Show my upcoming and my past bookings" }`
* **Then** `blocks` holds two `MemberBookings` blocks, upcoming first and past second, and `response` is the upcoming sentence and the past sentence, in that order, one per line

### Identical calls (R6)

* **Given** the model answers with two calls of `list_my_bookings(scope: "upcoming")` in one response
* **When** the message is sent for member 1
* **Then** `blocks` holds two identical `MemberBookings` blocks, and `response` holds the same sentence twice, one per line

### Model text beside a tool call is dropped (R6)

* **Given** the model answers with the text "Sure, let me check." and a call of `list_my_bookings(scope: "upcoming")` in the same response
* **When** the message is sent for member 1
* **Then** `response` is only the upcoming sentence and does not contain "Sure, let me check."

### One model call per message (R7)

* **Given** a scripted model that counts its calls
* **When** a message is sent for which the model answers with a tool call, and another for which it answers with text only
* **Then** the model is called exactly once for each message

### No tool call (R8)

* **Given** the model answers with the text "Hi! How can I help you today?" and no tool call
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Hello" }`
* **Then** the status is 200, `response` is "Hi! How can I help you today?", `blocks` is `[]` and `proposedAction` is `null`

### Model failure (R8)

* **Given** the model host is stopped and member 1 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "What are my bookings?" }`
* **Then** the status is 503 with today's `ProblemDetails` body

### Tool failure (R9)

* **Given** the model answers with `list_my_bookings(scope: "upcoming")` and reading the bookings fails with an unexpected error
* **When** the message is sent for member 1
* **Then** the status is 503 with a `ProblemDetails` body whose `detail` is "The assistant could not complete the request. Try again later.", and the body contains no id and no exception text

### Unknown tool (R12)

* **Given** the model answers with a call of a tool that does not exist, `cancel_booking`
* **When** the message is sent for member 1
* **Then** the status is 503 with a `ProblemDetails` body whose `detail` is "The assistant could not complete the request. Try again later.", the body contains no id and no exception text, and the model was called once

### Unbindable argument (R12)

* **Given** the model answers with `list_my_bookings(scope: 5)`
* **When** the message is sent for member 1
* **Then** the status is 503 with the same `ProblemDetails` body as for an unknown tool, and the model was called once

### The member id does not reach the model (R1, R11)

* **Given** the chat client's logging is set to `Trace` and the model host is running
* **When** `POST /chat/message` is sent with `X-Member-Id: 7` and `{ "message": "What are my bookings?" }`
* **Then** the `Trace` log, which shows the messages, the tool calls and their arguments, has no message that names member 7; and the `list_my_bookings` schema has only the `scope` argument and no member id, checked by inspecting the schema the tool exposes

### Real model picks the tool (R1, R2, R8, R10)

* **Given** Ollama is running with `qwen3:8b`, and member 1 exists
* **When** these messages are sent by hand with `X-Member-Id: 1`, each in a new conversation: "What are my bookings?", "Which classes did I attend?", "Show all my bookings", "Hello" and "Book me a yoga class"
* **Then** the first three return one `MemberBookings` block with the `upcoming`, `past` and `all` sentence respectively; "Hello" returns a model reply with `blocks: []`; and "Book me a yoga class" returns a reply that says plainly the assistant cannot book a class

## Interface

`POST /chat/message`: the request, the `X-Member-Id` header and the 400 and 401 responses are unchanged ([chat-member-context](../chat-member-context/spec.md#interface)).

Tool offered to the model:

| Tool | Argument | Values |
|------|----------|--------|
| `list_my_bookings` | `scope`, optional | `upcoming` (default), `past`, `all` |

200 response when the tool ran:

```json
{
  "response": "You have 2 upcoming bookings.",
  "receivedAt": "2026-12-08T10:15:00Z",
  "blocks": [
    {
      "kind": "MemberBookings",
      "items": [
        {
          "className": "Yoga",
          "startsAt": "2026-12-10T18:00:00Z",
          "endsAt": "2026-12-10T19:00:00Z",
          "room": "Studio A",
          "trainerName": "Anna Nowak",
          "status": "Booked"
        },
        {
          "className": "Pilates",
          "startsAt": "2026-12-12T09:00:00Z",
          "endsAt": "2026-12-12T09:45:00Z",
          "room": null,
          "trainerName": "Marta Lis",
          "status": "Booked"
        }
      ]
    }
  ],
  "proposedAction": null
}
```

`MemberBookings` item fields:

| Field | Type | Notes |
|-------|------|-------|
| `className` | string | |
| `startsAt` | string, UTC date-time | |
| `endsAt` | string, UTC date-time | |
| `room` | string or `null` | |
| `trainerName` | string | |
| `status` | string | `Booked`, `Attended` or `NoShow` |

503 response for an unexpected tool failure (`ProblemDetails`, shortened):

```json
{
  "status": 503,
  "detail": "The assistant could not complete the request. Try again later."
}
```

The same 503 response is returned for an unknown tool or an unbindable argument (R12). The 503 response for a model failure is unchanged.

## Business Rules and Edge Cases

* "Now" is the current UTC instant when the tool runs. A booking moves from `upcoming` to `past` at its session's start.
* The scope selects by session start only; the booking's status decides only whether it is cancelled and therefore left out.
* `scope` values are matched exactly. Anything other than `upcoming`, `past` or `all`, including an empty string, means `upcoming`.
* The sentence count is the number of items in that call's block.
* With several tool calls, the response is complete only if every call succeeds. If one call fails unexpectedly, is a call of an unknown tool, or has an argument that cannot be bound, the whole response is the R9 503, with no partial reply.
* The member is the caller identified by `X-Member-Id`, never a value from the message, the history or a tool argument.
* Lists never go back to the model: the client keeps only `response` in the history, and the model is not called again after the tool runs.

## Open Questions

None.

## Related

* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): services take the member id as a parameter; the booking statuses.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call and the client-sent history.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller comes from `X-Member-Id`; no tool schema or model message contains the member id.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): the response shape with `blocks` and `proposedAction`, and the no-internal-ids rule.
* [chat-member-context spec](../chat-member-context/spec.md): the caller identification and the response shape this feature fills; it handed over the tool plumbing, the one-sentence-per-line reply and the 503 for tool failures.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature and the later ones.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): tool calling through function-invocation middleware that stops after the last call of a batch (R6, R7), calls run one after another, tools built per request from a scoped tool set bound to the caller (R11), unexpected tool errors and unknown tool calls end the turn (R9, R12), and thinking turned off.
* Input for `chat-find-classes`: the gym time zone was not added here and moves to that feature.
