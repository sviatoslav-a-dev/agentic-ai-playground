---
status: implemented
date: 2026-12-08
spec: spec.md
adrs: [ADR-0002, ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0007, ADR-0008, ADR-0009]
---

# Technical design: Chat: find classes

## Approach

The feature adds a second chat tool to the mechanism that [chat-list-my-bookings](../chat-list-my-bookings/tech-design.md) built ([ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md)). A new scoped `FindClassesTool : IChatTool` in `Chat/ChatTools/` is registered next to `ListMyBookingsTool`, so `ChatToolSet` offers both tools on every request. The function-invocation pipeline, the batch-aware invoker and the `ChatService` flow stay as they are. They already run every call of a batch in call order, make one model call, drop the model's text, and turn tool failures, unbindable arguments and unknown tools into `ToolFailed` (R9, R10).

The tool owns everything that is specific to `find_classes`:
* its schema, through a `DelegatingAIFunction` override as in `ListMyBookingsTool`;
* lenient argument parsing and the day-range rules (R2, R3);
* the reversed-range and unknown-class short cuts;
* the item order and the sentences (R5, R7).

It reaches data only through `IClassSessionService`, which gains two methods. `FindClassByNameAsync` matches a class name exactly, ignoring case, in memory over every class (R4). `FindForMemberAsync` takes the member id as a parameter ([ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)) and returns each session with its free places and a `BookedByMe` flag. The flag comes from the live bookings that `SearchBookableAsync` already loads, so one query serves both (R6). DataAccess gains an `IGymClassRepository` with no methods beyond `IRepository<T>` ([ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)).

Nothing is cached, so each run reads fresh data and R8 holds. The system prompt changes for R11. Web adds an item response record, a `[JsonDerivedType]` entry and a `MapBlock` arm ([ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md), [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md)). There is no schema change.

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Models/ClassSessionsItemResponse.cs`: add. The response record for one `ClassSessions` item, with the fields `className`, `startsAt`, `endsAt`, `room`, `trainerName`, `capacity`, `freePlaces`, `isFull` and `bookedByMe`, and no ids (R5).
* `src/ChatApi/ChatApi.Web/Models/ChatBlockResponse.cs`: change. Add `[JsonDerivedType(typeof(ChatBlockResponse<ClassSessionsItemResponse>))]` (R5).
* `src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs`: change. Declare `ClassSessionsItem` → `ClassSessionsItemResponse`, and add a `ChatBlock<ClassSessionsItem>` arm to `MapBlock` that maps the items with `new Mapper(config)`, as the `MemberBookings` arm does (R5, ADR-0004).
* `src/ChatApi/ChatApi.Web/Controllers/ChatController.cs`: unchanged. The existing "not succeeded → 503 `ProblemDetails` with `result.Reason`" mapping covers R10.
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http`: change. Add one request for each Test Plan entry that can be sent by hand. In the header comment, say that the chat can also find classes, that "Invoking find_classes" in the `Trace` log shows the arguments, and that items are compared with `GET /class-sessions`.

### BusinessLogic

* `src/ChatApi/ChatApi.BusinessLogic/ClassSessions/IClassSessionService.cs`: change. Add `FindClassByNameAsync` and `FindForMemberAsync` (signatures below). `SearchAsync` is unchanged.
* `src/ChatApi/ChatApi.BusinessLogic/ClassSessions/ClassSessionService.cs`: change. It now also depends on `IGymClassRepository`.
  * `FindClassByNameAsync(name, ct)` loads every class through `IGymClassRepository.GetAllAsync`. It returns the first class whose `Name` equals `name` under `StringComparison.OrdinalIgnoreCase`, as a `GymClassSummary` with the stored name, or `null`. The caller passes the name already trimmed (R4).
  * `FindForMemberAsync(memberId, criteria, ct)` calls `SearchBookableAsync` with the criteria's bounds and class id. `From` defaults to now, as in `SearchAsync`. It maps each session to `ClassSessionSummary` with `IMapper`, and sets `BookedByMe` to `session.Bookings.Any(b => b.MemberId == memberId)`. The loaded bookings are the live ones only (status not `Cancelled`), so `Booked`, `Attended` and `NoShow` count, and so does `FreePlaces` (R6). It keeps the repository order and does not check that the member exists: the `X-Member-Id` scheme already did (ADR-0007).
