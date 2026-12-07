---
status: draft
date: 2026-12-07
spec: spec.md
adrs: [ADR-0002, ADR-0003, ADR-0004, ADR-0005, ADR-0006]
---

# Technical design: Chat member context

## Approach

The `X-Member-Id` header is HTTP input, so Web reads and checks it. BusinessLogic gets only the resulting id, wrapped in a `ChatRequestContext`, as [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) requires. `[ApiController]` returns its automatic 400 before an action runs, so the action cannot check the header if R3 is to hold. An action filter, `MemberIdHeaderFilter`, runs before `ModelStateInvalidFilter` instead. It parses the raw header values, asks a new BusinessLogic service, `IMemberService`, whether the member exists, and adds one fixed error under the ModelState key `X-Member-Id` when either check fails. `[ApiController]` then returns one `ValidationProblemDetails` that holds both the header error and any body errors (R2, R3), and the model is not called. `IMemberService` uses the existing `IMemberRepository.ExistsAsync` ([ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)), so DataAccess and the schema stay unchanged. The action also binds the header as a nullable string, so OpenAPI lists it. It parses that value again with the same parser and passes a `ChatRequestContext` to `ChatService`. `ChatService` keeps depending only on `IChatClient` and never puts the context into the messages (R4, [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)). The response DTO gains `Blocks` and `ProposedAction`. `WebMappingRegister` maps them as `[]` and `null` ([ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md)), and BusinessLogic gets no block types until a feature produces blocks (R5).

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Filters/MemberIdHeader.cs`: add. A static class with the header name, the error message from R2 and `TryParse`. The value is valid only when: there is exactly one header value; after trimming surrounding spaces it is non-empty and contains only ASCII digits; `int.TryParse` with `NumberStyles.None` and the invariant culture succeeds (so overflow fails); and the result is greater than 0. Leading zeros are accepted (R1, R2).
* `src/ChatApi/ChatApi.Web/Filters/MemberIdHeaderFilter.cs`: add. An `IAsyncActionFilter` that reads `Request.Headers[MemberIdHeader.Name]` as raw `StringValues`, so a second value is seen. It never binds the header to `int`, whose framework error would echo the value. If `TryParse` fails, or `IMemberService.ExistsAsync` returns false, it adds `MemberIdHeader.ErrorMessage` under the key `MemberIdHeader.Name` and calls `next()`. It does not short-circuit, so `ModelStateInvalidFilter` builds the single 400 (R2, R3, R6). The existence check runs even when the body is invalid, because R3 needs the "unknown member" error in the same response. Rejected headers are not logged.
* `src/ChatApi/ChatApi.Web/Filters/RequireMemberIdHeaderAttribute.cs`: add. A `TypeFilterAttribute` that creates `MemberIdHeaderFilter` with `Order = -2001`, so it runs before `ModelStateInvalidFilter` (`Order = -2000`) (R3).
* `src/ChatApi/ChatApi.Web/Controllers/ChatController.cs`: change. `SendMessage` gets `[RequireMemberIdHeader]` and a new first parameter, `[FromHeader(Name = MemberIdHeader.Name)] string? memberIdHeader`. The parameter must stay nullable: a non-nullable `string` makes the framework add its own "required" error, with a different message (R2). The action parses `memberIdHeader` with `MemberIdHeader.TryParse` and throws `InvalidOperationException` if that fails, which cannot happen once the filter has passed. It builds `new ChatRequestContext(memberId)` and passes it to `SendMessageAsync`. The 503 mapping is unchanged (R1).
* `src/ChatApi/ChatApi.Web/Models/ChatMessageResponse.cs`: change. Add `Blocks` and `ProposedAction` (R5).
* `src/ChatApi/ChatApi.Web/Models/ChatBlockResponse.cs`: add. `{ kind, items }` (R5).
* `src/ChatApi/ChatApi.Web/Models/ChatProposedActionResponse.cs`: add. `{ kind, summary }` (R5).
* `src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs`: change. The `ChatReply` → `ChatMessageResponse` rule maps `Blocks` to an empty array and `ProposedAction` to `null` explicitly. Without these rules Mapster would leave `Blocks` null, because `ChatReply` has no such member (R5).
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http`: change. The four existing requests get `X-Member-Id: 1`. Add one request per acceptance criterion (see Test Plan), and a comment with the curl command for the duplicated header.
* `src/ChatApi/ChatApi.Web/Program.cs`: unchanged. The JSON options do not skip nulls, so `proposedAction` is written as `null`.

