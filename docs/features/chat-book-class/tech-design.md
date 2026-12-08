---
status: implemented
date: 2026-12-08
spec: spec.md
adrs: [ADR-0002, ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0007, ADR-0008, ADR-0009, ADR-0010, ADR-0011]
---

# Technical design: Chat: book a class

## Approach

The feature adds two chat tools to the mechanism of [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md):
* `ProposeBookingTool` (`propose_booking`);
* `ConfirmPendingBookingTool` (`confirm_pending_booking`).

Both are scoped `IChatTool`s in `Chat/ChatTools/`, registered after `FindClassesTool`, so `ChatToolSet` offers all four tools on every request (R1). The function-invocation pipeline, the batch-aware invoker and the one-call-per-message flow are unchanged. They already cover R14 and the unknown-tool and unbindable-argument cases of R15.

The tools reach data only through BusinessLogic services, and they pass the caller's member id as a parameter ([ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0010](../../adr/0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md)):
* `IClassSessionService.FindClassByNameAsync` and `FindForMemberAsync`, both existing, for the class and the sessions, with narrow time windows;
* a new `IBookingService.CheckBookingAsync`, which runs the rules of `BookClassAsync` without the insert, for the check before a proposal (R6);
* `IBookingService.BookClassAsync`, for the booking itself (R11, R12).

A new `BookingFailure` enum on the booking results tells the tools which rule failed. The REST outcomes and status codes stay unchanged.

The proposal sentence is written and read by one definition, `BookingProposal` in `Chat/Models` ([ADR-0011](../../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md)). `confirm_pending_booking` reads only the last history item. It gets the history from the request's `ChatToolRun`, which now carries it. `ChatRequestContext` stays the authenticated caller only ([ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md)).

`ChatToolOutput` gets an optional block and an optional proposed action. From them, `ChatService` builds `proposedAction` and applies the one-proposal rule (R8) ([ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md)). The system prompt changes for R16.

Web needs no code change. There is no schema change and nothing is cached, so a chat booking shows at once everywhere (R13).

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Controllers/ChatController.cs`: unchanged. "Not succeeded → 503 `ProblemDetails` with `result.Reason`" already covers R15.
* `src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs`: unchanged. `ChatProposedAction` → `ChatProposedActionResponse` and both block arms already exist. `ChatService` puts only non-null blocks into `ChatReply.Blocks`.
* `src/ChatApi/ChatApi.Web/Controllers/MemberBookingsController.cs`: unchanged. It maps `BookClassResult.Outcome`, which keeps its values. The new `Failure` member is not used.
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http`: change. Add one request for each Test Plan entry that can be sent by hand with the real model, including the two-message conversations with the proposal as the last `Assistant` history item. In the header comment:
  * say that the chat can propose and book a class;
  * say that "Invoking propose_booking" and "Invoking confirm_pending_booking" in the `Trace` log show the calls;
  * say that bookings are checked with `GET /members/{memberId}/bookings`.

  Change the request "The assistant cannot book" into a cancel request ("Cancel my yoga booking").

### BusinessLogic

* `src/ChatApi/ChatApi.BusinessLogic/Bookings/Models/BookingFailure.cs`: add. One value per booking rule that can fail, in ADR-0003 order (signatures below).
* `src/ChatApi/ChatApi.BusinessLogic/Bookings/Models/BookingCheckResult.cs`: add. The result of `CheckBookingAsync`: `Outcome` (the same values as a booking attempt), `Failure` and `Reason`.
* `src/ChatApi/ChatApi.BusinessLogic/Bookings/Models/BookClassResult.cs`: change.
  * Add `BookingFailure? Failure`, which is null on success.
  * The `NotFound`, `Conflict` and `RuleViolation` factories take the failure.
  * The pairs are fixed:
    * `MemberNotFound` and `SessionNotFound` → `NotFound`;
    * `SessionCancelled`, `SessionStarted` and `NoActiveMembership` → `RuleViolation`;
    * `AlreadyBooked` and `SessionFull` → `Conflict`.
  * The reasons are unchanged.