* `src/ChatApi/ChatApi.BusinessLogic/ClassSessions/Models/GymClassSummary.cs`: add. A class's id and stored name.
* `src/ChatApi/ChatApi.BusinessLogic/ClassSessions/Models/MemberClassSession.cs`: add. A `ClassSessionSummary` plus `BookedByMe` for one member.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/FindClassesTool.cs`: add. Scoped `IChatTool`. It depends on `IClassSessionService` and `IMapper`, and builds `find_classes` with `AIFunctionFactory`. The parameters are `string? class_name = null`, `JsonElement? from_day = null` and `JsonElement? to_day = null`, plus the cancellation token. A private `DelegatingAIFunction` subclass overrides `JsonSchema` with the schema under Key Types (R1). Each run does the following, in order:
  1. **Class name (R4).** Trim `class_name`. If it is null, empty or whitespace, there is no class filter. Otherwise call `FindClassByNameAsync`. If it returns `null`, append a block with `items: []` and the sentence "There is no class called {trimmed name}.", and return. This check runs before the range check (Business Rules).
  2. **Day values (R2).** A value is read as an integer when it is either of these:
     * a JSON number with a whole value (`3`, `3.0`);
     * a JSON string that parses as an integer with `NumberStyles.Integer` and `CultureInfo.InvariantCulture` (`"3"`, `" 3 "`).

     Anything else is missing: `null`, `""`, `"abc"`, `2.5`, `true`, an object, an array, or a value outside `int`. An integer is also missing when today + value + 31 days is not a valid `DateTime`, or when today + value is before `DateTime.MinValue`. This keeps every derived bound representable (see Risks).
  3. **Range (R2).** `today = DateTime.UtcNow.Date`, read once together with "now". A missing or negative `from_day` becomes 0. A missing `to_day` becomes `from_day + 6`, and a `to_day` above `from_day + 30` becomes `from_day + 30`.
  4. **Reversed range (R2, R7).** If `to_day < from_day`, append a block with `items: []` and the "in that range" sentence (with the class when there is one), and return without a query.
  5. **Query (R3, R6).** `start = max(now, today + from_day)` and `end = today + to_day + 1 day` (exclusive). Call `FindForMemberAsync(context.MemberId, new ClassSessionSearchCriteria(start, end, classId), ct)`.
  6. **Order and map (R5).** Sort by `StartsAt`, then by `ClassName` with `StringComparer.Ordinal`. Map to `List<ClassSessionsItem>` with `IMapper`.
  7. **Output (R5, R7).** Append `ChatToolOutput(new ChatBlock<ClassSessionsItem>(ChatBlockKind.ClassSessions, items), sentence)` to the run, and return the sentence. The middleware never sends it to the model. Each invocation appends exactly one output, on every path, so `ChatService`'s count check (calls = outputs) still holds.

  The sentence follows the table in the spec's Business Rules:
  * The day form is used when `from_day == to_day`.
  * `{class}` is the stored name from `GymClassSummary`.
  * Dates are `ddd d MMM` with `CultureInfo.InvariantCulture`; the "to" date is `today + to_day`.

  Failures follow `ListMyBookingsTool`: any exception other than a `ChatToolException` is wrapped in a `ChatToolException`, except an `OperationCanceledException` caused by the caller's token (R10). Binding `class_name` from an object fails inside `AIFunction.InvokeAsync`, and the invoker in `BusinessLogicServiceCollectionExtensions` already wraps that failure (R10).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ClassSessionsItem.cs`: add. One `ClassSessions` item, with no ids (R5).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatBlockKind.cs`: change. Add `ClassSessions` (R5).
* `src/ChatApi/ChatApi.BusinessLogic/Mapping/BusinessLogicMappingRegister.cs`: change. Declare `MemberClassSession` → `ClassSessionsItem`. The fields are taken from `Session` (`ClassName`, `StartsAt`, `EndsAt`, `Room`, `TrainerName`, `Capacity`, `FreePlaces`), and `IsFull = Session.FreePlaces == 0` (R5, R6). The ids are not copied.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs`: change, system prompt only. It becomes the R11 text under Key Types, byte-for-byte the same on every request. The class doc comment no longer says that only bookings can be listed. Nothing else changes (R9, R11, R12).
* `src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs`: change. Register `services.AddScoped<IChatTool, FindClassesTool>()` after `ListMyBookingsTool`, so the tool order and the prompt prefix stay stable (R1). The pipeline and `InvokeChatToolAsync` are unchanged.
* `Bookings/`, `ChatToolSet`, `ChatToolRun`, `ListMyBookingsTool`: unchanged.

