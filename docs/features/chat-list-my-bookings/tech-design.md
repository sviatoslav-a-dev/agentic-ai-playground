---
status: implemented
date: 2026-12-08
spec: spec.md
adrs: [ADR-0002, ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0007, ADR-0008, ADR-0009]
---

# Technical design: Chat: list my bookings

## Approach

Tool calling follows [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md). The singleton `IChatClient` pipeline in `ConfigureBusinessLogic` gains the function-invocation middleware:
* Its `FunctionInvoker` sets `Terminate` after the last call of the batch, so every call runs and the model is called once (R6, R7).
* Calls run one after another.
* The first tool exception is rethrown instead of being sent to the model (R9).

The same registration turns the model's reasoning off by default. A new scoped BusinessLogic tool set, `IChatToolSet`, builds a `ChatToolRun` for each request. The run is bound to the request's `ChatRequestContext` and holds the `list_my_bookings` tool and an ordered list of outputs. The tool parses `scope`, reads the caller's bookings through the existing `IBookingService.GetMemberBookingsAsync` with a filter built from the scope (R2, R3), and appends a `MemberBookings` block and its R5 sentence to the run (R4, R5). `ChatService` passes the run's tools in `ChatOptions.Tools`. After the single model call, it builds the reply from the run's outputs in call order and drops the model's text. When no tool ran, the reply is the model's text, as today (R6, R8). Unexpected tool failures arrive as a `ChatToolException` and become a new `ToolFailed` outcome, which the controller already maps to 503 through `Reason` (R9). The member id never leaves the run: the tool schema has only `scope`, and the messages never contain the context (R1, R11, [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md)). Web adds a response record for the block items and maps them by runtime type ([ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md), [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md)). DataAccess and the schema are unchanged.

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Models/MemberBookingsItemResponse.cs`: add. A response record for one `MemberBookings` item with the fields `className`, `startsAt`, `endsAt`, `room`, `trainerName` and `status`, and no ids. `Status` uses the BusinessLogic `BookingStatus`, as `MemberBookingResponse` does, and is serialized as a string (R4).
* `src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs`: change.
  * Declare `MemberBookingsItem` → `MemberBookingsItemResponse`.
  * Replace the plain `ChatBlock` → `ChatBlockResponse` declaration with a rule that maps each item by its runtime type through a known-type table. The table has one entry, `MemberBookingsItem` → `MemberBookingsItemResponse`. An item of an unknown type throws `InvalidOperationException`.
  * The rule uses the injected `TypeAdapterConfig` (for example through `MapContext.Current` under `ServiceMapper`), never static `Adapt` or `GlobalSettings` (R4).
* `src/ChatApi/ChatApi.Web/Controllers/ChatController.cs`: change, doc comment only. The existing "not succeeded → 503 `ProblemDetails` with `result.Reason`" mapping already covers `ToolFailed`. The comment says that the 503 covers an unavailable model and a failed tool (R8, R9).
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http`: change. Add one request per acceptance criterion that can be sent by hand (see Test Plan). Update the header comment: the chat can now list bookings, and how to read the `Trace` log for the call count and the schema.

### BusinessLogic

