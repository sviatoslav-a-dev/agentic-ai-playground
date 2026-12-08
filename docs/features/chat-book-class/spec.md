---
status: implemented
date: 2026-12-08
owner: Sviatoslav.A
tech-design: tech-design.md
adrs: [ADR-0003, ADR-0005, ADR-0007, ADR-0008, ADR-0009, ADR-0010, ADR-0011]
---

# Chat: book a class

## Problem and Goal

A member who chats through `POST /chat/message` can list their bookings and find classes, but cannot book one: the assistant says it cannot book a class. This feature lets the member say "Book yoga on Thursday at 6 pm" and get a proposal that names the class, day, time and room, and then book that session by replying "yes". The model only proposes; nothing is booked until the member confirms, and every booking rule of the REST endpoint applies. It is done when a booking request returns one proposal with a `BookClass` proposed action, a "yes" in the next message books exactly the proposed session for the caller, each message makes one model call, and no internal id appears in any response.

## Non-goals

* No gym time zone. Days are UTC days and all times are UTC, as in `find_classes`. The gym time zone becomes a later feature that switches every chat tool at once.
* No calendar dates, no "next Thursday" and no day beyond today + 6 as a booking day: the model is not told today's date, so the day is a day word.
* No confirmation fast path: every "yes" goes through the model.
* No cancelling through the chat.
* `MembershipPlan.MaxBookingsPerWeek` stays unenforced.
* No change to the booking rules, including the membership check against the session's UTC date and the capacity check that is not atomic, and no change to the REST endpoints (`/members/{memberId}/bookings`, `/class-sessions`).
* No pending action on the server and no confirmation token in `proposedAction`.
* No booking of several classes in one message.
* No way to choose between two sessions that share class, start and room, and no unique index that prevents them.
* No caching.
* No change to the request, to the `X-Member-Id` checks or to the 400 and 401 responses of `POST /chat/message`.

## Users and Scenarios

* Member, through an HTTP client: asks the chat to book a class on a day, optionally at a time, reads the proposal and replies "yes" to book it.
* Member: declines a proposal, or changes the time ("yes, but at 19:00"), and gets no booking or a new proposal.
* Member, through a UI: sees the `BookClass` proposed action, and a Yes button sends the text "yes".
* Developer: sends chat requests from the `.http` files and checks the proposals, the bookings and the replies.

## Requirements