### DataAccess

* `src/ChatApi/ChatApi.DataAccess/Repositories/IGymClassRepository.cs`: add. `IGymClassRepository : IRepository<GymClass>` with no extra methods. Its doc comment says that `GetAllAsync` loads no navigations (R4).
* `src/ChatApi/ChatApi.DataAccess/Repositories/GymClassRepository.cs`: add. `sealed`, derives from `BaseRepository<GymClass>`.
* `src/ChatApi/ChatApi.DataAccess/DataAccessServiceCollectionExtensions.cs`: change. Register `IGymClassRepository` as scoped in `ConfigureDataAccess`.
* `IClassSessionRepository.SearchBookableAsync`: unchanged. It already loads `GymClass`, `Trainer` and the live `Bookings` with their `MemberId`.

## Key Types and Signatures

```csharp
namespace ChatApi.DataAccess.Repositories;

/// Gym classes (Spin, Yoga, …). GetAllAsync loads no navigations.
public interface IGymClassRepository : IRepository<GymClass>;

public sealed class GymClassRepository(GymDbContext dbContext) : BaseRepository<GymClass>(dbContext), IGymClassRepository;

namespace ChatApi.BusinessLogic.ClassSessions;

public interface IClassSessionService
{
    Task<IReadOnlyList<ClassSessionSummary>> SearchAsync(ClassSessionSearchCriteria criteria, CancellationToken ct = default); // unchanged

    /// The class whose name equals name, ignoring case (ordinal); null if none. The caller trims the name (R4).
    Task<GymClassSummary?> FindClassByNameAsync(string name, CancellationToken ct = default);

    /// Sessions that are not cancelled and start in the criteria's window, ordered by start, each with whether
    /// memberId holds a live booking for it (R6).
    Task<IReadOnlyList<MemberClassSession>> FindForMemberAsync(int memberId, ClassSessionSearchCriteria criteria,
        CancellationToken ct = default);
}

public sealed class ClassSessionService(IClassSessionRepository classSessions, IGymClassRepository gymClasses, IMapper mapper)
    : IClassSessionService;

namespace ChatApi.BusinessLogic.ClassSessions.Models;

public sealed record GymClassSummary(int GymClassId, string Name);

/// A session and whether the given member holds a live booking for it.
public sealed record MemberClassSession(ClassSessionSummary Session, bool BookedByMe);

namespace ChatApi.BusinessLogic.Chat.ChatTools;

public sealed class FindClassesTool(IClassSessionService classSessions, IMapper mapper) : IChatTool;

namespace ChatApi.BusinessLogic.Chat.Models;

public enum ChatBlockKind
{
    MemberBookings,
    /// Class sessions found by find_classes; the items are ClassSessionsItems (R5).
    ClassSessions,
}

/// One item of a ClassSessions block. No ids (R5, ADR 0008). Times are UTC.
public sealed record ClassSessionsItem(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    int Capacity,
    int FreePlaces,
    bool IsFull,
    bool BookedByMe);

namespace ChatApi.Web.Models;

public sealed record ClassSessionsItemResponse(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    int Capacity,
    int FreePlaces,
    bool IsFull,
    bool BookedByMe);
```

System prompt (R11), exact text:

```text
You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers, bookings and
memberships in a friendly and concise way.
You can show the member their own bookings with the list_my_bookings tool: use scope "upcoming" for future
bookings, "past" for earlier or attended classes, and "all" for both.
You can show the classes on offer with the find_classes tool. Use class_name only when the member names a class.
Leave out from_day and to_day unless the member names a relative period such as today, tomorrow or next week.
Days count from today: tomorrow is from_day 1 and to_day 1, next week is from_day 7 and to_day 13. When the member
names a weekday, leave the days out.
You cannot book a class or cancel a booking. When asked to, say so plainly and do not pretend that you did it.
```

Tool schema sent to the model (R1, R12):