* `src/ChatApi/ChatApi.BusinessLogic/Chat/IChatToolSet.cs`: add. Creates the tools for one request, bound to its caller (R1, R11, ADR-0009).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatToolSet.cs`: add. Scoped. It depends on `IBookingService` and `IMapper`, and builds `list_my_bookings` with `AIFunctionFactory`.
  * Name `list_my_bookings`, description "Lists the calling member's own bookings.", one parameter `string? scope = null`.
  * The schema of `scope` is a string with `"enum": ["upcoming", "past", "all"]` and a description naming the default. The enum is added through `AIFunctionFactoryOptions.JsonSchemaCreateOptions` or an equivalent schema hook. Binding stays a plain string, so `""`, `"future"` and a missing value reach the code (R1, R2).
  * The scope is matched exactly. Anything other than `upcoming`, `past` or `all` means `upcoming` (R2).
  * "Now" is `DateTime.UtcNow` when the tool runs. The tool builds a `MemberBookingsFilter` with `Statuses = [Booked, Attended, NoShow]` and these bounds:
    * `upcoming`: `StartDate = now + 1 tick`
    * `past`: `EndDate = now + 1 tick`
    * `all`: no bounds

    The repository's start bound is inclusive and its end bound exclusive, so this selects start > now for `upcoming` and start ≤ now for `past` (R2).
  * It calls `IBookingService.GetMemberBookingsAsync(context.MemberId, filter, ct)`, which orders the bookings by start ascending. For `past` the tool reverses the list (R3).
  * It maps the bookings to `MemberBookingsItem` with `IMapper` and appends a `ChatToolOutput` to the run. The output holds a `ChatBlock(ChatBlockKinds.MemberBookings, items)` (with `items: []` when nothing matches) and the R5 sentence for that scope and count. The tool returns the sentence to the middleware, but the middleware never sends it to the model (R4, R5, R6).
  * Failures:
    * A `NotFound` outcome becomes a `ChatToolException`.
    * Any other exception is wrapped in a `ChatToolException`, with the original as the inner exception.
    * An `OperationCanceledException` caused by the caller's token is rethrown unchanged (R9).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs`: change.
  * It depends on `IChatClient`, `IChatToolSet` and its logger (ADR-0009).
  * It creates a run with `toolSet.CreateRun(context)` and calls `GetResponseAsync` once with `ChatOptions { Tools = run.Tools }` (R7).
  * The system prompt is replaced by the R10 text under Key Types. It stays byte-for-byte the same on every request (R10).
  * Results:
    * A `ChatToolException` returns `ChatResult.ToolFailed` with the R9 detail and is logged at Error level with its exception.
    * Any other exception returns `ModelUnavailable` as today, and caller cancellation is rethrown as today.
    * If the response holds a `FunctionCallContent` for which the run has no output (an unknown tool, which ends the loop because `TerminateOnUnknownCalls` is on), the result is `ToolFailed` and is logged.
    * If the run has outputs, the reply holds their blocks in call order and their sentences joined with `\n`, and the model's text is dropped (R6).
    * Otherwise the reply holds the model's text, `[]` and `null` (R8). `ProposedAction` is always `null` (R4).
  * The context is still never put into the messages (R11).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatToolRun.cs`: add. The tools and the ordered outputs of one request's run.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatToolOutput.cs`: add. One tool call's block and sentence.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatToolException.cs`: add. An unexpected tool failure (R9).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/MemberBookingsItem.cs`: add. One `MemberBookings` item, with no ids (R4).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatBlockKinds.cs`: add. The constant `MemberBookings` (R4).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatOutcome.cs`: change. Add `ToolFailed` (R9).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatResult.cs`: change. Add `ToolFailed(string reason)` (R9).
* `src/ChatApi/ChatApi.BusinessLogic/Mapping/BusinessLogicMappingRegister.cs`: change. Declare `MemberBooking` → `MemberBookingsItem`. The members match by name, and the ids are not copied (R4).
* `src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs`: change.
  * Register `IChatToolSet` as scoped.
  * In `AddChatModel`, the pipeline from outermost to innermost is:
    1. `UseFunctionInvocation`:
       * `FunctionInvoker` invokes the function and sets `Terminate` when `FunctionCallIndex == FunctionCount - 1`.
       * `AllowConcurrentInvocation = false`.
       * `MaximumConsecutiveErrorsPerRequest = 0`, so the first tool exception is rethrown.
       * `TerminateOnUnknownCalls = true`.
    2. `ConfigureOptions`, which sets `Reasoning.Effort = ReasoningEffort.None` when the caller set no reasoning.
    3. `UseLogging`, so each real model request, with its tool schema, is logged.

    No tool sets `Terminate` itself (R6, R7, R9, ADR-0009).
* `Bookings/` (`IBookingService`, `BookingService`, the models): unchanged.

### DataAccess

DataAccess: unchanged. `IBookingRepository.GetForMemberAsync` already takes the statuses and the start bounds, and loads `ClassSession.GymClass` and `ClassSession.Trainer`.