* `src/ChatApi/ChatApi.BusinessLogic/Bookings/IBookingService.cs`: change. Add `CheckBookingAsync`.
* `src/ChatApi/ChatApi.BusinessLogic/Bookings/BookingService.cs`: change. The rules move into one private check, which both methods call:
  * The check takes the member id, the session id and `now`.
  * It runs the rules in ADR-0003 order: member exists, session exists, not cancelled, not started, active membership on the session's UTC date, no live booking, a free place.
  * It returns the first failure, with its `BookingFailure`, or the loaded session.
  * `CheckBookingAsync` returns the check's result and inserts nothing.
  * `BookClassAsync` runs the check, then inserts as today. `DuplicateLiveBooking` from `TryAddAsync` becomes `Conflict` with `AlreadyBooked`.
  * The REST behaviour, reasons and status codes do not change (R6, R11, R12).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatToolOutput.cs`: change. It becomes `ChatToolOutput(ChatBlock? Block, string Sentence, ChatProposedAction? ProposedAction = null)`. The existing tools still pass a block and no action.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatToolRun.cs`: change. The constructor takes the request's history, and a read-only `History` exposes it (R9). `Tools` and `Outputs` are unchanged.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/IChatToolSet.cs`, `Chat/ChatToolSet.cs`: change. `CreateRun(context, history)` passes the history to the new `ChatToolRun`. `IChatTool` is unchanged.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/BookingProposal.cs`: add. It is the one definition of the proposal sentence (ADR-0011):
  * **Writing (R7).**
    * `ToSentence()` writes "Book {class} on {date} at {time} in {room} ({N} places left)? Reply yes to book it.", with "(1 place left)" when N is 1 and without " in {room}" when `Room` is null.
    * `ToSummary()` writes "{class}, {date} {time}, {room}", without ", {room}" when there is no room.
    * `ToProposedAction()` returns `new ChatProposedAction(ActionKind, ToSummary())`, where `ActionKind` is `"BookClass"`.
  * **Formats.** `FormatDate` writes `ddd d MMM` and `FormatTime` writes `HH:mm`, both with `CultureInfo.InvariantCulture` and the UTC value. Every booking sentence of both tools uses them.
  * **Reading (R9, R10).** `TryReadSingle(text, today, out proposal)` does the following:
    * It splits `text` into lines on `\r\n`, `\n` or `\r`, with no other trimming.
    * It matches each line in full against one anchored, case-sensitive, culture-invariant pattern built from the same pieces as `ToSentence()`:
      * a non-empty class;
      * a weekday abbreviation `Mon`…`Sun`;
      * a day number `1`…`31` without a leading zero;
      * a month abbreviation `Jan`…`Dec`;
      * a time of two hour digits `00`…`23`, a colon and two minute digits;
      * an optional ` in {room}`;
      * `(1 place left)`, or `({N} places left)` with N ≥ 2 and no leading zero.
    * Exactly one line must match.
    * The date is the date with that day and month nearest to `today`, among the previous, current and next year; on a tie, the later date counts. It must exist, and its weekday must equal the abbreviation.
    * On success it returns the class as written, the UTC start, the room or null, and N. N is never compared with the current free places.
    * Otherwise it returns false. The caller then checks that the class exists.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/ProposeBookingTool.cs`: add. A scoped `IChatTool` with these dependencies: `IClassSessionService`, `IBookingService` and `IMapper`.
  * It builds `propose_booking` with `AIFunctionFactory`. The parameters are `string? class_name = null`, `JsonElement? day = null` and `JsonElement? time = null`, plus the cancellation token.
  * A private `DelegatingAIFunction` subclass overrides `JsonSchema` with the schema under Key Types (R1, R17).
  * It reads `now = DateTime.UtcNow` once, and `today = now.Date`. Then it works in the order of the spec's Business Rules. Each path appends exactly one output and returns its sentence:
  1. **Class (R2, R3).** Trim `class_name`.
     * Null, empty or whitespace: "Which class would you like to book?", with no block.
     * Otherwise call `FindClassByNameAsync`. If it returns `null`: "There is no class called {trimmed name}.", with no block.
     * `{class}` from here on is the stored name.
  2. **Day (R2).** `day` counts only as a JSON string. It is trimmed and compared with the nine day words ignoring case (`OrdinalIgnoreCase`).
     * `today` is today, and `tomorrow` is today + 1.
     * A weekday is the first date from today to today + 6 with that `DayOfWeek`.
     * Anything else, including a missing value, a non-string or "next week", gives "Which day would you like to book {class}?", with no block.
  3. **Time (R4).** `time` counts only as a JSON string. Trimmed, it must match `^([01]?[0-9]|2[0-3]):[0-5][0-9]$`, with ASCII digits only, so `7:00` and `07:00` both count. Otherwise, including a non-string, it is not given.
  4. **Candidates (R5).**
     * Call `FindForMemberAsync(context.MemberId, new ClassSessionSearchCriteria(from, date + 1 day, classId), ct)`, where `from` is the later of the day's start and `now + 1 tick`, so a session that has started is excluded.
     * When a time is given, keep only the sessions whose UTC time of day equals it.
     * Keep the repository order: by start, then by id.
     * With no candidate: "There is no {class} class on {date} at {time}." or "There is no {class} class on {date}.".
     * With several candidates and no time:
       * Add one `ClassSessions` block with the candidates mapped to `ClassSessionsItem` through `IMapper`, ordered by `StartsAt`, then `ClassName` (as `find_classes`).
       * The sentence is "There are N {class} classes on {date}: at {times}. Which time would you like?". N is the number of candidates. {times} are their distinct start times in order, joined as "a and b" or "a, b and c".
     * With several candidates and a time: "I found more than one {class} class on {date} at {time}, so I cannot book it here.".
  5. **Rules (R6).** With one candidate, call `CheckBookingAsync(context.MemberId, session.ClassSessionId, ct)`. Map the failure:
     * `NoActiveMembership`: "You have no active membership on {date}.";
     * `AlreadyBooked`: "You have already booked {class} on {date} at {time}.";
     * `SessionFull`: "{class} on {date} at {time} is full.";
     * `SessionNotFound`, `SessionCancelled` or `SessionStarted`, when the session changed after the search: the step 4 "There is no…" sentence for the request's date and time (see Risks);
     * `MemberNotFound`: a `ChatToolException` (R15).
  6. **Proposal (R7).** Build `BookingProposal` from the candidate's class name, start, room and `FreePlaces`. Append `ChatToolOutput(null, proposal.ToSentence(), proposal.ToProposedAction())`.

  Failures follow `FindClassesTool`: any exception other than a `ChatToolException` is wrapped in a `ChatToolException`, except an `OperationCanceledException` caused by the caller's token (R15). A `class_name` that is an object, an array or a number fails to bind inside `AIFunction.InvokeAsync`, and the invoker already wraps that (R15).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/ConfirmPendingBookingTool.cs`: add. A scoped `IChatTool` with the same dependencies.
  * It builds `confirm_pending_booking` with `AIFunctionFactory` from a lambda that takes only the cancellation token. The factory schema has no properties, so no override is needed (R1, R17, ADR-0011).
  * It reads `now` and `today` once. Each path appends exactly one output, with no proposed action:
  1. **Last turn (R9).** Take `run.History`'s last item. If there is none, or its role is `User`: "There is nothing to confirm.", with no block.
  2. **Proposal (R9, R10).** `BookingProposal.TryReadSingle(last.Text, today, out proposal)`. On false: "There is nothing to confirm."
  3. **Class (R9).** `FindClassByNameAsync(proposal.ClassName)` must return a class whose stored name equals the proposal's class exactly (ordinal). Otherwise: "There is nothing to confirm."
  4. **Find the session again (R11).**
     * If the start is not after `now`: "{class} on {date} at {time} is no longer available. Ask me to find classes again."
     * Otherwise call `FindForMemberAsync(context.MemberId, new ClassSessionSearchCriteria(start, start + 1 tick, classId), ct)`.
     * Keep the sessions whose `Room` equals the proposal's room (ordinal; null matches only null).
     * None: the "no longer available" sentence.
     * Several: "I found more than one {class} class on {date} at {time}, so I cannot book it here."
  5. **Book (R11, R12).** With one session, call `BookClassAsync(context.MemberId, session.ClassSessionId, ct)`.
     * On success: "Booked: {class}, {date} {time}.", plus one `MemberBookings` block holding the new booking mapped to `MemberBookingsItem` through `IMapper`, with status `Booked`.
     * On failure: the step-5 sentences of `ProposeBookingTool` for `NoActiveMembership`, `AlreadyBooked` and `SessionFull`.
     * `SessionNotFound`, `SessionCancelled` or `SessionStarted` give the "no longer available" sentence (see Risks).
     * `MemberNotFound` gives a `ChatToolException`.

  Failure wrapping is as in `ProposeBookingTool` (R15).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs`: change.
  * Call `toolSet.CreateRun(context, history)`.
  * When tools ran, the reply is built from the outputs in call order:
    * the blocks that are not null;
    * the sentences joined with `\n`;
    * the proposed action:
      * **one proposal:** its action;
      * **none:** `null`;
      * **two or more (R8):** the first proposal's sentence is replaced by "I can book one class at a time. Which one should I book?", the later proposals' sentences are left out, and the action is `null`.
  * The calls-equal-outputs check is unchanged: each call still appends one output.
  * Without tool calls, the reply is unchanged (R14).
  * The system prompt becomes the R16 text under Key Types.
* `src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs`: change. Register `ProposeBookingTool`, then `ConfirmPendingBookingTool`, as scoped `IChatTool`s after `FindClassesTool`. The pipeline and `InvokeChatToolAsync` are unchanged.
* Unchanged: `ListMyBookingsTool`, `FindClassesTool`, `ClassSessionService`, `ChatRequestContext` and `Mapping/BusinessLogicMappingRegister.cs`. The rules `MemberBooking` → `MemberBookingsItem` and `MemberClassSession` → `ClassSessionsItem` already exist.

### DataAccess

Unchanged. The existing repository methods cover every query: `GetByIdWithDetailsAsync`, `SearchBookableAsync`, `GetAllAsync`, `HasActiveAsync`, `HasLiveBookingAsync`, `CountLiveAsync` and `TryAddAsync`.

## Key Types and Signatures

```csharp
namespace ChatApi.BusinessLogic.Bookings.Models;