```json
{
  "name": "find_classes",
  "description": "Lists the gym's class sessions with their free places. Default range: today and the next 6 days.",
  "parameters": {
    "type": "object",
    "properties": {
      "class_name": {
        "type": "string",
        "description": "A class name, for example Yoga. Leave out for all classes."
      },
      "from_day": {
        "type": "integer",
        "description": "First day, counted from today: 0 is today, 1 is tomorrow. Default 0."
      },
      "to_day": {
        "type": "integer",
        "description": "Last day, inclusive, counted from today. Default from_day + 6."
      }
    }
  }
}
```

R10 detail, unchanged: "The assistant could not complete the request. Try again later."

## Data and Migrations

No schema change. There is no migration and no seed-data change. `GymClass.Name` already has a unique index. The match is done in memory, so no collation changes.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| Reading the classes or the sessions throws (for example a database error) | The tool wraps the exception in `ChatToolException`, the middleware rethrows it, and `ChatService` returns `ChatResult.ToolFailed`. No later call of the batch runs | 503 `ProblemDetails`, R10 detail, no id or exception text (R10) |
| `class_name` cannot be bound (an object, an array, a number) | Binding fails inside `AIFunction.InvokeAsync`. The invoker wraps it in `ChatToolException`, and the result is `ToolFailed` | 503, R10 detail (R10) |
| The model calls an unknown tool (`book_class`) | `TerminateOnUnknownCalls` ends the loop, and the call has no output, so the result is `ToolFailed` | 503, R10 detail (R10) |
| `from_day` or `to_day` is not an integer, is empty, or cannot be represented | Treated as missing; no error | 200 (R2) |
| `class_name` matches no class | A block with `items: []` and "There is no class called {name}." | 200 (R4, R7) |
| `to_day < from_day` | A block with `items: []` and the "in that range" sentence; no query | 200 (R2, R7) |
| No session matches | A block with `items: []` and the "no" sentence for the range | 200 (R5, R7) |
| The model call fails | `ModelUnavailable`, unchanged | 503, today's detail |
| The caller cancels the request | `OperationCanceledException` is rethrown, as today | n/a |
| `X-Member-Id` or the body is invalid | Unchanged | 401 or 400 |

## Test Plan

All tests are manual, as in chat-list-my-bookings. There are two kinds:
* **Real model:** requests in `ChatApi_post_chat_message.http` against the seeded database, with Ollama running `qwen3:8b`. The calls the model made are checked in the log (`Logging__LogLevel__Microsoft.Extensions.AI=Trace`, "Invoking find_classes").
* **Scripted:** a scripted model answer ("the model answers with …" in the spec) that the real model cannot be made to produce is run with a throwaway program. The program is not committed. It runs the real `ConfigureBusinessLogic` and `ConfigureDataAccess` against a copy of the seeded database and a fake OpenAI-compatible server that returns the scripted tool calls and counts its requests.

Expected items are checked against `GET /class-sessions?from=&to=` and `GET /members/{memberId}/bookings` for the same window.