## Key Types and Signatures

```csharp
namespace ChatApi.BusinessLogic.Chat;

/// Creates the chat tools for one request, bound to its caller (ADR-0009). Scoped.
public interface IChatToolSet
{
    ChatToolRun CreateRun(ChatRequestContext context);
}

public sealed class ChatToolSet(IBookingService bookings, IMapper mapper) : IChatToolSet;

public sealed class ChatService(IChatClient chatClient, IChatToolSet toolSet, ILogger<ChatService> logger) : IChatService;
// IChatService.SendMessageAsync is unchanged.

// System prompt (R10), exact text:
// You are the assistant of a fitness gym. You answer gym members' questions about classes, trainers, bookings and
// memberships in a friendly and concise way.
// You can show the member their own bookings with the list_my_bookings tool: use scope "upcoming" for future
// bookings, "past" for earlier or attended classes, and "all" for both.
// You cannot find classes, book a class or cancel a booking. When asked to, say so plainly and do not pretend that
// you did it.

// R9 detail, exact text: "The assistant could not complete the request. Try again later."

namespace ChatApi.BusinessLogic.Chat.Models;

/// The tools of one request and the outputs of the calls that ran, in call order.
public sealed class ChatToolRun
{
    public IReadOnlyList<AITool> Tools { get; }
    public IReadOnlyList<ChatToolOutput> Outputs { get; }
}

/// One tool call's data block and the sentence the server wrote for it (R4, R5).
public sealed record ChatToolOutput(ChatBlock Block, string Sentence);

/// An unexpected failure inside a chat tool (R9). Never sent to the model or the client.
public sealed class ChatToolException(string message, Exception? innerException = null) : Exception(message, innerException);

/// One item of a MemberBookings block. No ids (R4). Times are UTC.
public sealed record MemberBookingsItem(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    BookingStatus Status);

public static class ChatBlockKinds
{
    public const string MemberBookings = "MemberBookings";
}

public enum ChatOutcome
{
    Success,
    ModelUnavailable,
    /// A tool failed unexpectedly, or the model called a tool that does not exist (R9).
    ToolFailed,
}

public sealed record ChatResult(ChatOutcome Outcome, ChatReply? Reply, string? Reason)
{
    public static ChatResult ToolFailed(string reason);
}

namespace ChatApi.Web.Models;

public sealed record MemberBookingsItemResponse(
    string ClassName,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Room,
    string TrainerName,
    BookingStatus Status);
```

Tool schema sent to the model (R1, R11):

```json
{
  "name": "list_my_bookings",
  "description": "Lists the calling member's own bookings.",
  "parameters": {
    "type": "object",
    "properties": {
      "scope": {
        "type": "string",
        "enum": ["upcoming", "past", "all"],
        "description": "Which bookings: upcoming (default), past or all."
      }
    }
  }
}
```

## Data and Migrations

No schema change. No migration, and no seed-data change.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| The model call fails (host down, timeout, error response) | `ChatResult.ModelUnavailable`, unchanged | 503 `ProblemDetails`, today's detail (R8) |
| Reading the bookings throws (for example a database error) | The tool wraps the exception in `ChatToolException`, the middleware rethrows it, and `ChatService` returns `ChatResult.ToolFailed`; no later call of the batch runs | 503 `ProblemDetails`, R9 detail, no id or exception text (R9) |
| The member no longer exists when the tool runs | `GetMemberBookingsAsync` returns `NotFound`, the tool throws `ChatToolException`, and the result is `ToolFailed` | 503, R9 detail (R9) |
| The model calls an unknown tool | `TerminateOnUnknownCalls` ends the loop, the call has no output, and the result is `ToolFailed` | 503, R9 detail (spec gap, see Risks) |
| The model sends an argument that cannot be bound (for example `scope` as a number) | Binding runs inside the invoker, which wraps the exception in a `ChatToolException` (see the Deviation in Tasks). The middleware rethrows it because `MaximumConsecutiveErrorsPerRequest` is 0, and `ChatService` returns `ChatResult.ToolFailed` | 503, R9 detail (spec gap) |
| `scope` is missing, empty or unknown | Treated as `upcoming` | 200 (R2) |
| No booking matches | A `MemberBookings` block with `items: []` and the "no" sentence | 200 (R4, R5) |
| The caller cancels the request | `OperationCanceledException` is rethrown, as today | n/a |
| A block item has a type the Web table does not know | `InvalidOperationException` from the mapping rule; a programming error | 500 |
| `X-Member-Id` or body invalid | Unchanged | 401 or 400 |