/// The booking rule that failed, in ADR-0003 order.
public enum BookingFailure
{
    MemberNotFound,
    SessionNotFound,
    SessionCancelled,
    SessionStarted,
    NoActiveMembership,
    AlreadyBooked,
    SessionFull,
}

/// The result of checking the booking rules without booking (R6).
public sealed record BookingCheckResult(BookingOutcome Outcome, BookingFailure? Failure, string? Reason)
{
    public bool Passed { get; }    // Outcome == Success
    public static BookingCheckResult Pass();
    public static BookingCheckResult Fail(BookingOutcome outcome, BookingFailure failure, string reason);
}

public sealed record BookClassResult(BookingOutcome Outcome, MemberBooking? Booking, string? Reason, BookingFailure? Failure)
{
    [MemberNotNullWhen(true, nameof(Booking))] public bool Succeeded { get; }
    public static BookClassResult Success(MemberBooking booking);
    public static BookClassResult NotFound(BookingFailure failure, string reason);
    public static BookClassResult Conflict(BookingFailure failure, string reason);
    public static BookClassResult RuleViolation(BookingFailure failure, string reason);
}

namespace ChatApi.BusinessLogic.Bookings;

public interface IBookingService
{
    Task<MemberBookingsResult> GetMemberBookingsAsync(int memberId, MemberBookingsFilter filter, CancellationToken ct = default); // unchanged
    Task<BookClassResult> BookClassAsync(int memberId, int classSessionId, CancellationToken ct = default);                    // same rules, now with Failure