### BusinessLogic

* `src/ChatApi/ChatApi.BusinessLogic/Members/IMemberService.cs`: add. Answers whether a member exists (R1, R2).
* `src/ChatApi/ChatApi.BusinessLogic/Members/MemberService.cs`: add. Delegates to `IMemberRepository.ExistsAsync`. It does not use ASP.NET Core types or `GymDbContext`.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatRequestContext.cs`: add. The caller's identity for a chat request. It holds only `MemberId` today (R1).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/IChatService.cs`: change. `SendMessageAsync` takes `ChatRequestContext` as its first parameter.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs`: change, signature only. The context is not used to build the messages, the system prompt is unchanged, and the class still depends only on `IChatClient` and its logger (R4).
* `src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs`: change. Register `IMemberService` as scoped in `ConfigureBusinessLogic`.
* `Chat/Models/ChatReply.cs`, `ChatResult.cs`, `Mapping/BusinessLogicMappingRegister.cs`: unchanged.

### DataAccess

DataAccess: unchanged. `IMemberRepository.ExistsAsync` already exists.

## Key Types and Signatures

```csharp
namespace ChatApi.BusinessLogic.Chat.Models;

/// The caller of a chat request. Built in Web from X-Member-Id today, from a token claim later.
public sealed record ChatRequestContext(int MemberId);

namespace ChatApi.BusinessLogic.Chat;

public interface IChatService
{
    // The context is never sent to the model (R4).
    Task<ChatResult> SendMessageAsync(ChatRequestContext context, string message, IReadOnlyList<ChatTurn> history,
        CancellationToken ct = default);
}

namespace ChatApi.BusinessLogic.Members;

public interface IMemberService
{
    Task<bool> ExistsAsync(int memberId, CancellationToken ct = default);
}

public sealed class MemberService(IMemberRepository members) : IMemberService;

namespace ChatApi.Web.Filters;

public static class MemberIdHeader
{
    public const string Name = "X-Member-Id";
    public const string ErrorMessage = "X-Member-Id must be the id of an existing member.";

    // True only for exactly one value that, after trimming spaces, is ASCII digits for an int greater than 0.
    public static bool TryParse(StringValues values, out int memberId);
}

public sealed class MemberIdHeaderFilter(IMemberService members) : IAsyncActionFilter;

// Order = -2001: runs before ModelStateInvalidFilter (-2000).
public sealed class RequireMemberIdHeaderAttribute : TypeFilterAttribute;

namespace ChatApi.Web.Controllers;

// On ChatController
[RequireMemberIdHeader]
public Task<ActionResult<ChatMessageResponse>> SendMessage(
    [FromHeader(Name = MemberIdHeader.Name)] string? memberIdHeader,
    [FromBody] ChatMessageRequest request,
    CancellationToken ct);

namespace ChatApi.Web.Models;

public sealed record ChatMessageResponse(
    string Response,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ChatBlockResponse> Blocks,
    ChatProposedActionResponse? ProposedAction);

// Later features define the kinds and the item fields; Kind may become an enum without changing the JSON.
public sealed record ChatBlockResponse(string Kind, IReadOnlyList<object> Items);