## Test Plan

All tests are manual: requests in `ChatApi_post_chat_message.http` against the seeded database, with Ollama running `qwen3:8b`. There is no test project, so "the model answers with …" in the spec is produced by phrasing the message so that the real model makes that call. The tool calls the model made are checked in the log (`Logging__LogLevel__Microsoft.Extensions.AI=Trace`). Expected items are checked against `GET /members/{memberId}/bookings` for the same member.

* Upcoming bookings (R1, R2, R4, R5): member 1, "What are my bookings?". 200, one `MemberBookings` block whose items equal member 1's non-cancelled bookings with start after now, the matching upcoming sentence, and `proposedAction: null`.
* Past bookings (R2, R4, R5): member 1, "Which classes did I attend?". The items are the non-cancelled bookings with start at or before now, and the sentence uses the `past` template.
* All bookings (R2, R4, R5): member 1, "Show all my bookings". The items are every non-cancelled booking, and the sentence uses the `all` template.
* Cancelled bookings are not listed (R2): find a member with a cancelled booking through the REST request with `status=Cancelled`, then send "Show all my bookings" for that member. No item has that class and start, and no item has `status` `Cancelled`.
* Session in progress counts as past (R2): only if a seeded session of member 1 is running when the request is sent. Then it is in the `past` block and not in the `upcoming` block. Otherwise it is checked by code review: the bounds are `now + 1 tick` on both sides (see Risks).
* Order of the items (R3): in the three requests above, the `upcoming` and `all` items are ascending by `startsAt`, and the `past` items descending.
* No bookings (R4, R5): member 12, "What are my bookings?". 200, `blocks` is `[{ "kind": "MemberBookings", "items": [] }]`, and `response` is "You have no upcoming bookings.".
* Singular sentence (R5): a member with exactly one booking in a scope, found through the REST request. The response uses the singular form.
* Missing, empty or unknown scope (R2): the log shows which `scope` the model sent. When it sent none, `""` or another value, the block and sentence equal the `upcoming` ones. Code review checks the exact-match fallback.
* Item fields and no ids (R4): the bodies of the "All bookings" request have exactly the six fields, UTC times, statuses from `Booked`, `Attended` and `NoShow`, and no `bookingId`, `classSessionId` or `memberId`.
* Two calls in one model response (R6): member 1, "Show my upcoming and my past bookings". When the log shows two calls in one response: two blocks in call order, and two sentences in call order, one per line.
* Identical calls (R6): cannot be forced with the real model. Checked by code review: one output per invocation, no de-duplication (see Risks).
* Model text beside a tool call is dropped (R6): when the log shows text beside a tool call, `response` holds only the sentences. Otherwise checked by code review (see Risks).
* One model call per message (R7): for a booking request and for "Hello", the log shows exactly one model request for each message.
* No tool call (R8): member 1, "Hello". 200, a model reply, `blocks: []`, `proposedAction: null`.
* Model failure (R8): Ollama stopped, member 1, "What are my bookings?". 503 with today's `ProblemDetails`.
* Tool failure (R9): cannot be forced without changing code. Checked by code review of the `ChatToolException` path and the logged result (see Risks).
* The member id does not reach the model (R1, R11): `Trace` logging, member 7, "What are my bookings?". The logged request has a `list_my_bookings` schema with only `scope` and no message naming member 7.
* Real model picks the tool (R1, R2, R8, R10): with member 1, each in a new conversation:
  * "What are my bookings?", "Which classes did I attend?" and "Show all my bookings" each return one block with the matching sentence.
  * "Hello" returns a reply with `blocks: []`.
  * "Book me a yoga class" returns a reply that plainly says the assistant cannot book.