* Default range (R1, R2, R3, R5, R7): real model, member 1, "What classes are on this week?". 200; one `ClassSessions` block equal to `GET /class-sessions` from now to 00:00 UTC of today + 7; the "from {today} to {today + 6}" sentence; `proposedAction: null`.
* One class (R4, R7): real model, "Any yoga this week?". Every item is Yoga, the items equal the class-sessions request filtered to Yoga, and the class sentence is used.
* Case and spaces (R4, R7): scripted, `class_name` "yoga" and "  YOGA ". The block equals the one for "Yoga", and the sentence says "Yoga".
* Partial name and unknown class (R4, R7): scripted "Strength", and real or scripted "Zumba". 200, `items: []`, and "There is no class called Strength." / "There is no class called Zumba.".
* Empty class name (R4): scripted `""` and `"   "`. The block and sentence equal those of `find_classes()`.
* Tomorrow only (R2, R3, R7): real model, "What's on tomorrow?". The items are the sessions on tomorrow's UTC date, with the "on {day}" sentence.
* Next week (R2, R7): real model, "What's on next week?". The items run from today + 7 to today + 14 (exclusive), with the matching sentence.
* Only `from_day` (R2): scripted `from_day: 3`. The range is today + 3 to today + 9, and the sentence names both dates.
* Negative `from_day` (R2, R3): scripted `from_day: -3, to_day: 2`. The range is today to today + 2, there is no `startsAt` before now, and the sentence matches.
* Values that are not integers (R2): scripted `"abc"`, `2.5`, `""`/`""` and `99999999`. Each gives the same block and sentence as `find_classes()`. Also scripted: `"3"` and `3.0` act as 3 (the reading in Risks).
* Range over 31 days (R2, R7): scripted `0, 60`. The range is cut to today + 30, and the sentence names those dates.
* Reversed range (R2, R7): scripted `5, 2` with and without "Yoga". `items: []`, with "There are no classes in that range." / "There are no Yoga classes in that range.". Scripted unknown class with a reversed range gives the unknown-class sentence.
* Excluded sessions (R3): real or scripted `0, 13`. The seeded cancelled Yoga session is not listed, and no `startsAt` is before now.
* Full session (R6): scripted `"Strength Fundamentals", 0, 13`. The seeded full session has `capacity` 8, `freePlaces` 0 and `isFull: true`. The other items have `isFull: false`, and their `freePlaces` equals the class-sessions response.
* Booked by me (R6): scripted `0, 13` for member 1 and for a member without a live booking on the same session; find the session in the bookings `.http` file. `bookedByMe` is true for member 1 and false for the other member. A session for which member 1 holds only a cancelled booking (find one, or cancel one in a copy of the database) has `bookedByMe: false`.
* Singular sentence (R7): pick a class and a one-day range with exactly one session from the class-sessions request. The response uses "There is 1 {class} class on {day}.".
* No sessions (R5, R7): scripted `100, 106`. `blocks` is `[{ "kind": "ClassSessions", "items": [] }]`, and the sentence names today + 100 and today + 106.
* Item fields and no ids (R5): the default-range body has exactly the nine fields, UTC times, and order by `startsAt`, then `className`. It has no `classSessionId`, `gymClassId`, `bookingId` or `memberId`.
* New booking shown at once (R8): run `find_classes(0, 13)` for members 1 and 2, `POST /members/2/bookings` a session S, then run again. S has one fewer free place for both members, `bookedByMe` is true for member 2, and member 1 is unchanged.
* Bookings and classes in one message (R9): real model, "Show my bookings and this week's classes", or scripted when the model does not make both calls. A `MemberBookings` block, then a `ClassSessions` block, and two sentences, one per line.
* Two `find_classes` calls (R9): scripted Yoga and Pilates with the text "Let me check.". Two blocks in order, two sentences, no "Let me check.", and one model request.
* Tool failure (R10): scripted `find_classes()` with the database file made unreadable, or a `IClassSessionService` that throws in the scripted program. 503, R10 detail, no exception text.
* Unknown tool and unbindable argument (R10): scripted `book_class` and `class_name: { "name": "Yoga" }`. 503, R10 detail, one model request each.
* The member id does not reach the model (R1, R12): `Trace` log, member 7, "What classes are on this week?". No logged message names member 7. The scripted program prints `find_classes`'s `JsonSchema`, which has only `class_name`, `from_day` and `to_day`.
* Real model picks the tool (R1, R2, R11): send by hand, member 1, each in a new conversation, the seven messages of the spec's last criterion. Each returns the expected blocks, and "Book me a yoga class" returns a plain refusal.
* Regression: the existing chat requests (`list_my_bookings`, "Hello", history, 400, 401 and 503) behave as before, and `GET /class-sessions` returns the same results as before.

## Tasks

- [x] Add `Repositories/IGymClassRepository.cs` and `Repositories/GymClassRepository.cs` in `ChatApi.DataAccess`, and register the repository as scoped in `DataAccessServiceCollectionExtensions.cs`. Build. (R4)
- [x] Add `ClassSessions/Models/GymClassSummary.cs` and `ClassSessions/Models/MemberClassSession.cs`. Add `FindClassByNameAsync` and `FindForMemberAsync` to `IClassSessionService.cs` and `ClassSessionService.cs`. Build. (R3, R4, R6)
- [x] Add `Chat/Models/ClassSessionsItem.cs` and `ChatBlockKind.ClassSessions`, and declare `MemberClassSession` → `ClassSessionsItem` (with `IsFull`) in `Mapping/BusinessLogicMappingRegister.cs`. Build. (R5, R6)
- [x] Add `Chat/ChatTools/FindClassesTool.cs`: the schema override, the argument parsing, the range rules, the unknown-class and reversed-range short cuts, the query, the order, the mapping, the sentences and the failure wrapping. Register it after `ListMyBookingsTool` in `BusinessLogicServiceCollectionExtensions.cs`. Build. (R1, R2, R3, R4, R5, R7, R10, R12)
- [x] Replace the system prompt and the class doc comment in `Chat/ChatService.cs`. Build, start the app, and send "What classes are on this week?" for member 1. (R11)
  - Deviation: the class doc comment did not say that only bookings can be listed, so it is unchanged; only the system prompt changed.
  - Deviation: the app run moved to the Test Plan run, because a `ClassSessions` reply cannot be mapped in Web until the next task adds the `MapBlock` arm.