    /// Checks every rule of BookClassAsync, in the same order, without booking.
    Task<BookingCheckResult> CheckBookingAsync(int memberId, int classSessionId, CancellationToken ct = default);
}

namespace ChatApi.BusinessLogic.Chat.Models;

public sealed record ChatToolOutput(ChatBlock? Block, string Sentence, ChatProposedAction? ProposedAction = null);

public sealed class ChatToolRun
{
    public ChatToolRun(IReadOnlyList<ChatTurn> history);
    public IReadOnlyList<ChatTurn> History { get; }        // the client-sent history, oldest first (R9)
    public IReadOnlyList<AITool> Tools { get; }            // unchanged
    public IReadOnlyList<ChatToolOutput> Outputs { get; }  // unchanged
}

/// The proposal sentence, written and read by one definition (R7, R9, R10, ADR-0011). Times are UTC.
public sealed record BookingProposal(string ClassName, DateTimeOffset StartsAt, string? Room, int FreePlaces)
{
    public const string ActionKind = "BookClass";
    public string ToSentence();
    public string ToSummary();
    public ChatProposedAction ToProposedAction();
    public static string FormatDate(DateTimeOffset value);   // ddd d MMM, invariant culture
    public static string FormatTime(DateTimeOffset value);   // HH:mm
    public static bool TryReadSingle(string text, DateTime today, [NotNullWhen(true)] out BookingProposal? proposal);
}

namespace ChatApi.BusinessLogic.Chat;

public interface IChatToolSet
{
    ChatToolRun CreateRun(ChatRequestContext context, IReadOnlyList<ChatTurn> history);
}

namespace ChatApi.BusinessLogic.Chat.ChatTools;