* Regression: the existing chat requests (history, 400, 401 and 503 cases) behave as before, and the response of a no-tool message has the same shape.

## Tasks

- [x] Add `Chat/Models/MemberBookingsItem.cs`, `Chat/Models/ChatBlockKinds.cs` and `Chat/Models/ChatToolOutput.cs`, and declare `MemberBooking` → `MemberBookingsItem` in `Mapping/BusinessLogicMappingRegister.cs`. Build. (R4)
- [x] Add `Chat/Models/ChatToolException.cs`, add `ToolFailed` to `Chat/Models/ChatOutcome.cs`, and add `ChatResult.ToolFailed` to `Chat/Models/ChatResult.cs`. Build. (R9)
  - Deviation (review after implementation): `ChatToolException` lives in `ChatApi.BusinessLogic/Exceptions/` (namespace `ChatApi.BusinessLogic.Exceptions`), not in `Chat/Models/`. Requested by the user.
- [x] Add `Chat/Models/ChatToolRun.cs`, `Chat/IChatToolSet.cs` and `Chat/ChatToolSet.cs` with `list_my_bookings`: scope parsing, filter bounds, `past` reversal, mapping, sentences, failure wrapping and the schema enum. Register `IChatToolSet` as scoped in `BusinessLogicServiceCollectionExtensions.cs`. Build. (R1, R2, R3, R4, R5, R9, R11)
  - Deviation: the `scope` enum is set by a private `DelegatingAIFunction` subclass (now in `ChatTools/ListMyBookingsTool.cs`) that overrides `JsonSchema` with the schema above, not through `AIFunctionFactoryOptions.JsonSchemaCreateOptions`. In Microsoft.Extensions.AI 11.0.1 the `TransformSchemaNode` callback gets no parameter name for a lambda parameter, so the factory schema stayed `{"type":["string","null"],"default":null}`, as a scripted check of the request on the wire showed. Binding still uses the factory-made function with a plain string. Agreed with the user during `/implement`.
  - Deviation (review after implementation): each tool is its own scoped class implementing `IChatTool` (`AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run)`) in `Chat/ChatTools/`. `ListMyBookingsTool` holds everything specific to `list_my_bookings`: name, description, schema, scope rules, filter, mapping and sentences. `ChatToolSet` depends on `IEnumerable<IChatTool>` and only builds the run. The tools are registered as scoped in `ConfigureBusinessLogic`. Requested by the user for single responsibility.
- [x] In `AddChatModel` (`BusinessLogicServiceCollectionExtensions.cs`), add `UseFunctionInvocation` with the batch-aware invoker, sequential calls, `MaximumConsecutiveErrorsPerRequest = 0` and `TerminateOnUnknownCalls = true`. Add `ConfigureOptions` with the reasoning default, in the pipeline order given above. Build. (R6, R7, R9)
  - Deviation: the invoker also wraps every exception from `AIFunction.InvokeAsync`, except a `ChatToolException` and a cancellation by the caller, in a `ChatToolException`. Argument binding runs inside `InvokeAsync`, and when the middleware rethrows, the model response is lost, so `ChatService` cannot see that tool calls came back. Wrapping in the invoker is the only reliable signal, and an unbindable argument becomes `ToolFailed` (R9 503). Agreed with the user during `/implement`.