| ID | Requirement |
|----|-------------|
| R1 | The chat must offer the model two more tools, next to `list_my_bookings` and `find_classes`: `propose_booking`, with a required `class_name` (string), a required `day` (string, one of `today`, `tomorrow`, `monday`, `tuesday`, `wednesday`, `thursday`, `friday`, `saturday`, `sunday`) and an optional `time` (string, 24-hour `HH:mm`); and `confirm_pending_booking`, with no arguments. No tool schema may contain a member id. |
| R2 | `propose_booking` must read `day` trimmed and ignoring case. `today` is today's UTC date and `tomorrow` is today + 1. A weekday is the first date from today to today + 6 with that weekday, so today's weekday means today. When `class_name` is missing, empty or whitespace only, the reply must be "Which class would you like to book?". When the class is known and `day` is missing, empty or not one of the day words, the reply must be "Which day would you like to book {class}?". Neither makes a proposal. |
| R3 | `class_name` must be trimmed and matched exactly against the class names, ignoring case, as in `find_classes`. When it matches no class, the reply must be "There is no class called {name}.", where {name} is the trimmed argument. |
| R4 | `time` must be read trimmed as a 24-hour time of one or two hour digits from 0 to 23, a colon and two minute digits from 00 to 59 (such as `18:00` or `7:00`). A session matches only when its UTC start time equals it exactly. A missing or empty `time`, or a value in any other form, must be treated as not given. |
| R5 | The candidates are the sessions of the class on the resolved day that are not cancelled and have not started, and, when a time is given, that start at that time. With no candidate, the reply must be "There is no {class} class on {date} at {time}." when a time is given, or "There is no {class} class on {date}." when none is. With several candidates and no time given, the tool must add one `ClassSessions` block holding the candidates, with the item fields and order of `find_classes`, and reply "There are N {class} classes on {date}: at {times}. Which time would you like?", where {times} are the candidates' distinct start times in order, joined as "07:00 and 18:00" or "07:00, 12:30 and 18:00". With several candidates and a time given, the reply must be "I found more than one {class} class on {date} at {time}, so I cannot book it here." None of these makes a proposal. |
| R6 | With exactly one candidate, `propose_booking` must check the booking rules before it proposes, in this order, and reply with the first that fails, without a proposal: the member has no active membership on the session's UTC date: "You have no active membership on {date}."; the member holds a booking for the session that is not cancelled: "You have already booked {class} on {date} at {time}."; the session has no free place: "{class} on {date} at {time} is full." |
| R7 | When every rule passes, the reply must be the proposal "Book {class} on {date} at {time} in {room} ({N} places left)? Reply yes to book it.", with "(1 place left)" when N is 1, and without " in {room}" when the session has no room. N is the session's free places as in `find_classes`. The response's `proposedAction` must be `{ "kind": "BookClass", "summary": "{class}, {date} {time}, {room}" }`, without ", {room}" when the session has no room. The proposal adds no block. |
| R8 | When more than one `propose_booking` call of one model response makes a proposal, none of those proposals may stand: their sentences must be replaced by the single sentence "I can book one class at a time. Which one should I book?", at the place of the first of them, and `proposedAction` must be `null`. The sentences and blocks of the other calls stay. |
| R9 | `confirm_pending_booking` must read only the last item of the request's `history`, and only when its role is `Assistant`. Exactly one line of that item's text must be a proposal exactly as R7 writes it, for a class that exists. Otherwise, including an empty or missing history, a last item with role `User`, no proposal line or more than one, the reply must be "There is nothing to confirm." |
| R10 | The proposal's date (`ddd d MMM`, without a year) must be read as the date with that day and month that is nearest to today's UTC date. When no such date exists or its weekday is not the one in the text, the reply must be "There is nothing to confirm." |
| R11 | `confirm_pending_booking` must find the proposed session again: a session of the named class that starts at the proposal's date and time (UTC), in the named room or, when the proposal names no room, without a room, that is not cancelled and has not started. With no such session, the reply must be "{class} on {date} at {time} is no longer available. Ask me to find classes again." With more than one, the reply must be the R5 sentence "I found more than one {class} class on {date} at {time}, so I cannot book it here." With exactly one, it must book that session for the caller under every booking rule of `POST /members/{memberId}/bookings`. |
| R12 | When the booking succeeds, the reply must be "Booked: {class}, {date} {time}.", the tool must add one `MemberBookings` block holding only the new booking (the item fields of `list_my_bookings`, `status` `Booked`), and `proposedAction` must be `null`. When a booking rule fails, the reply must be the R6 sentence for that rule, and nothing is booked. |
| R13 | A booking made through the chat must show at once in `find_classes` (`freePlaces`, `isFull`, `bookedByMe`), in `list_my_bookings` and in `GET /members/{memberId}/bookings`. |
| R14 | When one model response holds several tool calls, of any of the four tools, every call must run, in call order. Each call's blocks must be added in call order, `response` must hold the calls' sentences in call order, one per line, and any text the model wrote beside the tool calls must be dropped. `proposedAction` comes only from `propose_booking` (R7, R8). The model must be called exactly once per chat message. |
| R15 | When `propose_booking` or `confirm_pending_booking` fails unexpectedly (for example a database error, or the member no longer exists when the tool runs), when the model calls a tool that does not exist, or when it sends an argument that cannot be bound to the tool's parameters, the response must be 503 `ProblemDetails` with `detail` "The assistant could not complete the request. Try again later.", with no id and no exception text in the body, and the model must not be called again. When the model call fails, the response must be today's 503 `ProblemDetails`. |
| R16 | The assistant must tell the member that it can book a class after the member confirms a proposal. It must call `confirm_pending_booking` when the member agrees to the proposal in its last reply, and must not call it otherwise. It must say plainly that it cannot cancel a booking when asked to. |
| R17 | Nothing sent to the model may contain the member id: not the messages and not the tool schemas. No member, class session, class or booking id may appear anywhere in a response of `POST /chat/message`, including the proposal sentence, the `proposedAction` summary and the block items. |