public sealed record ChatProposedActionResponse(string Kind, string Summary);
```

## Data and Migrations

No schema change. No migration, and no seed-data change.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| Header missing or empty, not ASCII digits after trimming, 0, larger than `int.MaxValue`, or sent more than once | `MemberIdHeaderFilter` adds `MemberIdHeader.ErrorMessage` under `X-Member-Id`; the model is not called | 400 `ValidationProblemDetails` |
| Header well formed, member does not exist | `IMemberService.ExistsAsync` returns false; same error and message | 400 `ValidationProblemDetails` |
| Header invalid (any case above) and body invalid | Both errors are in ModelState; `ModelStateInvalidFilter` returns one response (R3) | 400 `ValidationProblemDetails` |
| Header valid, body invalid | Body errors only, as today | 400 `ValidationProblemDetails` |
| Header and body valid, model call fails | `ChatResult.ModelUnavailable`, unchanged | 503 `ProblemDetails` |
| Database error during the member check | Unhandled exception (no global handler; an overview known gap) | 500 |
| Action cannot parse a header the filter accepted | `InvalidOperationException`; cannot happen while filter and action share `MemberIdHeader.TryParse` | 500 |

No error body contains the header value or any member, class session or booking id (R6). `traceId` in `ValidationProblemDetails` is not one of those ids.

## Test Plan

All tests are manual requests in `ChatApi_post_chat_message.http` against the seeded database, plus one curl command. "Host stopped" means Ollama is not running: a 400 instead of a 503 shows that the model was not called.

* Valid member gets a reply (R1, R5): `X-Member-Id: 1`, host running. 200, with `response`, a UTC `receivedAt`, `"blocks": []` and `"proposedAction": null`.
* Leading zeros and surrounding spaces are accepted (R1): `X-Member-Id:  007 `, host running. 200. Kestrel and some editors strip spaces around header values before they reach the app; `TryParse` trims as well, so the result is the same.
* A member without an active membership can chat (R1): `X-Member-Id: 12`, host running. 200.
* Model failure with a valid member (R1): `X-Member-Id: 1`, host stopped. 503 `ProblemDetails`, as today.
* Missing header (R2): no header, host stopped. 400 with `errors["X-Member-Id"]` equal to the R2 message.
* Malformed header values (R2): one request each for `""`, `abc`, `+7`, `7.0`, `-1`, `0` and `2147483648`, host stopped. Each returns 400 with the same message.
* Header sent twice (R2): curl with `-H "X-Member-Id: 1" -H "X-Member-Id: 2"`, host stopped. 400 with the same message. curl is used because a `.http` client may merge duplicate headers.
* Unknown member (R2): `X-Member-Id: 9999`, host stopped. 400 with the same message.
* Missing header and invalid body (R3): no header, `{ "message": "" }`, host stopped. One 400 with entries for `X-Member-Id` and `Message`.
* Unknown member and invalid body (R3): `X-Member-Id: 9999`, `{ "message": "" }`, host stopped. One 400 with entries for `X-Member-Id` and `Message`.
* The member id does not reach the model (R4): run with `Logging__LogLevel__Microsoft.Extensions.AI=Trace`, host running, `X-Member-Id: 7`. The logged model request has no `X-Member-Id`, no member id field and no text naming member 7. Code review confirms that `ChatService` does not read `context` when it builds the messages.
* No ids in the response (R6): read the bodies of "Valid member gets a reply" and "Unknown member". Neither contains a member, class session or booking id, and the 400 does not contain `9999`.
* Regression: the four existing requests, now with `X-Member-Id: 1`, behave as before: history use, an empty message gives 400, and a `System` role gives 400.

## Tasks

- [ ] Add `Members/IMemberService.cs` and `Members/MemberService.cs` in BusinessLogic, and register `IMemberService` as scoped in `ConfigureBusinessLogic` (`BusinessLogicServiceCollectionExtensions.cs`). Build. (R1, R2)
- [ ] Add `Filters/MemberIdHeader.cs` in Web with the name, the message and `TryParse`. Build. (R2, R6)
- [ ] Add `Filters/MemberIdHeaderFilter.cs` and `Filters/RequireMemberIdHeaderAttribute.cs`, and put `[RequireMemberIdHeader]` on `ChatController.SendMessage`. Build, then send the "Missing header", "Unknown member" and both R3 requests. (R1, R2, R3, R6)
- [ ] Add `Chat/Models/ChatRequestContext.cs`. Change `IChatService` and `ChatService` to take it, and change `ChatController.SendMessage` to bind `string? memberIdHeader`, parse it and pass the context. Build, then send "Valid member gets a reply". (R1, R4)
- [ ] Add `Models/ChatBlockResponse.cs` and `Models/ChatProposedActionResponse.cs`, extend `Models/ChatMessageResponse.cs`, and add the explicit `Blocks` and `ProposedAction` rules in `Mapping/WebMappingRegister.cs`. Build, and check that a 200 body has `"blocks": []` and `"proposedAction": null`. (R5, R6)
- [ ] Update `sample-requests/ChatApi_post_chat_message.http`: add `X-Member-Id: 1` to the existing requests, one request per acceptance criterion, and a comment with the curl command for the duplicated header. (R1–R6)
- [ ] Build the solution: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
- [ ] Schema check (ADR-0003, ADR-0005 Confirmation): `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no migration is added.
- [ ] Review checks from the ADR Confirmation sections. `ChatService` depends only on `IChatClient` (and its logger), and no provider type appears outside the `IChatClient` registration (ADR-0005). Controllers use no Microsoft.Extensions.AI types and never `GymDbContext` (ADR-0002, ADR-0005). `MemberService` and `ChatService` use no `HttpContext` or ASP.NET Core types, and BusinessLogic references no Web DTO (ADR-0003). `MemberService` reaches data only through `IMemberRepository` (ADR-0006). No API key is in a committed file (ADR-0005).
- [ ] Run the whole Test Plan.
- [ ] Update docs. `docs/architecture/overview.md`: in Error handling, the `X-Member-Id` filter feeds `[ApiController]`'s 400; in Authentication and authorization, the chat caller is identified by `X-Member-Id`, which proves nothing; in Known gaps, update the "No authentication" line. `docs/architecture/c4-components.md`: add `MemberService` (`IMemberService`) to the diagram and the Elements table; add the relationships ChatController (through its filter) → MemberService → MemberRepository; describe ChatController's new job; and say in Notes that `ConfigureBusinessLogic` registers four scoped services. Spec: no change unless behavior differs. CLAUDE.md: no change expected; apply the three-part test.
- [ ] Once ADR A and ADR B exist: link them in this document's front matter and Related section, and in the overview and C4 text where the header and the response shape are described.