- [x] Change `Chat/ChatService.cs`: inject `IChatToolSet`, create the run, pass the tools, use the new system prompt, build the reply from the outputs or the model text, and handle `ToolFailed` (the exception, a call without output, an exception after tool calls). Build, start the app, and send "Hello" and "What are my bookings?" for member 1. (R5, R6, R7, R8, R9, R10, R11)
- [x] Add `Models/MemberBookingsItemResponse.cs`, and the item rules in `Mapping/WebMappingRegister.cs` (the `MemberBookingsItem` pair and the `ChatBlock` rule that maps items by runtime type). Update the doc comment of `Controllers/ChatController.cs`. Build, start the app (`config.Compile()` runs), and check that a booking reply has the six item fields and no ids. (R4, R9)
  - Deviation (review after implementation): blocks are typed. `ChatBlockKinds` is replaced by the enum `ChatBlockKind`. `ChatBlock` is an abstract record with `Kind`, and `ChatBlock<TItem>` adds `IReadOnlyList<TItem> Items`; Web mirrors this with `ChatBlockResponse` and `ChatBlockResponse<TItem>`, serialized by runtime type through `[JsonDerivedType]`, with `kind` written first. The JSON is unchanged. The Type→Type table is gone: `WebMappingRegister` maps `ChatBlock` with `MapWith` and a typed switch, one arm per block type, and an unknown block type throws `InvalidOperationException`. Mapster 10.0.14 `Include` could not be used: with an abstract or record base it fails at `Compile()` or does not dispatch. Requested and chosen by the user.
- [x] Update `sample-requests/ChatApi_post_chat_message.http`: one request per Test Plan entry that can be sent, and the header comment on the `Trace` log. (R1–R11)
  - Deviation: the `Trace` log of `LoggingChatClient` does not contain the tool schema, because `ChatOptions.Tools` is not serialized. It shows the messages, the tool calls and their arguments. The header comment says so, and the R1/R11 schema check is a one-off scratch program that prints the tool's `JsonSchema`, plus code review. Agreed with the user during `/implement`.
- [x] Build the solution: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
- [x] Schema check: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no migration is added.
- [x] Review checks from the ADR Confirmation sections:
  - ADR-0009:
    - The function-invocation middleware and the reasoning default are configured only in the `IChatClient` registration, and `ChatService` uses no provider types.
    - No tool sets `Terminate`, and concurrent invocation is off.
    - The tools are built per request from the scoped tool set, call `IBookingService` (not repositories or `GymDbContext`), and no tool argument or schema contains the member id.
    - Blocks and sentences come from tool outputs, never from model text, and tool results are not sent back to the model.
    - A tool error is not sent to the model and maps to `ToolFailed`, not `ModelUnavailable`.
  - ADR-0008: blocks come from BusinessLogic results; no item, text or proposed action has an id; the controller maps through `IMapper`.
  - ADR-0007: BusinessLogic uses no `HttpContext`, headers or claims, and no tool schema or model message contains the member id.
  - ADR-0005: no provider type outside the `IChatClient` registration; no API key in a committed file; `ChatModelOptions` still validated on start.
  - ADR-0003, ADR-0006: the tool passes the member id as a parameter to `IBookingService`; BusinessLogic reaches data only through repositories.
  - ADR-0002, ADR-0004: Web uses no DataAccess types and no Microsoft.Extensions.AI types; mapping uses the injected config, with no static `Adapt` or `GlobalSettings`.
- [x] Run the whole Test Plan, and note each criterion that could only be checked by review.
  - The real-model requests passed against the seeded database, and every block matched `GET /members/{memberId}/bookings`. The criteria marked "checked by code review" (identical calls, text beside a call, tool failure, session in progress, missing, empty or unknown scope) and the schema check were run with a throwaway scripted program: the real `ConfigureBusinessLogic` pipeline against a fake OpenAI-compatible server and a fake `IBookingService`. It is not committed. Left to the user: R8 model failure with the real host stopped.
- [x] Update the docs:
  - `docs/architecture/overview.md`:
    - Purpose and Scope: the model can now list the caller's bookings through a tool.
    - Technology Stack: the chat row mentions function invocation (ADR-0009).
    - Constraints: tools follow ADR-0009.
    - Error handling: the `ToolFailed` 503.
    - Logging: the pipeline order.
    - Known Gaps: replace the "cannot call tools" entry with what remains (no class search, booking or cancelling through the chat). Keep the client-sent-history entry.
  - `docs/architecture/c4-components.md`:
    - Add the `ChatToolSet` component (`IChatToolSet`) and the relationships `ChatService` → `ChatToolSet` → `BookingService`.
    - Change the chat client pipeline element (function invocation, reasoning default) and the `ChatService` element (tools, outputs, `ToolFailed`).
    - In Notes, `ConfigureBusinessLogic` registers five scoped services, and remove "Planned, not built".
  - Spec: no change unless the behaviour differs. The spec gap below is to be added to the spec with `/spec`.
  - CLAUDE.md: no change expected (the ADR-0009 line is already there); apply the three-part test.