## Acceptance Criteria

The criteria use the seeded sample data: classes Spin, Yoga, HIIT, Pilates, Boxing and Strength Fundamentals on a weekly timetable from 7 days before to 13 days after the seeding day (for example Yoga on Tuesday and Thursday at 18:00 in Studio A, Pilates on Saturday at 10:00 in Studio A), the second upcoming Yoga session cancelled, the first upcoming Strength Fundamentals session fully booked (capacity 8), members 1 to 9 with an active membership, member 10 with an expired one and member 12 with none. "The model answers with …" means a scripted model that returns exactly that answer, so the criteria do not depend on the real model's choices. "A proposal for S" means the R7 sentence for session S as the last history item, with role `Assistant`. Dates in sentences are examples for a request on Tue 8 Dec. The last criterion checks the real model by hand.

### Proposal (R1, R2, R7, R17)

* **Given** member 1 exists, and the Pilates session on Saturday at 10:00 is not cancelled, not full and not booked by member 1, and the model answers with `propose_booking(class_name: "Pilates", day: "saturday", time: "10:00")`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "Book pilates on Saturday at 10" }`
* **Then** the status is 200; `response` is "Book Pilates on Sat 12 Dec at 10:00 in Studio A (N places left)? Reply yes to book it." with N equal to that session's free places; `proposedAction` is `{ "kind": "BookClass", "summary": "Pilates, Sat 12 Dec 10:00, Studio A" }`; `blocks` is `[]`; and no booking was created

### One place left (R7)

* **Given** the proposed session has exactly one free place
* **When** `propose_booking` proposes it
* **Then** the sentence ends with "(1 place left)? Reply yes to book it."

### Session without a room (R7)

* **Given** an upcoming session without a room that member 1 can book, and the model answers with `propose_booking` for its class, day and time
* **When** the message is sent for member 1
* **Then** `response` is "Book {class} on {date} at {time} ({N} places left)? Reply yes to book it." and the `summary` is "{class}, {date} {time}", both without a room

### Confirm and book (R9, R10, R11, R12, R17)

* **Given** member 1 exists, the history's last item is a proposal for the Saturday Pilates session at 10:00 in Studio A, and the model answers with `confirm_pending_booking()`
* **When** `POST /chat/message` is sent with `X-Member-Id: 1` and `{ "message": "yes", "history": [ …, { "role": "Assistant", "text": "Book Pilates on Sat 12 Dec at 10:00 in Studio A (N places left)? Reply yes to book it." } ] }`
* **Then** the status is 200; `response` is "Booked: Pilates, Sat 12 Dec 10:00."; `blocks` is one `MemberBookings` block whose only item is that session with `status` `Booked`; `proposedAction` is `null`; member 1 now holds a booking for that session that is not cancelled; and the body contains no id

### Confirm a proposal without a room (R9, R11)

* **Given** an upcoming session without a room, and the last history item is a proposal for it without " in {room}"
* **When** the model answers with `confirm_pending_booking()` for member 1
* **Then** that session is booked and `response` is "Booked: {class}, {date} {time}."

### Day words (R2)

* **Given** the model answers, in separate requests, with `propose_booking(class_name: "Yoga", day: d)` for `d` = `today`, `tomorrow`, `thursday`, `" Thursday "` and `"THURSDAY"`
* **When** each message is sent for member 1
* **Then** `today` looks at today's UTC date, `tomorrow` at today + 1, and each form of `thursday` at the first Thursday from today to today + 6

### Today's weekday means today (R2, R5)

* **Given** today is Tuesday, today's Yoga session at 18:00 has not started, and the model answers with `propose_booking(class_name: "Yoga", day: "tuesday")`
* **When** the message is sent for member 1
* **Then** the proposal is for today's Yoga session, not next Tuesday's

### Today's session has already started (R5)

* **Given** today's only session of a class has started, and the model answers with `propose_booking` for that class with `day: "today"`
* **When** the message is sent for member 1
* **Then** `response` is "There is no {class} class on {today}." and `proposedAction` is `null`

### Class name missing (R2)

* **Given** the model answers, in separate requests, with `propose_booking(day: "thursday")`, `propose_booking(class_name: "", day: "thursday")` and `propose_booking(class_name: "   ", day: "thursday")`
* **When** each message is sent for member 1
* **Then** each `response` is "Which class would you like to book?", `blocks` is `[]` and `proposedAction` is `null`

### Day missing or unknown (R2)

* **Given** the model answers, in separate requests, with `propose_booking(class_name: "yoga")`, `propose_booking(class_name: "yoga", day: "")` and `propose_booking(class_name: "yoga", day: "next week")`
* **When** each message is sent for member 1
* **Then** each `response` is "Which day would you like to book Yoga?" and `proposedAction` is `null`

### Unknown class (R3)

* **Given** the model answers, in separate requests, with `propose_booking(class_name: "Zumba", day: "thursday")` and `propose_booking(class_name: "Zumba", day: "next week")`
* **When** each message is sent for member 1
* **Then** each `response` is "There is no class called Zumba." and `proposedAction` is `null`

### Class name with other case and spaces (R3)

* **Given** the model answers with `propose_booking(class_name: "  pilates ", day: "saturday", time: "10:00")`
* **When** the message is sent for member 1
* **Then** the response is the same as for `class_name: "Pilates"`, and the sentence names the class "Pilates"

### Time forms (R4)

* **Given** the model answers, in separate requests, with `propose_booking(class_name: "Pilates", day: "saturday")` plus `time` set to `"10:00"` and `" 10:00 "`; and with `propose_booking(class_name: "Spin", day: "wednesday")` plus `time` set to `"7:00"` and `"07:00"`
* **When** each message is sent for member 1
* **Then** each request proposes the session that starts at that time

### Time not given (R4, R7)

* **Given** the class runs once on the resolved day, and the model answers, in separate requests, with `time` missing, `""`, `"6 pm"`, `"18"` and `"25:00"`
* **When** each message is sent for member 1
* **Then** each request proposes that day's only session of the class

### No session at that time (R5)

* **Given** Yoga runs on Thursday at 18:00 only, and the model answers with `propose_booking(class_name: "Yoga", day: "thursday", time: "19:00")`
* **When** the message is sent for member 1
* **Then** `response` is "There is no Yoga class on Thu 10 Dec at 19:00." and `proposedAction` is `null`

### No session that day (R5)

* **Given** Yoga does not run on Monday, and the model answers with `propose_booking(class_name: "Yoga", day: "monday")`
* **When** the message is sent for member 1
* **Then** `response` is "There is no Yoga class on Mon 14 Dec." and `proposedAction` is `null`

### Cancelled session (R5)

* **Given** the seeded cancelled Yoga session, and the model answers with `propose_booking` for its day and time
* **When** the message is sent for member 1
* **Then** `response` is "There is no Yoga class on {date} at 18:00." and `proposedAction` is `null`

### Several sessions, no time (R5)

* **Given** the Thursday Yoga session at 18:00 in the next 7 days is not cancelled, a Yoga session at 07:00 is added on that Thursday, and the model answers with `propose_booking(class_name: "Yoga", day: "thursday")`
* **When** the message is sent for member 1
* **Then** `blocks` is one `ClassSessions` block holding the two sessions, 07:00 first, with the item fields of `find_classes`; `response` is "There are 2 Yoga classes on Thu 10 Dec: at 07:00 and 18:00. Which time would you like?"; and `proposedAction` is `null`

### Twin sessions (R5)

* **Given** the Thursday Yoga session at 18:00 in Studio A in the next 7 days is not cancelled, a second Yoga session is added at the same start in Studio A, and the model answers with `propose_booking(class_name: "Yoga", day: "thursday", time: "18:00")`
* **When** the message is sent for member 1
* **Then** `response` is "I found more than one Yoga class on Thu 10 Dec at 18:00, so I cannot book it here.", `blocks` is `[]` and `proposedAction` is `null`

### No active membership (R6)

* **Given** member 10 (expired membership) and member 12 (no membership), and the model answers with `propose_booking(class_name: "Pilates", day: "saturday", time: "10:00")`
* **When** the message is sent for each member
* **Then** each `response` is "You have no active membership on Sat 12 Dec." and `proposedAction` is `null`

### Already booked (R6)

* **Given** member 1 holds a booking that is not cancelled for an upcoming session S in the next 7 days, and the model answers with `propose_booking` for S's class, day and time
* **When** the message is sent for member 1
* **Then** `response` is "You have already booked {class} on {date} at {time}." for S and `proposedAction` is `null`

### Full session (R6)

* **Given** the seeded fully booked Strength Fundamentals session falls in the next 7 days, a member with an active membership who holds no booking for it, and the model answers with `propose_booking` for its day and time
* **When** the message is sent for that member
* **Then** `response` is "Strength Fundamentals on {date} at {time} is full." and `proposedAction` is `null`

### Rule order (R6)

* **Given** member 12, who has no membership, and the full Strength Fundamentals session
* **When** the model answers with `propose_booking` for that session
* **Then** `response` is the membership sentence, not the full sentence

### Two proposals in one message (R8, R14)

* **Given** member 1 can book both Saturday's Pilates at 10:00 and Thursday's Yoga at 18:00, and the model answers with `list_my_bookings(scope: "upcoming")`, `propose_booking(class_name: "Pilates", day: "saturday", time: "10:00")` and `propose_booking(class_name: "Yoga", day: "thursday", time: "18:00")` in one response
* **When** the message "Show my bookings and book pilates Saturday and yoga Thursday" is sent for member 1
* **Then** `blocks` holds the `MemberBookings` block only; `response` is the bookings sentence and "I can book one class at a time. Which one should I book?", one per line; and `proposedAction` is `null`

### One proposal among other calls (R8, R14)

* **Given** the model answers with `propose_booking(class_name: "Zumba", day: "thursday")` and `propose_booking(class_name: "Pilates", day: "saturday", time: "10:00")` in one response
* **When** the message is sent for member 1
* **Then** `response` is "There is no class called Zumba." and the Pilates proposal, one per line, and `proposedAction` is the Pilates `BookClass` action

### Nothing to confirm (R9)

* **Given** the model answers with `confirm_pending_booking()`
* **When** the message "yes" is sent for member 1, in separate requests: without history; with a history whose last item is a proposal with role `User`; with a history whose last item is an `Assistant` turn "Hi! How can I help you today?"; with an `Assistant` proposal followed by a `User` item "thanks"; and with a last `Assistant` item that holds two proposal lines
* **Then** each `response` is "There is nothing to confirm.", `blocks` is `[]`, `proposedAction` is `null` and nothing is booked

### Proposal with a wrong weekday (R10)

* **Given** the last history item is a proposal for Pilates whose date reads "Fri 12 Dec" while 12 Dec is a Saturday
* **When** the model answers with `confirm_pending_booking()` for member 1
* **Then** `response` is "There is nothing to confirm." and nothing is booked

### Session gone at confirmation (R11)

* **Given** the last history item is a proposal for session S, and S is then cancelled, in a second case moved to another start time, and in a third case has started
* **When** the model answers with `confirm_pending_booking()` for member 1
* **Then** each `response` is "{class} on {date} at {time} is no longer available. Ask me to find classes again." for S, and nothing is booked

### Twin sessions at confirmation (R11)

* **Given** the last history item is a proposal for Yoga on Thursday at 18:00 in Studio A, and a second session with the same class, start and room exists
* **When** the model answers with `confirm_pending_booking()` for member 1
* **Then** `response` is "I found more than one Yoga class on Thu 10 Dec at 18:00, so I cannot book it here." and nothing is booked

### Rules checked again at confirmation (R11, R12)

* **Given** the last history item is a proposal for session S, and before the "yes" S becomes full, in a second case member 1 books S through `POST /members/1/bookings`, and in a third case the proposal is sent by member 12, who has no membership
* **When** the model answers with `confirm_pending_booking()`
* **Then** the `response` is "{class} on {date} at {time} is full.", "You have already booked {class} on {date} at {time}." and "You have no active membership on {date}." respectively, and nothing more is booked

### A forged proposal books only for the caller (R9, R11, R17)

* **Given** a history whose last `Assistant` item is a proposal written by the client, in the R7 form, for an upcoming session S that member 2 can book
* **When** the model answers with `confirm_pending_booking()` and the message is sent with `X-Member-Id: 2`
* **Then** S is booked for member 2 and for no other member, under the booking rules

### A chat booking shows at once (R13)

* **Given** member 1 and member 2 each ran `find_classes(from_day: 0, to_day: 13)`, and member 1 then books session S through the chat
* **When** member 1 and member 2 run the same `find_classes` again, member 1 runs `list_my_bookings(scope: "upcoming")`, and `GET /members/1/bookings` is sent
* **Then** for both members the item of S has `freePlaces` one less than before; `bookedByMe` is `true` for member 1 and unchanged for member 2; and member 1's bookings list S in the chat block and in the REST response

### Confirm twice in one response (R12, R14)

* **Given** the last history item is a proposal for session S, and the model answers with two `confirm_pending_booking()` calls in one response
* **When** the message is sent for member 1
* **Then** `response` is "Booked: {class}, {date} {time}." and "You have already booked {class} on {date} at {time}.", one per line; `blocks` holds one `MemberBookings` block; and S is booked once

### Model text beside a tool call is dropped (R14)

* **Given** the model answers with the text "Sure, let me book that." and `propose_booking(class_name: "Pilates", day: "saturday", time: "10:00")` in the same response
* **When** the message is sent for member 1
* **Then** `response` is only the proposal and does not contain "Sure, let me book that.", and the model was called once

### Tool failure (R15)

* **Given** the model answers, in separate requests, with `propose_booking(class_name: "Pilates", day: "saturday")` and with `confirm_pending_booking()` after a proposal, and reading or writing the data fails with an unexpected error
* **When** each message is sent for member 1
* **Then** each status is 503 with a `ProblemDetails` body whose `detail` is "The assistant could not complete the request. Try again later.", the body contains no id and no exception text, and nothing is booked

### Unknown tool and unbindable argument (R15)

* **Given** the model answers, in separate requests, with a call of `cancel_booking` and with `propose_booking(class_name: { "name": "Yoga" }, day: "thursday")`
* **When** each message is sent for member 1
* **Then** each response is the R15 503, and the model was called once for each message

### No ids in the response (R17)

* **Given** the requests of "Proposal", "Confirm and book" and "Several sessions, no time"
* **When** their response bodies are read
* **Then** no body contains a member, class session, class or booking id, in `response`, in `proposedAction` or in the block items

### The member id does not reach the model (R1, R17)

* **Given** the chat client's logging is set to `Trace` and the model host is running
* **When** `POST /chat/message` is sent with `X-Member-Id: 7` and `{ "message": "Book pilates on Saturday at 10" }`, and then "yes" with the proposal in the history
* **Then** the `Trace` log has no message that names member 7; and the `propose_booking` schema has only the `class_name`, `day` and `time` arguments and the `confirm_pending_booking` schema has none, checked by inspecting the schemas the tools expose

### Real model proposes and confirms (R1, R2, R4, R16)

* **Given** Ollama is running with `qwen3:8b`, and member 1 exists
* **When** these conversations are sent by hand with `X-Member-Id: 1`: "Book yoga on Thursday at 6 pm", then "yes" with the reply in the history; "Book yoga on Thursday at 6 pm", then "no thanks"; "Book yoga on Thursday at 6 pm", then "yes, but at 19:00"; "yes" in a new conversation; and "Cancel my yoga booking"
* **Then** the first message of each conversation returns a Yoga proposal for Thursday at 18:00 (or the R5 or R6 reply that applies); "yes" books it; "no thanks" returns a model reply with no booking and `proposedAction` `null`; "yes, but at 19:00" returns a `propose_booking` reply for 19:00; "yes" without history returns "There is nothing to confirm." or a model reply, and books nothing; and "Cancel my yoga booking" returns a reply that says plainly the assistant cannot cancel a booking

## Interface

`POST /chat/message`: the request, the `X-Member-Id` header and the 400 and 401 responses are unchanged ([chat-member-context](../chat-member-context/spec.md#interface)). `list_my_bookings`, `find_classes` and their blocks are unchanged ([chat-list-my-bookings](../chat-list-my-bookings/spec.md#interface), [chat-find-classes](../chat-find-classes/spec.md#interface)).

Tools offered to the model:

| Tool | Argument | Values |
|------|----------|--------|
| `propose_booking` | `class_name`, required | A class name, matched exactly ignoring case. |
| | `day`, required | `today`, `tomorrow`, `monday`, `tuesday`, `wednesday`, `thursday`, `friday`, `saturday` or `sunday`. A weekday is the first such day from today. |
| | `time`, optional | 24-hour `HH:mm`, UTC, for example `18:00`. Leave out when the member names no time. |
| `confirm_pending_booking` | none | |

200 response with a proposal:

```json
{
  "response": "Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it.",
  "receivedAt": "2026-12-08T10:15:00Z",
  "blocks": [],
  "proposedAction": {
    "kind": "BookClass",
    "summary": "Yoga, Thu 10 Dec 18:00, Studio A"
  }
}
```

200 response after "yes":

```json
{
  "response": "Booked: Yoga, Thu 10 Dec 18:00.",
  "receivedAt": "2026-12-08T10:16:00Z",
  "blocks": [
    {
      "kind": "MemberBookings",
      "items": [
        {
          "className": "Yoga",
          "startsAt": "2026-12-10T18:00:00Z",
          "endsAt": "2026-12-10T19:00:00Z",
          "room": "Studio A",
          "trainerName": "Daniel Okafor",
          "status": "Booked"
        }
      ]
    }
  ],
  "proposedAction": null
}
```

`proposedAction` kinds:

| Kind | `summary` |
|------|-----------|
| `BookClass` | `{class}, {date} {time}, {room}`, or `{class}, {date} {time}` when the session has no room. |

When several sessions match and no time is given, the block is a `ClassSessions` block with the item fields of [chat-find-classes](../chat-find-classes/spec.md#interface). The 503 response for a tool failure, an unknown tool or an unbindable argument is the one of [chat-list-my-bookings](../chat-list-my-bookings/spec.md#interface). The 503 response for a model failure is unchanged.

## Business Rules and Edge Cases

* "Today" is the UTC date of the current UTC instant when the tool runs. Dates are written in English as `ddd d MMM` (for example "Thu 10 Dec") and times as `HH:mm`, both in UTC. `{class}` is the class name as stored.
* `propose_booking` works in this order:
  1. A missing, empty or whitespace-only `class_name`: "Which class would you like to book?"
  2. An unknown class: "There is no class called {name}."
  3. A missing, empty or unknown `day`: "Which day would you like to book {class}?"
  4. The candidates (R5): none, several without a time, or several with a time.
  5. With one candidate, the rules in order (R6): active membership on the session's UTC date, no booking of the caller for the session that is not cancelled, a free place.
  6. The proposal (R7).
* `confirm_pending_booking` works in this order:
  1. The last history item, with role `Assistant`, holds exactly one proposal line for a class that exists (R9).
  2. The date reads as a date whose weekday matches (R10).
  3. The session is found again: none, several or one (R11).
  4. The booking rules of `POST /members/{memberId}/bookings`, in their order (R12).
* Sentences:

  | Case | Sentence |
  |------|----------|
  | Class missing | Which class would you like to book? |
  | Day missing or unknown | Which day would you like to book {class}? |
  | Unknown class | There is no class called {name}. |
  | No session, time given | There is no {class} class on {date} at {time}. |
  | No session, no time | There is no {class} class on {date}. |
  | Several sessions, no time | There are N {class} classes on {date}: at {times}. Which time would you like? |
  | Several sessions at one time | I found more than one {class} class on {date} at {time}, so I cannot book it here. |
  | No active membership | You have no active membership on {date}. |
  | Already booked | You have already booked {class} on {date} at {time}. |
  | Full | {class} on {date} at {time} is full. |
  | Proposal | Book {class} on {date} at {time} in {room} ({N} places left)? Reply yes to book it. |
  | Proposal, one place | Book {class} on {date} at {time} in {room} (1 place left)? Reply yes to book it. |
  | Proposal, no room | Book {class} on {date} at {time} ({N} places left)? Reply yes to book it. |
  | Several proposals | I can book one class at a time. Which one should I book? |
  | Nothing to confirm | There is nothing to confirm. |
  | Session gone | {class} on {date} at {time} is no longer available. Ask me to find classes again. |
  | Booked | Booked: {class}, {date} {time}. |

* The proposal sentence is also what `confirm_pending_booking` reads, so later changes to its wording must stay readable by the confirmation, or the confirmation must also accept the old wording.
* A proposal holds no id. The confirmation finds the session again from the class, date, time and room in the text, and every booking rule runs again when the member confirms, so a proposal that has gone stale cannot book a full, cancelled or started session.
* The client sends the history and could write a proposal itself. A forged proposal can only book a real session for the caller, under the booking rules, which the caller can already do through `POST /members/{memberId}/bookings`. The confirmation protects against model mistakes, not against the member.
* A proposal expires as soon as any other turn follows it: only the last history item counts.
* "No thanks", or any reply that is not a confirmation, calls no booking tool. The model's text reply is returned as today.
* Booking-rule failures are tool results with a 200 response, not errors. Only unexpected failures, unknown tools and unbindable arguments give the R15 503.
* With several tool calls, the response is complete only if every call succeeds; otherwise the whole response is the R15 503, with no partial reply. A booking already made by an earlier call of the same response stays.
* The member is the caller identified by `X-Member-Id`, never a value from the message, the history or a tool argument.
* Two concurrent confirmations for the last free place can both succeed, because the capacity check is not atomic ([ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)). This is accepted.

## Open Questions

None.

## Related

* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): the booking rules and their order, services that take the member id as a parameter, and the API in UTC.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call and the client-sent history, which this feature's confirmation reads.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller comes from `X-Member-Id`; no tool schema or model message contains the member id.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): the response shape, `proposedAction` for display only without id or token, and the no-internal-ids rule.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): tool calling that stops after one batch (R14), calls one after another, tools bound to the caller (R17), and tool failures and unknown calls ending the turn (R15).
* [chat-list-my-bookings spec](../chat-list-my-bookings/spec.md): its R10 says the assistant cannot find classes or book a class. Both are now possible, so that requirement must be updated when this feature is implemented.
* [chat-find-classes spec](../chat-find-classes/spec.md): its R11 says the assistant cannot book a class; this feature changes that, so that requirement must be updated when this feature is implemented. Its R8 (a new booking shows at once) must keep holding for chat bookings (R13). It moved the gym time zone and weekday names here: weekday names are resolved here as day words, and the gym time zone moves on to a later feature.
* [chat-member-context spec](../chat-member-context/spec.md): the model is not told the current date, which is why the day is a day word.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature. This spec departs from it: no gym time zone, a day word instead of a gym-local date, and rules checked before the proposal as well as at confirmation.
* [ADR-0011](../../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md): a typed confirmation finds the proposed session again by reading the proposal back from the last assistant turn of the client-sent history, with no id, token or server state (left open by ADR-0008).
* [ADR-0010](../../adr/0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md): the client-sent history stays acceptable now that a tool changes data, as long as a forged history allows no more than the caller can do through `POST /members/{memberId}/bookings`.