- [x] Add `Models/ClassSessionsItemResponse.cs`, the `[JsonDerivedType]` on `Models/ChatBlockResponse.cs`, and the item pair and `MapBlock` arm in `Mapping/WebMappingRegister.cs`. Build, start the app (`config.Compile()` runs), and check that a classes reply has the nine fields and no ids. (R5)
- [x] Update `sample-requests/ChatApi_post_chat_message.http`: one request for each Test Plan entry that can be sent by hand, and the header comment. (R1–R12)
- [x] Build the solution: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
- [x] Schema check: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no migration is added.
- [x] Review checks from the ADR Confirmation sections:
  - ADR-0009:
    - The middleware and the reasoning default are still configured only in the `IChatClient` registration.
    - `FindClassesTool` never sets `Terminate`, and concurrent invocation is still off.
    - The tool is built per request from the scoped tool set and calls `IClassSessionService`, not repositories or `GymDbContext`. Its schema and arguments have no member id.
    - Blocks and sentences come from the tool output, never from model text.
    - A tool error maps to `ToolFailed`.
  - ADR-0008: the block comes from BusinessLogic results; no item, text or proposed action has an id; the controller maps through `IMapper`.
  - ADR-0007: BusinessLogic uses no `HttpContext`, headers or claims, and no tool schema or model message contains the member id.
  - ADR-0006: `ClassSessionService` reaches data only through `IClassSessionRepository` and `IGymClassRepository`; the new repository derives from `BaseRepository<T>` and is registered in `ConfigureDataAccess`.
  - ADR-0005: no provider type outside the `IChatClient` registration; `ChatModelOptions` is still validated on start.
  - ADR-0003: `FindForMemberAsync` takes the member id as a parameter and uses no ASP.NET Core types; `SearchAsync` and `GET /class-sessions` are unchanged.
  - ADR-0002, ADR-0004: Web uses no DataAccess or Microsoft.Extensions.AI types; mapping uses the injected config, with no static `Adapt` or `GlobalSettings`, and no Mapster inside EF queries.
- [x] Run the whole Test Plan, and note each criterion that was checked only by the scripted program or by review.
  - Deviation: only the real-model checks were run, by the user's choice. The scripted criteria were not run and are checked only by code review: case and spaces, partial name, empty name, values that are not integers, the range over 31 days, the reversed range, no sessions (100–106), two `find_classes` calls, tool failure, unknown tool and unbindable argument, and the printed schema. The 503 regression with the model host stopped was not run. "Booked by me" for a session with only a cancelled booking was checked with member 4 (Boxing), because member 1 holds no cancelled booking.
  - Deviation: R11 is partly unmet. For "Is there yoga on Thursday?", `qwen3:8b` sent `from_day: 3, to_day: 7` without `class_name` in two runs, instead of leaving the days out and keeping Yoga. The user accepted this as a known model limitation, and the prompt is unchanged. The other six R11 messages returned the expected blocks.
