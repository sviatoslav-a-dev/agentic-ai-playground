---
status: implemented
date: 2026-12-08
owner: Sviatoslav.A
tech-design: tech-design.md
adrs: [ADR-0003, ADR-0005, ADR-0007, ADR-0008, ADR-0009]
---

# Chat: find classes

## Problem and Goal

A member who chats through `POST /chat/message` can list their own bookings, but cannot ask which classes are on: the assistant says it cannot find classes. This feature lets the member ask "What classes are on this week?", "Any yoga tomorrow?" or "What's on next week?" and get the matching class sessions as data the client can show, with a short sentence as the reply. Each session shows how many places are free, whether it is full and whether the member has already booked it. It is done when such a question returns a `ClassSessions` block with one model call per message and no internal ids in the response.

## Non-goals

* No gym time zone. Days are UTC days and all times are UTC; the gym time zone moves to `chat-book-class`.
* No calendar dates or weekday names as tool arguments: the model is not told today's date, so ranges are day offsets from today. "Thursday" is not resolved to a date.
* No filters besides the class name and the day range: no trainer, room or time-of-day filter.
* No booking and no cancelling through the chat.
* No paging and no item limit.
* No decision cache (mapping a message to a tool call without a model pass).
* No change to the REST endpoints (`/members/{memberId}/bookings`, `/class-sessions`).
* No change to the request, to the `X-Member-Id` checks or to the 400 and 401 responses of `POST /chat/message`.
* No proposed actions: `proposedAction` stays `null`.

## Users and Scenarios

* Member, through an HTTP client: asks the chat which classes are on in the next days, optionally for one class or a period such as tomorrow or next week, and gets them as a list.
* Member: asks for their bookings and the classes in one message and gets both lists.
* Developer: sends chat requests from the `.http` files and checks the blocks and the replies.

## Requirements

