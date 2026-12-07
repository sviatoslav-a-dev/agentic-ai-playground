---
status: approved
date: 2026-12-07
owner: Sviatoslav.A
adrs: [ADR-0003, ADR-0005]
tech-design: tech-design.md
---

# Chat member context

## Problem and Goal

The chatbot will act for the calling member, but today `POST /chat/message` does not know who is calling. This feature identifies the caller on every chat request, and gives the chat response room for the data and proposed actions that later chat features (list bookings, find classes, book a class) will return. It is done when a chat request without a valid member is refused, and a request with one behaves as today, with two new response fields that stay empty until those features fill them.

## Non-goals

* No gym time zone. Everything stays UTC.
* No real authentication. The header identifies the caller but proves nothing.
* The REST endpoints (`/members/{memberId}/bookings`, `/class-sessions`) stay as they are.
* No chat tools and no tool plumbing. Both move to `chat-list-my-bookings` and later features. The system prompt still says the assistant cannot act.
* No caching.
* No trimming of the history beyond today's limit of 20 items.
* No change to the membership date check in the booking rules.
* The model is told nothing about the member.
* The model is not told the current date. Tools work out dates on the server.

## Users and Scenarios

* Member, through an HTTP client: chats as themselves by sending their member id in the `X-Member-Id` header.
* Developer: sends chat requests from the `.http` files and checks the replies and the errors.

## Requirements

| ID | Requirement |
|----|-------------|
| R1 | `POST /chat/message` must require an `X-Member-Id` header that names an existing member. With a valid header, the chat must run as it does today, including the 503 `ProblemDetails` when the model call fails. |
| R2 | `POST /chat/message` must return 400 `ValidationProblemDetails` with `errors["X-Member-Id"]` set to "X-Member-Id must be the id of an existing member.", without calling the model, when the header is missing or empty, is not ASCII digits only after trimming surrounding spaces, is 0, is larger than the largest 32-bit integer, is sent more than once, or names no member. The message must be the same in every case. |
| R3 | When both the `X-Member-Id` header and the request body are invalid, the system must return one 400 `ValidationProblemDetails` that holds the errors for both. |
| R4 | The member id must never be part of what is sent to the model. |
| R5 | Every 200 response of `POST /chat/message` must contain `blocks`, an array of `{ kind, items }`, and `proposedAction`, either `null` or `{ kind, summary }`. In this feature they must always be `[]` and `null`. |
| R6 | No internal id (member, class session or booking) may appear anywhere in a response of `POST /chat/message`. |

## Acceptance Criteria

The criteria use the seeded sample data (members 1 to 12; member 12 has no active membership). Where a criterion says "the model host is stopped", a 400 instead of a 503 proves that the model was not called.

### Valid member gets a reply (R1, R5)