## Risks and Alternatives

* Blocked on ADR: how does a chat request identify the calling member until authentication exists? It covers the required `X-Member-Id` header, `ChatRequestContext` as the carrier into BusinessLogic, the breaking change for clients without the header, and the path to a token claim. It also has to answer ADR-0003's objection to a trusted identity header. This is a new ADR. This technical design cannot be approved until it exists.
* Blocked on ADR: what shape should the `POST /chat/message` response have now that chat features return data and proposed actions (`blocks`, `proposedAction`, no internal ids)? ADR-0005 kept `{ response, receivedAt }`, so this ADR supersedes ADR-0005, in full or in part as `/adr` decides. This technical design cannot be approved until it exists.
* Risk: R3 depends on `RequireMemberIdHeaderAttribute.Order` staying below `ModelStateInvalidFilter`'s -2000. If the order changes, an invalid body hides the header error. The two R3 requests in the Test Plan detect this.
* Risk: without the explicit rules in `WebMappingRegister`, Mapster leaves `Blocks` null, because `ChatReply` has no such member, and `config.Compile()` does not report it. The "Valid member gets a reply" request detects this.
* Risk: the action's header parameter must stay `string?`. A non-nullable `string` adds the framework's implicit "required" error, with a second message under the same key (against R2).
* Risk: every chat request now makes one database query, even when the body is invalid (R3 needs it). This costs little on local SQLite.
* Risk: CLAUDE.md says request DTOs are validated with DataAnnotations. The header is not a DTO and is checked by a filter, but its error still goes through `[ApiController]`'s own 400. The overview's error-handling text is updated to say so.
* Risk: a `.http` client may merge duplicate headers, and Kestrel strips spaces around header values. The duplicated-header case is tested with curl, and the surrounding-spaces case can only show that leading zeros and stripped spaces are accepted.
* Rejected: a custom model binder for the header. It puts the member lookup inside model binding and resolves the service from `RequestServices`.
* Rejected: `SuppressModelStateInvalidFilter` with a check in the action. It changes the 400 behaviour of every controller.
* Rejected: passing the id from the filter to the action through `HttpContext.Items` (the value travels out of sight, and OpenAPI doesn't show the header) or through `ActionArguments` (needs a custom binding-source attribute).
* Rejected: putting the filter on the whole controller or registering it globally. The attribute on the action keeps the requirement visible on the one endpoint that has it.
* Rejected: a chat-specific `IChatRequestContextFactory` (less reusable than a member check) and a `MemberExistsAsync` on `IBookingService` (member lookup is not a booking concern).
* Rejected: keeping `IChatService`'s signature and dropping the id in the controller. The next chat features need the context, and adding it now fixes the signature they build on.
* Rejected: block and action types in BusinessLogic now (nothing produces them yet), empty `Kind` enums (no members to put in them), and polymorphic items with `[JsonDerivedType]` (no item exists yet).
* Rejected: a test project with `WebApplicationFactory`. It is a new project with new packages and would need its own ADR; manual `.http` checks match the ADRs' Confirmation sections.

## Related

* Spec: [spec.md](spec.md)
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess layering.
* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): services take the member id as a parameter; authentication is deferred.
* [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md): mapping through `IMapper` and `WebMappingRegister`.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call and today's response shape, to be superseded by the response-shape ADR.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): BusinessLogic reaches data through repositories, and layer registration goes in `Configure*`.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature and the later chat features.
* ADR still needed: the chat caller's identity through `X-Member-Id` until authentication exists.
* ADR still needed: the chat response shape (supersedes ADR-0005).