| ID | Requirement |
|----|-------------|
| R1 | The chat must offer the model a tool `find_classes`, next to `list_my_bookings`, with three optional arguments: `class_name` (string), `from_day` and `to_day` (integers). The tool must list class sessions, and its schema must contain no member id. |
| R2 | `from_day` and `to_day` must be read as whole days counted from today's UTC date (0 is today, 1 is tomorrow), both inclusive. A JSON number with a whole value (such as `3` or `3.0`) or a string that parses as an integer (such as `"3"` or `" 3 "`) must be read as that integer. Any other value, including a missing or empty value, a fraction or other text, must be treated as missing. A value whose day cannot be represented must also be treated as missing: today + value is before 1 Jan 0001, or today + value + 31 days is after 31 Dec 9999. A missing `from_day` must be 0, and a negative `from_day` must become 0. A missing `to_day` must be `from_day` + 6. A `to_day` greater than `from_day` + 30 must be cut to `from_day` + 30. When `to_day` is less than `from_day`, no session must be listed. |
| R3 | The tool must list every session that is not cancelled and starts at or after the later of the current UTC instant and 00:00 UTC of the from day, and before 00:00 UTC of the day after the to day. A session that has already started must never be listed. |
| R4 | `class_name` must be trimmed and matched exactly against the class names, ignoring case. A missing, empty or whitespace-only `class_name` must mean no class filter. When the trimmed name matches no class, the block must have `items: []`. |
| R5 | Each run of the tool must add one block with `kind` `ClassSessions` whose items are `{ className, startsAt, endsAt, room, trainerName, capacity, freePlaces, isFull, bookedByMe }`. `startsAt` and `endsAt` are UTC and `room` may be `null`. Items must be ordered by `startsAt` ascending, then by `className`. Every matching session must be listed; there is no item limit. When no session matches, the block must still be present with `items: []`. No item may contain a member, class session, class or booking id. `proposedAction` must be `null`. |
| R6 | `freePlaces` must be the session's capacity minus its bookings that are not cancelled, and never less than 0. `isFull` must be `true` exactly when `freePlaces` is 0. `bookedByMe` must be `true` exactly when the calling member holds a booking for the session that is not cancelled. |
| R7 | For each run of the tool, the server must write one sentence from the templates in [Business Rules](#business-rules-and-edge-cases), where N is the number of items and the dates are those of the range after R2 is applied. |
| R8 | After a booking is created, the next run of `find_classes` must reflect it for every member: the session's `freePlaces` and `isFull` for everyone, and `bookedByMe` for the member who booked. |
| R9 | When one model response holds several tool calls, of `find_classes`, `list_my_bookings` or both, every call must run, in call order. Each call must add its own block, `response` must hold the calls' sentences in call order, one per line, and any text the model wrote beside the tool calls must be dropped. The model must be called exactly once per chat message. |
| R10 | When `find_classes` fails unexpectedly, when the model calls a tool that does not exist, or when it sends an argument that cannot be bound to the tool's parameters (for example `class_name` as an object), the response must be 503 `ProblemDetails` with `detail` "The assistant could not complete the request. Try again later.", with no id and no exception text in the body, and the model must not be called again. |
| R11 | The assistant must tell the member that it can show their bookings and the classes on offer. It must leave out `from_day` and `to_day` unless the member names a relative period such as tomorrow or next week, and use the default range when the member names a weekday. It must say plainly that it cannot book a class or cancel a booking when asked to. |
| R12 | Nothing sent to the model may contain the member id: not the messages and not the tool schemas. |

## Acceptance Criteria

The criteria use the seeded sample data: classes Spin, Yoga, HIIT, Pilates, Boxing and Strength Fundamentals on a weekly timetable from 7 days before to 13 days after the seeding day, the second upcoming Yoga session cancelled, and the first upcoming Strength Fundamentals session fully booked (capacity 8). "The model answers with …" means a scripted model that returns exactly that answer, so the criteria do not depend on the real model's choices. Dates in sentences are examples for a request on Tue 8 Dec. The last criterion checks the real model by hand.

### Default range (R1, R2, R3, R5, R7)

* **Given** member 1 exists, and the model answers with `find_classes()`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "What classes are on this week?" }`
* **Then** the status is 200; `blocks` holds one `ClassSessions` block whose items are exactly the sessions that are not cancelled and start from now up to, not including, 00:00 UTC of today + 7; `response` is "There are N classes from Tue 8 Dec to Mon 14 Dec." with N equal to the number of items; and `proposedAction` is `null`

### One class (R4, R7)

* **Given** member 1 exists, and the model answers with `find_classes(class_name: "Yoga")`
* **When** the message "Any yoga this week?" is sent for member 1
* **Then** every item has `className` "Yoga", the items are exactly the Yoga sessions of the default range, and `response` is "There are N Yoga classes from Tue 8 Dec to Mon 14 Dec." (or the singular or "no" form)

### Case and spaces in the class name (R4, R7)

* **Given** the model answers, in separate requests, with `find_classes(class_name: "yoga")` and `find_classes(class_name: "  YOGA ")`
* **When** each message is sent for member 1
* **Then** each response has the same block as for `class_name: "Yoga"`, and the sentence names the class "Yoga"

### Partial class name does not match (R4, R7)

* **Given** the model answers with `find_classes(class_name: "Strength")`
* **When** the message is sent for member 1
* **Then** the block is `{ "kind": "ClassSessions", "items": [] }` and `response` is "There is no class called Strength."

### Unknown class (R4, R7)

* **Given** the model answers with `find_classes(class_name: "Zumba")`
* **When** the message "Is there Zumba?" is sent for member 1
* **Then** the status is 200, the block is `{ "kind": "ClassSessions", "items": [] }` and `response` is "There is no class called Zumba."

### Empty class name (R4)

* **Given** the model answers, in separate requests, with `find_classes(class_name: "")` and `find_classes(class_name: "   ")`
* **When** each message is sent for member 1
* **Then** each response has the same block and `response` as for `find_classes()`

### Tomorrow only (R2, R3, R7)

* **Given** the model answers with `find_classes(from_day: 1, to_day: 1)`
* **When** the message "What's on tomorrow?" is sent for member 1
* **Then** the items are exactly the sessions that are not cancelled and start on tomorrow's UTC date, and `response` is "There are N classes on Wed 9 Dec." (or the singular or "no" form)

### Next week (R2, R7)

* **Given** the model answers with `find_classes(from_day: 7, to_day: 13)`
* **When** the message "What's on next week?" is sent for member 1
* **Then** the items are exactly the sessions that are not cancelled and start from 00:00 UTC of today + 7 up to, not including, 00:00 UTC of today + 14, and `response` is "There are N classes from Tue 15 Dec to Mon 21 Dec."

### Only from_day given (R2)

* **Given** the model answers with `find_classes(from_day: 3)`
* **When** the message is sent for member 1
* **Then** the range is today + 3 to today + 9, both inclusive, and the sentence names those two dates

### Negative from_day (R2, R3)

* **Given** the model answers with `find_classes(from_day: -3, to_day: 2)`
* **When** the message is sent for member 1
* **Then** the range is today to today + 2, no session that started before now is listed, and `response` is "There are N classes from Tue 8 Dec to Thu 10 Dec."

### Values that are not integers (R2)

* **Given** the model answers, in separate requests, with `find_classes(from_day: "abc")`, `find_classes(from_day: 2.5)`, `find_classes(from_day: "", to_day: "")` and `find_classes(from_day: 99999999)`
* **When** each message is sent for member 1
* **Then** each response has the same block and `response` as for `find_classes()`

### Whole numbers as number or text (R2)

* **Given** the model answers, in separate requests, with `find_classes(from_day: "3")` and `find_classes(from_day: 3.0)`
* **When** each message is sent for member 1
* **Then** each response has the same block and `response` as for `find_classes(from_day: 3)`

### Range longer than 31 days (R2, R7)

* **Given** the model answers with `find_classes(from_day: 0, to_day: 60)`
* **When** the message is sent for member 1
* **Then** the range is cut to today to today + 30, and `response` names those two dates

### Reversed range (R2, R7)

* **Given** the model answers, in separate requests, with `find_classes(from_day: 5, to_day: 2)` and `find_classes(class_name: "Yoga", from_day: 5, to_day: 2)`
* **When** each message is sent for member 1
* **Then** the block has `items: []`, and `response` is "There are no classes in that range." and "There are no Yoga classes in that range." respectively

### Excluded sessions (R3)

* **Given** the seeded cancelled Yoga session and sessions that started before now, today included, and the model answers with `find_classes(from_day: 0, to_day: 13)`
* **When** the message is sent for member 1
* **Then** no item has the class and start time of the cancelled session, and no item has a `startsAt` before now

### Full session (R6)

* **Given** the seeded fully booked Strength Fundamentals session is in the range, and the model answers with `find_classes(class_name: "Strength Fundamentals", from_day: 0, to_day: 13)`
* **When** the message is sent for member 1
* **Then** that session's item has `capacity` 8, `freePlaces` 0 and `isFull` `true`, and every other item has `isFull` `false` and `freePlaces` equal to its capacity minus its bookings that are not cancelled

### Overbooked session (R6)

* **Given** a session in the range has more bookings that are not cancelled than its capacity
* **When** the model answers with `find_classes(from_day: 0, to_day: 13)` for member 1
* **Then** that session's item has `freePlaces` 0 and `isFull` `true`

### Booked by me (R6)

* **Given** member 1 holds a booking that is not cancelled for an upcoming session in the range, and another member's booking for that session was cancelled; and a member holds only a cancelled booking for another upcoming session in the range
* **When** the model answers with `find_classes(from_day: 0, to_day: 13)` for member 1, in a second request for a member who holds no booking that is not cancelled for member 1's session, and in a third request for the member with only the cancelled booking
* **Then** member 1's session has `bookedByMe` `true` for member 1 and `false` for the second member, and the session with only the cancelled booking has `bookedByMe` `false` for the member who holds it

### Singular sentence (R7)

* **Given** a range and class name that match exactly one session
* **When** the tool runs
* **Then** `response` is the singular form, for example "There is 1 Yoga class on Thu 10 Dec."

### No sessions (R5, R7)

* **Given** the model answers with `find_classes(from_day: 100, to_day: 106)`
* **When** the message is sent for member 1
* **Then** the status is 200, `blocks` is `[{ "kind": "ClassSessions", "items": [] }]` and `response` is "There are no classes from {today + 100} to {today + 106}." with those dates

### Item fields and no ids (R5)

* **Given** the request of "Default range"
* **When** the response body is read
* **Then** every item has exactly the fields `className`, `startsAt`, `endsAt`, `room`, `trainerName`, `capacity`, `freePlaces`, `isFull` and `bookedByMe`; `startsAt` and `endsAt` are UTC; the items are ordered by `startsAt`, then `className`; and the body contains no member, class session, class or booking id

### A new booking is shown at once (R8)

* **Given** member 1 and member 2 each ran `find_classes(from_day: 0, to_day: 13)` and session S in the range is not full and not booked by member 2
* **When** `POST /members/2/bookings` books session S, and then member 1 and member 2 each run the same `find_classes` again
* **Then** for both members the item of S has `freePlaces` one less than before; `isFull` is `true` if that makes it 0; `bookedByMe` is `true` for member 2 and unchanged for member 1

### Bookings and classes in one message (R9)

* **Given** member 1 exists with bookings, and the model answers with two calls in one response: `list_my_bookings(scope: "upcoming")`, then `find_classes()`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Show my bookings and this week's classes" }`
* **Then** `blocks` holds a `MemberBookings` block and then a `ClassSessions` block, and `response` is the bookings sentence and the classes sentence, in that order, one per line