public sealed class ProposeBookingTool(IClassSessionService classSessions, IBookingService bookings, IMapper mapper) : IChatTool;
public sealed class ConfirmPendingBookingTool(IClassSessionService classSessions, IBookingService bookings, IMapper mapper) : IChatTool;
```

System prompt (R16), exact text:

```text
You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers, bookings and
memberships in a friendly and concise way.
You can show the member their own bookings with the list_my_bookings tool: use scope "upcoming" for future
bookings, "past" for earlier or attended classes, and "all" for both.
You can show the classes on offer with the find_classes tool. Use class_name only when the member names a class.
Leave out from_day and to_day unless the member names a relative period such as today, tomorrow or next week.
Days count from today: tomorrow is from_day 1 and to_day 1, next week is from_day 7 and to_day 13. When the member
names a weekday, leave the days out.
You can book a class for the member after the member confirms a proposal. When the member asks to book a class, call
propose_booking with the class name, the day (today, tomorrow or a weekday) and, only if the member names one, the
time as 24-hour HH:mm, for example 18:00 for 6 pm. When the member agrees to the booking proposal in your last reply,
for example with "yes", call confirm_pending_booking. Never call confirm_pending_booking otherwise. When the member
changes the proposal, for example "yes, but at 19:00", call propose_booking again.
You cannot cancel a booking. When asked to, say so plainly and do not pretend that you did it.
```

Tool schemas sent to the model (R1, R17):

```json
{
  "name": "propose_booking",
  "description": "Proposes booking one class session for the calling member. Nothing is booked until the member confirms.",
  "parameters": {
    "type": "object",
    "properties": {
      "class_name": {
        "type": "string",
        "description": "The class name, for example Yoga."
      },
      "day": {
        "type": "string",
        "enum": ["today", "tomorrow", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"],
        "description": "today, tomorrow or a weekday. A weekday is the next such day from today, today included."
      },
      "time": {
        "type": "string",
        "description": "Start time, 24-hour HH:mm in UTC, for example 18:00. Leave out when the member names no time."
      }
    },
    "required": ["class_name", "day"]
  }
}
```

```json
{
  "name": "confirm_pending_booking",
  "description": "Books the class proposed in your last reply, after the member agreed to it.",
  "parameters": { "type": "object", "properties": {} }
}
```

R15 detail, unchanged: "The assistant could not complete the request. Try again later."

## Data and Migrations

No schema change. There is no migration and no seed-data change. Two sessions with the same class, start and room stay possible, because the spec has no unique index.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| `class_name` missing, empty or whitespace | "Which class would you like to book?", no block, no action | 200 (R2) |
| `class_name` matches no class | "There is no class called {name}.", no block | 200 (R3) |
| `day` missing, empty, not a day word or not a string | "Which day would you like to book {class}?", no block | 200 (R2) |
| `time` missing, empty, malformed or not a string | Treated as not given; no error | 200 (R4) |
| No candidate / several without time / several at the time | The matching R5 sentence; a `ClassSessions` block only for several without time | 200 (R5) |
| Rule fails before the proposal: no membership, already booked, full | The R6 sentence for the first failing rule | 200 (R6) |
| Session not found, cancelled or started between search and check | The R5 "There is no…" sentence (reading, see Risks) | 200 |
| Two or more proposals in one model response | Merged into "I can book one class at a time. Which one should I book?"; `proposedAction` null | 200 (R8) |
| No history, last item `User`, no or several proposal lines, wrong weekday, unknown class | "There is nothing to confirm.", nothing booked | 200 (R9, R10) |
| Proposed session gone at confirmation (cancelled, moved, started, or gone during booking) | "{class} on {date} at {time} is no longer available. Ask me to find classes again." | 200 (R11) |
| Twin sessions at confirmation | The R5 "more than one" sentence, nothing booked | 200 (R11) |
| Rule fails at confirmation | The R6 sentence; nothing booked | 200 (R12) |
| `BookingFailure.MemberNotFound` in either tool | `ChatToolException` → `ToolFailed` | 503, R15 detail |
| A data read or write throws in either tool | Wrapped in `ChatToolException`; the batch stops; the model is not called again; a booking made by an earlier call stays | 503, R15 detail, no id or exception text |
| `class_name` cannot be bound (object, array, number) | Binding fails in `InvokeAsync`; the invoker wraps it | 503, R15 detail |
| Unknown tool (`cancel_booking`) | `TerminateOnUnknownCalls`; the call has no output → `ToolFailed` | 503, R15 detail |
| The model call fails | `ModelUnavailable`, unchanged | 503, today's detail |
| `X-Member-Id` or the body is invalid | Unchanged | 401 or 400 |
| `POST /members/{memberId}/bookings` with any outcome | Unchanged: the same statuses and reasons; `Failure` is not exposed | 201, 404, 409, 422 |

## Test Plan

All tests are manual, as in chat-find-classes. There are two kinds:
* **Real model:** requests in `ChatApi_post_chat_message.http` against the seeded database, with Ollama running `qwen3:8b`. The calls are checked in the `Trace` log ("Invoking propose_booking", "Invoking confirm_pending_booking").
* **Scripted:** for "the model answers with …" criteria, a throwaway program that is not committed. It runs the real `ConfigureBusinessLogic` and `ConfigureDataAccess` against a copy of the seeded database and a fake OpenAI-compatible server. The server returns the scripted tool calls and counts its requests. Sessions that the criteria add or change (twin, 07:00, no room, cancelled, moved, started, full) are changed in that copy, never in `data/gym.db`.

Bookings are checked with `GET /members/{memberId}/bookings` and sessions with `GET /class-sessions`. Dates below are examples for a request on Tue 8 Dec.

* Proposal (R1, R2, R7, R17): scripted Pilates, saturday, 10:00, member 1. Check:
  * status 200, the exact sentence with N equal to `freePlaces` from `GET /class-sessions`;
  * the `BookClass` action with the summary "Pilates, Sat 12 Dec 10:00, Studio A";
  * `blocks: []`, and no new booking.
* One place left (R7): scripted, in the database copy, a session with exactly one free place. The sentence ends with "(1 place left)? Reply yes to book it.".
* Session without a room (R7): scripted, in the database copy, an upcoming session with `Room` null. The sentence and the summary have no room.
* Confirm and book (R9 to R12, R17): scripted `confirm_pending_booking()` after the Pilates proposal. Check:
  * "Booked: Pilates, Sat 12 Dec 10:00.";
  * one `MemberBookings` block with one `Booked` item, and `proposedAction: null`;
  * the booking listed in `GET /members/1/bookings`;
  * no id in the body.
* Confirm a proposal without a room (R9, R11): scripted, with the no-room session's proposal. It is booked, and the sentence has no room.
* Day words (R2): scripted Yoga with `today`, `tomorrow`, `thursday`, `" Thursday "` and `"THURSDAY"`. The dates in the sentences are today, today + 1 and the first Thursday within 7 days. Also scripted `day: 4` (not a string): "Which day would you like to book Yoga?".
* Today's weekday means today (R2, R5): scripted, on a Tuesday before 18:00 UTC, Yoga with `tuesday`. The proposal is for today. Otherwise check it by review, or move a Yoga session to today in the database copy.
* Today's session has started (R5): scripted, in the database copy, today's only session of a class moved to before now, with `today`. "There is no {class} class on {today}.".
* Class missing (R2): scripted with the class missing, `""` and `"   "`. "Which class would you like to book?", `blocks: []`, `proposedAction: null`.
* Day missing or unknown (R2): scripted Yoga with the day missing, `""` and "next week". "Which day would you like to book Yoga?".
* Unknown class (R3): scripted Zumba with `thursday` and "next week". "There is no class called Zumba.".
* Case and spaces (R3): scripted `"  pilates "`. The response is the same as for "Pilates".
* Time forms (R4): scripted Pilates with `"10:00"` and `" 10:00 "`, and Spin on wednesday with `"7:00"` and `"07:00"`. Each proposes that session. Also scripted `time: 10` (a number): treated as not given.
* Time not given (R4, R7): scripted with the time missing, `""`, `"6 pm"`, `"18"` and `"25:00"`, for a class that runs once that day. Each proposes that day's session.
* No session at that time / that day (R5): scripted Yoga, thursday, 19:00, and Yoga, monday. The two R5 sentences.
* Cancelled session (R5): scripted the seeded cancelled Yoga session's day and 18:00. "There is no Yoga class on {date} at 18:00.".
* Several sessions, no time (R5): scripted, with a 07:00 Yoga session added on Thursday in the database copy. One `ClassSessions` block with two items, 07:00 first, with the `find_classes` fields. "There are 2 Yoga classes on Thu 10 Dec: at 07:00 and 18:00. Which time would you like?".
* Twin sessions (R5): scripted, with a second Yoga session at Thursday 18:00 in Studio A in the database copy. The "more than one" sentence, `blocks: []`.
* No active membership, already booked, full and rule order (R6): scripted. Check:
  * members 10 and 12 with Pilates: the membership sentence;
  * member 1 with a session they hold: the "already booked" sentence;
  * a member with an active membership and the seeded full Strength Fundamentals session: the "full" sentence;
  * member 12 with the full session: the membership sentence.
* Two proposals in one message (R8, R14): scripted `list_my_bookings` plus two `propose_booking` calls. Only the `MemberBookings` block; the bookings sentence and the one-at-a-time sentence; `proposedAction: null`.
* One proposal among other calls (R8, R14): scripted Zumba plus Pilates. Both sentences, and the Pilates action.
* Nothing to confirm (R9): scripted `confirm_pending_booking()` for each of the five histories of the criterion. "There is nothing to confirm." each time, and nothing is booked.
* Wrong weekday (R10): scripted with the proposal "Fri 12 Dec". "There is nothing to confirm.".
* Session gone at confirmation (R11): scripted, with the proposed session cancelled, moved, and started in the database copy. The "no longer available" sentence each time.
* Twin sessions at confirmation (R11): scripted. The "more than one" sentence, and nothing is booked.
* Rules checked again (R11, R12): scripted. Check:
  * the session made full in the database copy: the "full" sentence;
  * booked first through `POST /members/1/bookings`: the "already booked" sentence;
  * sent by member 12: the membership sentence.
* A forged proposal (R9, R11, R17): scripted. The client writes an R7 sentence, and the request is sent with `X-Member-Id: 2`. The session is booked for member 2 only, as `GET /members/2/bookings` and the other members' lists show.
* A chat booking shows at once (R13): scripted `find_classes(0, 13)` for members 1 and 2, then a chat booking by member 1, then the same calls again plus `list_my_bookings` and `GET /members/1/bookings`. `freePlaces` is one less for both members; `bookedByMe` is true for member 1 and unchanged for member 2; the booking is listed in both places.
* Confirm twice in one response (R12, R14): scripted two `confirm_pending_booking()` calls. "Booked: …" and "You have already booked …", one per line; one block; one booking.
* Model text beside a tool call is dropped (R14): scripted "Sure, let me book that." plus `propose_booking`. Only the proposal is returned, and the fake server counts one request.
* Tool failure (R15): scripted `propose_booking` and `confirm_pending_booking` with the database copy made unreadable, or with a throwing service in the scripted program. 503, R15 detail, no exception text, nothing booked.
* Unknown tool and unbindable argument (R15): scripted `cancel_booking` and `class_name: { "name": "Yoga" }`. 503, R15 detail, one model request each.
* No ids in the response (R17): the bodies of the proposal, confirm and several-sessions checks contain no `memberId`, `classSessionId`, `gymClassId` or `bookingId`, and no number that is one of those ids.
* The member id does not reach the model (R1, R17): `Trace` log, real model, member 7, "Book pilates on Saturday at 10", then "yes" with the reply in the history. No logged message names member 7. The scripted program prints both tools' `JsonSchema`s: `class_name`, `day` and `time`, and no properties.
* Real model proposes and confirms (R1, R2, R4, R16): sent by hand for member 1, the five conversations of the spec's last criterion. Each gives the expected result. "Cancel my yoga booking" gives a plain refusal.
* Regression: the existing chat requests (`list_my_bookings`, `find_classes`, "Hello", history, 400, 401 and 503) behave as before. `ChatApi_member_bookings.http`: the booking rules still return 201, 404, 409 and 422 with the same reasons.

## Tasks

- [x] Add `Bookings/Models/BookingFailure.cs` and `Bookings/Models/BookingCheckResult.cs`. Add `Failure` and the failure-taking factories to `Bookings/Models/BookClassResult.cs`. Add `CheckBookingAsync` to `Bookings/IBookingService.cs`. In `Bookings/BookingService.cs`, move the rules into one private check that both methods use. Build, start the app, and run `ChatApi_member_bookings.http`: the statuses and reasons are unchanged. (R6, R11, R12)
- [x] Change `Chat/Models/ChatToolOutput.cs` (optional block, proposed action) and `Chat/Models/ChatToolRun.cs` (history). Change `Chat/IChatToolSet.cs` and `Chat/ChatToolSet.cs` to `CreateRun(context, history)`. In `Chat/ChatService.cs`, pass the history, build the reply from the non-null blocks and the proposed action, and apply the R8 merge. Build, and send the existing `list_my_bookings` and `find_classes` requests: the replies are unchanged. (R8, R9, R14)
- [x] Add `Chat/Models/BookingProposal.cs`: the sentence, summary and action, the date and time formats, and `TryReadSingle` with the strict pattern, the nearest-date rule and the weekday check. Build. (R7, R9, R10)
- [x] Add `Chat/ChatTools/ProposeBookingTool.cs`: the schema override, the class, day and time reading, the candidates, the rule check, the sentences, the block, the proposal and the failure wrapping. Register it after `FindClassesTool` in `BusinessLogicServiceCollectionExtensions.cs`. Build. (R1–R8, R15, R17)
- [x] Add `Chat/ChatTools/ConfirmPendingBookingTool.cs`: the last turn, the proposal reading, the class check, finding the session again, the booking, the sentences, the `MemberBookings` block and the failure wrapping. Register it after `ProposeBookingTool`. Build. (R1, R9–R13, R15, R17)
- [x] Replace the system prompt in `Chat/ChatService.cs` with the R16 text. Build, start the app, and send "Book pilates on Saturday at 10" for member 1, then "yes" with the reply in the history. (R16)
- [x] Update `sample-requests/ChatApi_post_chat_message.http`: one request for each Test Plan entry that can be sent by hand, the header comment, and the cancel request. (R1–R17)
- [x] Build the solution: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
- [x] Schema check: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no migration is added.
- [x] Review checks from the ADR Confirmation sections:
  - ADR-0011:
    - `confirm_pending_booking` has no arguments and takes the member only from the context.
    - It reads only the last history item, only an `Assistant` one, and requires exactly one proposal line in the exact form.
    - `BookingProposal` is the only place that writes and reads the sentence.
    - The session is found again in current data, and the booking goes through `IBookingService.BookClassAsync`.
  - ADR-0010: both tools act only for `context.MemberId`, use the same services and rules as REST, check every rule again when they run, and offer nothing that REST does not.
  - ADR-0009:
    - The middleware and the reasoning default are still configured only in the `IChatClient` registration.
    - No tool sets `Terminate`, and concurrent invocation is still off.
    - The tools are built per request and call services, not repositories.
    - No schema has a member id.
    - Blocks, sentences and the proposed action come from tool outputs, never from model text.
    - A tool error maps to `ToolFailed`.
  - ADR-0008: the proposed action has no id or token; no item, text or summary has an id; the controller maps through `IMapper`.
  - ADR-0007: BusinessLogic uses no `HttpContext`, headers or claims, and no model message contains the member id.
  - ADR-0003: the booking rules and their order are unchanged and live only in `BookingService`; the REST statuses are unchanged.
  - ADR-0006: services reach data only through repositories; no new repository.
  - ADR-0005: no provider type outside the `IChatClient` registration.
  - ADR-0002 and ADR-0004: Web uses no DataAccess or Microsoft.Extensions.AI types, and mapping uses the injected config.
- [ ] Run the whole Test Plan, and note each criterion that was checked only by the scripted program or by review.
  Note: during implementation, the REST regression, the existing chat requests and the real-model requests were run against a copy of the seeded database (R1–R14 and R16 in part, and the R17 `Trace` log check). The scripted criteria, including R15 and the schema printout of R17, are left to the user, so this task stays open until they run.
- [ ] Update the docs:
  Note: the architecture and glossary edits are applied; the `/spec` runs below are open. Tasks 11 and 12 were accepted as open follow-ups when the status was set to implemented.
  - `docs/architecture/overview.md`:
    - Purpose and Scope: the model can propose and book a class after the member confirms; it cannot cancel.
    - Known Gaps:
      - Change the "cannot book" entry.
      - Weekday names are now resolved by `propose_booking`, in UTC.
      - Add twin sessions, which cannot be booked through the chat.
      - Add the proposal wording, which is a parsed format (ADR-0011).
    - Constraints: add the ADR-0011 rule if it is not covered.
  - `docs/architecture/c4-components.md`:
    - Add the `ProposeBookingTool` and `ConfirmPendingBookingTool` components and their relationships:
      - `ChatToolSet` → tools;
      - chat client pipeline → tools;
      - tools → `ClassSessionService`, `BookingService`.
    - Update the `BookingService` element (`CheckBookingAsync`), the `ChatService` element (proposed action, R8 merge, history passed to the run) and the `ChatToolSet` element (history).
    - Update the `ConfigureBusinessLogic` note.
  - `docs/architecture/glossary.md`: add "proposal" and "confirmation" only if they are missing.
  - `docs/features/chat-list-my-bookings/spec.md` R10 and `docs/features/chat-find-classes/spec.md` R11 ("cannot book") change, as this spec's Related section says. Run `/spec` for each; do not edit them by hand.
  - This spec:
    - Through `/spec chat-book-class`, add ADR-0011 to `adrs`, and replace the Related "ADR candidate" line with a link to ADR-0011.
    - Add the readings in Risks if the user wants them in the spec.
  - CLAUDE.md: no change expected; apply the three-part test.

## Risks and Alternatives

* Reading of the spec (R6, R11, R12): the service can report `SessionNotFound`, `SessionCancelled` or `SessionStarted` when the session changes between the tool's search and the check or booking. The spec defines no sentence for that. It gives the R5 "There is no…" sentence at proposal and the R11 "no longer available" sentence at confirmation, not a 503. Add it to the spec with `/spec` if it should be part of the contract.
* Reading of the spec (R1, R2, R4): `day` and `time` bind as `JsonElement`. A non-string `time` counts as not given, and a non-string `day` as unknown, instead of failing to bind and giving the R15 503. `class_name` stays a string, so an object gives the 503 that the spec's criterion requires.
* Reading of the spec (R9, R10), strict parsing:
  * lines are split on `\r\n`, `\n` or `\r`, with no other trimming;
  * the class must equal the stored name, case-sensitive;
  * "place" goes only with N = 1 and "places" only with N ≥ 2, with no leading zeros;
  * the hour has two digits;
  * the abbreviations are case-sensitive;
  * on a nearest-date tie, the later date counts;
  * only the years in which the date exists count, so 29 Feb may skip a year and a date that never exists, such as 31 Feb, gives "There is nothing to confirm." (agreed during implementation).

  A client that trims, reformats or re-cases the reply cannot confirm (ADR-0011 accepts this).
* Risk: `FreePlaces` for N comes from the search, and the rule check counts again. If a place frees up in between, a search result of 0 could pass the check and write "(0 places left)", which the strict reader rejects. Then the proposal cannot be confirmed, and the member is asked again. This can happen only in a race of milliseconds.
* Risk: the proposal wording is a parsed format (ADR-0011). Rewording it must keep the old form readable. There is no round-trip test until a test project exists. The Test Plan's confirm checks are the guard.
* Risk: twin sessions (same class, start and room) cannot be booked through the chat (R5, R11). There is no unique index (spec non-goal).
* Risk: `qwen3:8b` may call `confirm_pending_booking` on "yes, but at 19:00", or call no tool for a day word. ADR-0011 accepts a mistaken confirmation, because it books only the session that was shown. The fix is the prompt or the schema wording, noted as a deviation.
* Risk: there is still no test project. The scripted criteria run in a throwaway program that is not committed, and they are not repeated after a Microsoft.Extensions.AI upgrade or a change to the sentence (ADR-0009, ADR-0011).
* Risk: the capacity check is not atomic, so two concurrent confirmations can take the last place (ADR-0003, accepted in the spec).
* Rejected: putting the history into `ChatRequestContext`. It would mix the authenticated caller with untrusted client data (ADR-0007).
* Rejected: a history parameter on `IChatTool.CreateFunction`. Every tool would change signature, and three would ignore it.
* Rejected: reading structured proposal data sent back by the client. It changes the request contract (spec non-goal; ADR-0008, ADR-0011).
* Rejected: building the R6 check in the tool from `BookedByMe`, `FreePlaces` and a separate membership check. The rules and their order would then live in two places.
* Rejected: splitting `BookingOutcome` into one value per rule. It would change the REST controller's mapping and `MemberBookingsResult`.
* Rejected: a new `IClassSessionService` method for finding the session at an exact start. `FindForMemberAsync` with a one-tick window plus a room filter in the tool is enough.
* Rejected: format and parse code in each tool, or a static helper in `Chat/ChatTools`. ADR-0011 requires one definition, and CLAUDE.md puts model types in `Models/`.
* Rejected: a test project for this feature. It is a structure change that needs its own ADR and documentation.

## Related

* Spec: [spec.md](spec.md)
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess layering.
* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): the booking rules and their order, the member id as a parameter, UTC.
* [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md): mapping through `IMapper`.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the model call and the client-sent history.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): data only through repositories; no new repository.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller in `ChatRequestContext`, never in a schema or model message.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): `blocks`, `proposedAction` without id or token, and no internal ids.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): one batch per message, the scoped tool set, tool failures.
* [ADR-0010](../../adr/0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md): a forged history allows no more than REST.
* [ADR-0011](../../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md): the confirmation reads the proposal back from the last assistant turn.
* [Technical design: chat-find-classes](../chat-find-classes/tech-design.md) and [chat-list-my-bookings](../chat-list-my-bookings/tech-design.md): the tool pattern, the schema override and the scripted test program this design reuses.