* **Given** the model host is running and member 1 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Hello" }`
* **Then** the status is 200, and the body holds `response` (the model's reply), `receivedAt` (UTC), `"blocks": []` and `"proposedAction": null`

### Leading zeros and surrounding spaces are accepted (R1)

* **Given** the model host is running and member 7 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: " 007 "` and `{ "message": "Hello" }`
* **Then** the status is 200

### A member without an active membership can chat (R1)

* **Given** the model host is running and member 12 exists with no active membership
* **When** `POST /chat/message` is sent with `X-Member-Id: 12` and `{ "message": "Hello" }`
* **Then** the status is 200

### Model failure with a valid member (R1)

* **Given** the model host is stopped and member 1 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Hello" }`
* **Then** the status is 503 with a `ProblemDetails` body, as today

### Missing header (R2)

* **Given** the model host is stopped
* **When** `POST /chat/message` is sent without an `X-Member-Id` header and with `{ "message": "Hello" }`
* **Then** the status is 400, and `errors["X-Member-Id"]` is "X-Member-Id must be the id of an existing member."

### Malformed header values (R2)

* **Given** the model host is stopped
* **When** `POST /chat/message` is sent with `{ "message": "Hello" }` and, in separate requests, `X-Member-Id` set to `""`, `abc`, `+7`, `7.0`, `-1`, `0` and `2147483648`
* **Then** each request returns 400 with the same `errors["X-Member-Id"]` message

### Header sent twice (R2)

* **Given** the model host is stopped
* **When** `POST /chat/message` is sent with two `X-Member-Id` headers, `1` and `2`, and `{ "message": "Hello" }`
* **Then** the status is 400 with the same `errors["X-Member-Id"]` message

### Unknown member (R2)

* **Given** the model host is stopped and no member 9999 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: 9999` and `{ "message": "Hello" }`
* **Then** the status is 400 with the same `errors["X-Member-Id"]` message as for a malformed value

### Missing header and invalid body (R3)

* **Given** the model host is stopped
* **When** `POST /chat/message` is sent without an `X-Member-Id` header and with `{ "message": "" }`
* **Then** the status is 400, and one `ValidationProblemDetails` holds an entry for `X-Member-Id` and an entry for `Message`

### Unknown member and invalid body (R3)

* **Given** the model host is stopped and no member 9999 exists
* **When** `POST /chat/message` is sent with `X-Member-Id: 9999` and `{ "message": "" }`
* **Then** the status is 400, and one `ValidationProblemDetails` holds an entry for `X-Member-Id` and an entry for `Message`

### The member id does not reach the model (R4)

* **Given** the chat client's logging is set to `Trace` and the model host is running
* **When** `POST /chat/message` is sent with `X-Member-Id: 7` and `{ "message": "Hello" }`
* **Then** the logged request to the model contains no member id: no `X-Member-Id`, no member id field, and no text that names member 7

### No ids in the response (R6)

* **Given** the requests of "Valid member gets a reply" and "Unknown member"
* **When** their response bodies are read
* **Then** neither body contains a member, class session or booking id, and the 400 body does not echo the header value

## Interface

`POST /chat/message`

Request header, new and required:

| Header | Value |
|--------|-------|
| `X-Member-Id` | The caller's member id: ASCII digits, from 1 to 2147483647. |

The request body is unchanged: `{ message, history? }`.

200 response:

```json
{
  "response": "Hi! How can I help you today?",
  "receivedAt": "2026-12-07T10:15:00Z",
  "blocks": [],
  "proposedAction": null
}
```

* `blocks`: an array of `{ kind, items }`. Later features define the kinds and the item fields.
* `proposedAction`: `null`, or `{ kind, summary }`. Later features define the kinds.

400 response for a bad `X-Member-Id` (`ValidationProblemDetails`, shortened):

```json
{
  "status": 400,
  "errors": {
    "X-Member-Id": [ "X-Member-Id must be the id of an existing member." ]
  }
}
```

The 503 response is unchanged.

## Business Rules and Edge Cases

* The header and the body are validated together. An unknown member counts as an invalid header. The model is called only when both are valid.
* Every header failure gets the same message, so the response does not reveal which member ids exist.
* The member must exist; an active membership is not required to chat.
* The header name is case-insensitive, as in all HTTP headers.
* Clients that send no `X-Member-Id` header, which is every client today, now get 400. This is a breaking change.
* The header only identifies the caller. This is acceptable while the API has no authentication anywhere.
* `blocks` and `proposedAction` appear only in 200 responses. The 400 and 503 bodies keep their `ProblemDetails` shape.

## Open Questions

None.

## Related

* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): services take the member id as a parameter; authentication is deferred.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call, client-sent history and today's response shape.
* ADR candidate: the chat response shape. Adding `blocks` and `proposedAction` changes the `{ response, receivedAt }` shape that ADR-0005 kept, so it needs a new ADR that supersedes that part.
* ADR candidate: identifying the member on chat requests through the `X-Member-Id` header until authentication exists. ADR-0003 and ADR-0005 left this open.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature and the later ones.
* Input for `chat-list-my-bookings`, which takes over the tool plumbing. Decided while writing this spec:
  * When tools run, `response` holds each tool's short sentence in call order, one per line, and any text the model wrote next to the tool calls is dropped.
  * An unexpected tool failure returns 503 `ProblemDetails`.
* Input for `chat-book-class`: the model is not told the current date, so it cannot turn "Thursday" into a calendar date. Its tools need arguments such as `thursday` or `tomorrow` that the server resolves.