### Two find_classes calls (R9)

* **Given** the model answers with `find_classes(class_name: "Yoga")` and `find_classes(class_name: "Pilates")` in one response, together with the text "Let me check."
* **When** the message is sent for member 1
* **Then** `blocks` holds two `ClassSessions` blocks, Yoga first and Pilates second; `response` is the two sentences, one per line, and does not contain "Let me check."; and the model was called once

### Tool failure (R10)

* **Given** the model answers with `find_classes()` and reading the sessions fails with an unexpected error
* **When** the message is sent for member 1
* **Then** the status is 503 with a `ProblemDetails` body whose `detail` is "The assistant could not complete the request. Try again later.", and the body contains no id and no exception text

### Unknown tool and unbindable argument (R10)

* **Given** the model answers, in separate requests, with a call of `book_class` and with `find_classes(class_name: { "name": "Yoga" })`
* **When** each message is sent for member 1
* **Then** each response is the R10 503, and the model was called once for each message

### The member id does not reach the model (R1, R12)

* **Given** the chat client's logging is set to `Trace` and the model host is running
* **When** `POST /chat/message` is sent with `X-Member-Id: 7` and `{ "message": "What classes are on this week?" }`
* **Then** the `Trace` log has no message that names member 7; and the `find_classes` schema has only the `class_name`, `from_day` and `to_day` arguments, checked by inspecting the schema the tool exposes