- [x] Update the docs:
  - `docs/architecture/overview.md`:
    - Purpose and Scope: the model can also find classes.
    - Known Gaps: the chat cannot book a class or cancel a booking; no gym time zone; no class-session cache.
  - `docs/architecture/c4-components.md`:
    - Add the `FindClassesTool` component and the `GymClassRepository` component.
    - Add the relationships `ChatToolSet` → `FindClassesTool`, chat client pipeline → `FindClassesTool`, `FindClassesTool` → `ClassSessionService` and `ClassSessionService` → `GymClassRepository`.
    - Update the `ClassSessionService` element (class lookup, sessions for a member) and the `ConfigureBusinessLogic` / `ConfigureDataAccess` notes.
  - `docs/architecture/glossary.md`: add "free places", "full" and "booked by me" only if they are missing.
  - `docs/features/chat-list-my-bookings/spec.md`: its R10 ("cannot find classes") changes, as this spec's Related section says. Run `/spec chat-list-my-bookings` for that change; do not edit it by hand.
  - This spec: no change unless the behaviour differs. Add the readings in Risks to it with `/spec` if the user wants them in the spec.
  - CLAUDE.md: no change expected; apply the three-part test.
  - Deviation: the `chat-list-my-bookings` R10 change is left to `/spec chat-list-my-bookings`, run by the user. The optional readings in Risks were not added to this spec. The overview also got a Known Gaps entry for the R11 weekday miss.

## Risks and Alternatives

* Reading of the spec (R2): the string `"3"` and the number `3.0` count as the integer 3. The spec only says that "a value that is not an integer" is missing. Chosen to forgive models that quote numbers. Add it to the spec with `/spec` if it should be part of the contract.
* Reading of the spec (R2): a day value counts as representable only when today + value + 31 days is a valid date. Otherwise `to_day` or the day after it could overflow `DateTime` for a huge `from_day` (about 2.9 million days). Values in that last 31-day band are treated as missing.
* Risk: `FreePlaces` keeps the existing `Math.Max(0, capacity − live bookings)` rule of `ClassSessionSummary`. If a session were ever overbooked, `freePlaces` shows 0 instead of a negative number, and `isFull` is true. R6 does not cover overbooking.
* Risk: the range rules, the item order and the sentences live in the chat tool, not in `ClassSessionService`, like the scope rules of `list_my_bookings`. A later REST route with day offsets must move them into the service, not copy them.
* Risk: there is still no test project, so the scripted criteria run in a throwaway program that is not committed. They are not repeated automatically after a Microsoft.Extensions.AI upgrade (ADR-0009 asks for tests once a test project exists).
* Risk: `qwen3:8b` may pick wrong day offsets, a class name for a non-class word, or text instead of the tool. The R11 real-model check detects it. The fix is the prompt or the tool wording, not the code; a wording change is noted as a deviation.
* Risk: the class names are not in the prompt or the schema, so the model may send a name that is close but wrong ("Strength" for "Strength Fundamentals"), which gives the unknown-class sentence. This is what R4 requires.
* Risk: `FindClassByNameAsync` loads every class on each call. This is fine for the six seeded classes, but would need a database-side match for many classes.
* Rejected: a shared class-session cache (`HybridCache` with a tag removed on every booking), the spec's ADR candidate. It adds a package and a cache-invalidation rule that would need an ADR, and reading SQLite on each run already meets R8. Revisit with an ADR if reads get slow.
* Rejected: building `bookedByMe` in the tool from `SearchAsync` plus `IBookingService.GetMemberBookingsAsync`. It makes two queries and puts a join in the tool, while the live bookings with their `MemberId` are already loaded by `SearchBookableAsync`.
* Rejected: adding `BookedByMe` to `ClassSessionSummary` with an optional member id in the criteria. It would change the REST search model, and `ClassSessionResponse` maps from it.
* Rejected: matching the class name in SQLite (`COLLATE NOCASE`). SQLite folds only ASCII letters, and the in-memory match over six rows is exact and simple.
* Rejected: integer parameters (`int? from_day`). Binding `"abc"` or `2.5` would fail and give a 503, which breaks R2.
* Rejected: listing the class names in the prompt or the schema. They would drift from the data, and the prompt must stay byte-for-byte stable.

## Related

* Spec: [spec.md](spec.md)
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess layering.
* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): the class-session search; services take the member id as a parameter; the API speaks UTC.
* [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md): mapping through `IMapper` and the layers' registers.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the model call and client-sent history.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): the new `IGymClassRepository`; registration in `ConfigureDataAccess`.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller in `ChatRequestContext`, never in a tool schema or model message.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): `blocks`, `proposedAction` and the no-internal-ids rule.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): tool calling that stops after one batch, the scoped tool set and tool failures.
* [Technical design: chat-list-my-bookings](../chat-list-my-bookings/tech-design.md): the tool mechanism, `IChatTool`, the invoker and the typed blocks this design reuses.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of `find_classes` and of the cache that was not chosen.