## Risks and Alternatives

* Spec gap: the spec does not say what happens when the model calls an unknown tool or sends an argument that cannot be bound. The design returns the R9 503 for both, so that the model is never called a second time (R7). Add this to the spec with `/spec`.
* Risk: an argument that cannot be bound fails inside the middleware, before the tool's own code runs, so it is not a `ChatToolException`. `ChatService` must tell it apart from a model failure. The implementer checks which exception the middleware rethrows and how to recognise it (for example, a failure after the model returned tool calls). If no reliable signal exists, the case falls under `ModelUnavailable`, and the gap entry above must say so.
* Risk: ending the loop after one batch depends on how the invoker reports `FunctionCallIndex` and `FunctionCount`, which only the brainstorm's spike has checked (ADR-0009). A Microsoft.Extensions.AI upgrade could change it silently. The R6 and R7 manual checks detect it.
* Risk: there is no test project, so the scripted-model criteria are checked with the real model where it produces them and otherwise by code review. These cannot be forced: identical calls, model text beside a tool call, the tool failure, and a session in progress (which depends on the time of the request against the seeded schedule). ADR-0009 asks for `ChatService` tests with a scripted client once a test project exists.
* Risk: the `+1 tick` bounds rely on the stored start times having no finer precision than a tick and on the repository's bounds staying inclusive and exclusive. A change to `GetForMemberAsync` changes R2 at the boundary.
* Risk: the scope rules (R2, R3) live in the chat tool, not in `BookingService`. A later `/me` REST route that lists bookings by scope must move them into the service, not copy them.
* Risk: Web maps `object` items by runtime type, so a new block kind without an entry in the table fails only at run time with a 500. Each later chat feature adds its pair to the table.
* Risk: `TerminateOnUnknownCalls` may return without running the known calls of the same batch. The design treats the whole response as `ToolFailed`, so no partial reply is returned.
* Risk: the reasoning-effort default goes to every host. A host that rejects `reasoning_effort: "none"`, such as some Gemini models, fails every call with a 503 until the default changes (ADR-0009).
* Risk: `qwen3:8b` may answer a booking question with text instead of the tool, or pick the wrong scope. The manual real-model criterion detects it. The fix is the prompt or tool wording, not the code.
* Rejected: scope rules in a new `IBookingService` method. The rules stay in the tool to keep `IBookingService` unchanged for this feature.
* Rejected: the scoped tool set accumulating outputs itself. It puts per-request state on a DI service, and the run object keeps that state in one place.
* Rejected: reading `FunctionResultContent` from the response. The results come back JSON-serialized, and the order depends on how the messages are laid out.
* Rejected: serializing the BusinessLogic item record directly. ADR-0008 has Web map BusinessLogic types to response records.
* Rejected: a failure flag on the run instead of `ChatToolException`. The catch would depend on state set elsewhere.
* Rejected: a scope schema with a description only. The enum steers the small model, and binding still accepts any string.
* Rejected: a typed parameter (an enum) for `scope`. Binding `""` or `"future"` would fail instead of falling back to `upcoming`, which breaks R2.

## Related

* Spec: [spec.md](spec.md)
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess layering.
* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): services take the member id as a parameter; the booking statuses.
* [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md): mapping through `IMapper` and the layers' registers.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the model call, the `IChatClient` registration as the place for middleware, and client-sent history.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): BusinessLogic reaches data through repositories; layer registration in `Configure*`.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the caller in `ChatRequestContext`, never in a tool schema or model message.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): `blocks`, `proposedAction` and the no-internal-ids rule.
* [ADR-0009](../../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md): function invocation that stops after one batch, the scoped tool set, tool failures and reasoning off.
* [Technical design: chat-member-context](../chat-member-context/tech-design.md): the caller identification and the response shape this design fills.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the spike findings on `Terminate`, several calls and thinking.
