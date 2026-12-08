---
status: current
date: 2026-12-07
---

# Glossary

Terms used in the specs, the API and the code. Where the code uses a different name, it is given in brackets.

## Gym domain

| Term | Meaning | Code |
|------|---------|------|
| Member | A person registered at the gym. Identified by an id; the email is unique. | `Member` |
| Membership plan | A product a member can buy: name, price, duration in months, and an optional limit of class bookings per week. An inactive plan is no longer sold, but existing memberships keep it. | `MembershipPlan` |
| Membership | One member's subscription to a plan for a date range (`StartDate` to `EndDate`, both dates included). | `Membership` |
| Membership status | `Active`, `Expired` or `Cancelled`. | `MembershipStatus` |
| Active membership | A membership with status `Active` whose date range covers a given day. A member needs one on the day of a session to book it. | |
| Trainer | A staff member who leads class sessions. | `Trainer` |
| Class | A type of class the gym offers, such as Spin or Yoga, with a default duration and capacity. Also called a class type. | `GymClass` (because `class` is a C# keyword) |
| Class session | One scheduled occurrence of a class: start and end time (UTC), trainer, room and capacity. It can be cancelled. | `ClassSession` |
| Room | The studio or area of the gym where a session runs, such as "Studio A". | `ClassSession.Room` |
| Capacity | The number of places in a class session. | `ClassSession.Capacity` |
| Booking | A member's place in a class session. | `Booking` |
| Booking status | `Booked`, `Cancelled`, `Attended` or `NoShow`. | `BookingStatus` (one enum in BusinessLogic, one in DataAccess) |
| Live booking | A booking whose status is not `Cancelled`. Live bookings count against capacity, and a member can hold only one per session. | |
| Free places | Capacity minus the number of live bookings of a session. | `ClassSessionSummary.FreePlaces` |
| Full | A session with no free places left. | `ClassSessionsItem.IsFull` |
| Booked by me | The calling member holds a live booking for the session. | `MemberClassSession.BookedByMe`, `ClassSessionsItem.BookedByMe` |
| Double booking | A second live booking by the same member for the same session. Forbidden. | |
| Booking rules | The checks made before a booking is created, in order: member and session exist; session not cancelled and not started; active membership on the session date; no live booking already; free places left. | `BookingService.BookClassAsync`, [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) |
| Sample data | The fictional members, plans, trainers, classes, sessions and bookings inserted into an empty database in Development. Dates are relative to the seeding time: sessions run from one week before to two weeks after. | `GymSeedData` |

## Chat

| Term | Meaning | Code |
|------|---------|------|
| Chat model | The AI language model that writes the replies, `qwen3:8b` by default. | `ChatModel` settings |
| Model host | The server that runs the chat model and serves an OpenAI-compatible API, such as Ollama or the Gemini API. | `ChatModelOptions.Endpoint` |
| System prompt | The fixed instructions that start every conversation sent to the model. Clients cannot change it. | `ChatService.SystemPrompt` |
| Turn | One message in a conversation, from the user or from the assistant. | `ChatTurn`, `ChatTurnRole` |
| History | The earlier turns of a conversation, oldest first, which the client sends with every new message. At most 20. | `ChatMessageRequest.History` |
| Proposal | The fixed sentence `propose_booking` writes for one bookable session, such as "Book Yoga on Thu 10 Dec at 18:00 in Studio A (3 places left)? Reply yes to book it.", with a `BookClass` proposed action. Nothing is booked yet, and it holds no id. | `BookingProposal`, [ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md) |
| Confirmation | The member's agreement ("yes") to the proposal in the last assistant turn. `confirm_pending_booking` then reads that proposal back, finds its session again and books it under every booking rule. | `ConfirmPendingBookingTool`, [ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md) |
| Tool | A function the model can ask the server to run for the calling member, such as `list_my_bookings`. Its results go to the client as a block and a sentence, never back to the model. | `IChatTool`, `ChatToolSet`, [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