### Real model picks the tool (R1, R2, R11)

* **Given** Ollama is running with `qwen3:8b`, and member 1 exists
* **When** these messages are sent by hand with `X-Member-Id: 1`, each in a new conversation: "What classes are on this week?", "Any yoga classes?", "What's on tomorrow?", "What's on next week?", "Is there yoga on Thursday?", "Show my bookings and this week's classes" and "Book me a yoga class"
* **Then** the first five return one `ClassSessions` block: the default range, Yoga in the default range, tomorrow only, today + 7 to today + 13, and Yoga in the default range; the sixth returns a `MemberBookings` and a `ClassSessions` block; and "Book me a yoga class" returns a reply that says plainly the assistant cannot book a class
* **Known limitation:** in two runs, `qwen3:8b` answered "Is there yoga on Thursday?" with `find_classes(from_day: 3, to_day: 7)` and no `class_name`, instead of Yoga in the default range. This is accepted as a limitation of the model; R11 and the prompt are unchanged.

## Interface

`POST /chat/message`: the request, the `X-Member-Id` header and the 400 and 401 responses are unchanged ([chat-member-context](../chat-member-context/spec.md#interface)). `list_my_bookings` and its `MemberBookings` block are unchanged ([chat-list-my-bookings](../chat-list-my-bookings/spec.md#interface)).

Tool offered to the model:

| Tool | Argument | Values |
|------|----------|--------|
| `find_classes` | `class_name`, optional | A class name, matched exactly ignoring case. Missing: all classes. |
| | `from_day`, optional | Integer, days from today in UTC; 0 is today. A whole number or an integer string such as `"3"`. Default 0. |
| | `to_day`, optional | Integer, days from today in UTC, inclusive. A whole number or an integer string such as `"3"`. Default `from_day` + 6; at most `from_day` + 30. |

200 response when the tool ran:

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
        },
        {
          "className": "Yoga",
          "startsAt": "2026-12-10T18:00:00Z",
          "endsAt": "2026-12-10T19:00:00Z",
          "room": "Studio A",
          "trainerName": "Daniel Okafor",
          "capacity": 15,
          "freePlaces": 0,
          "isFull": true,
          "bookedByMe": false
        }
      ]
    }
  ],
  "proposedAction": null
}
```

`ClassSessions` item fields:

| Field | Type | Notes |
|-------|------|-------|
| `className` | string | |
| `startsAt` | string, UTC date-time | |
| `endsAt` | string, UTC date-time | |
| `room` | string or `null` | |
| `trainerName` | string | |
| `capacity` | integer | |
| `freePlaces` | integer | Capacity minus bookings that are not cancelled, never less than 0. |
| `isFull` | boolean | `true` when `freePlaces` is 0. |
| `bookedByMe` | boolean | `true` when the caller holds a booking for the session that is not cancelled. |

The 503 response for a tool failure, an unknown tool or an unbindable argument is the one of [chat-list-my-bookings](../chat-list-my-bookings/spec.md#interface). The 503 response for a model failure is unchanged.

## Business Rules and Edge Cases

* "Today" is the UTC date of the current UTC instant when the tool runs. Day offsets count UTC days.
* The range is worked out in this order:
  1. Read `from_day` and `to_day`. A whole JSON number or a string that parses as an integer is that integer. Any other value is missing, and so is a value for which today + value is before 1 Jan 0001 or today + value + 31 days is after 31 Dec 9999.
  2. A missing or negative `from_day` becomes 0.
  3. A missing `to_day` becomes `from_day` + 6.
  4. A `to_day` above `from_day` + 30 becomes `from_day` + 30.
  5. If `to_day` < `from_day`, the list is empty and the "in that range" sentence is used.
  6. Otherwise sessions start at or after max(now, 00:00 UTC of the from day) and before 00:00 UTC of the day after the to day.
* Sentence templates. `{class}` is the class name as stored (for example "Yoga"), and dates are written in English as `ddd d MMM` in UTC (for example "Thu 10 Dec"):

  | Case | N = 0 | N = 1 | N > 1 |
  |------|-------|-------|-------|
  | Several days, no class | There are no classes from {from} to {to}. | There is 1 class from {from} to {to}. | There are N classes from {from} to {to}. |
  | One day (`from_day` = `to_day`), no class | There are no classes on {day}. | There is 1 class on {day}. | There are N classes on {day}. |
  | Several days, class | There are no {class} classes from {from} to {to}. | There is 1 {class} class from {from} to {to}. | There are N {class} classes from {from} to {to}. |
  | One day, class | There are no {class} classes on {day}. | There is 1 {class} class on {day}. | There are N {class} classes on {day}. |
  | Reversed range | There are no classes in that range. / There are no {class} classes in that range. | | |
  | Unknown class | There is no class called {name}. ({name} is the trimmed argument; the range is not named.) | | |

* An unknown class name is checked before the range: a reversed range with an unknown class name gives the unknown-class sentence.
* `bookedByMe` counts bookings with status `Booked`, `Attended` or `NoShow`; cancelled bookings never count, for the caller or for `freePlaces`.
* Full sessions and sessions the member has booked are listed like any other session.
* Data that depends on the member (`bookedByMe`) is never shared between members. Session data may be shared between members only if R8 still holds.
* With several tool calls, the response is complete only if every call succeeds; otherwise the whole response is the R10 503, with no partial reply.
* The member is the caller identified by `X-Member-Id`, never a value from the message, the history or a tool argument.
* Lists never go back to the model: the client keeps only `response` in the history, and the model is not called again after the tools run.

## Open Questions

None.

## Related

* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): the class-session search over services that take the member id as a parameter; the API speaks UTC.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call and the client-sent history.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller comes from `X-Member-Id`; no tool schema or model message contains the member id.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): the response shape with `blocks` and `proposedAction`, and the no-internal-ids rule.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): tool calling that stops after one batch (R9), calls one after another, tools bound to the caller (R12), and tool failures and unknown calls ending the turn (R10).
* [chat-list-my-bookings spec](../chat-list-my-bookings/spec.md): its R10 says the assistant cannot find classes; this feature changes that, so that requirement must be updated when this feature is implemented. Its non-goal moved the gym time zone here; it moves on to `chat-book-class`.
* [chat-member-context spec](../chat-member-context/spec.md): the model is not told the current date, which is why the range uses day offsets.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature. This spec departs from it: no gym time zone, and day offsets instead of gym-local dates.
* ADR candidate: a class-session cache shared between members (the brainstorm suggests `HybridCache` with a tag removed on every booking), and how it keeps R8 true. For the technical design to decide.
* Input for `chat-book-class`: the gym time zone, and resolving weekday names such as "Thursday".
