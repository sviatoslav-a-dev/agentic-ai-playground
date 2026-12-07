---
status: implemented
date: 2026-12-07
spec: spec.md
adrs: [ADR-0002, ADR-0003, ADR-0004, ADR-0005, ADR-0006, ADR-0007, ADR-0008]
---

# Technical design: Chat member context

## Approach

The caller is identified by an ASP.NET Core authentication scheme, as [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) decides. `MemberIdAuthenticationHandler` in Web parses the `X-Member-Id` header and asks a new BusinessLogic service, `IMemberService`, whether the member exists. On success it issues a user with a `ClaimTypes.NameIdentifier` claim. On any failure its challenge writes one fixed 401 `ProblemDetails` (R2). Only `SendMessage` requires the scheme, through `[Authorize(AuthenticationSchemes = …)]`. An AppContext switch stops the only registered scheme from becoming the default, so the REST routes never run the handler. The authorization middleware runs before MVC model binding, so a bad header gets only the 401: the body is not validated and the model is not called (R7). The controller reads the member id from the claim, never from the header, and passes a `ChatRequestContext` to `ChatService`. `ChatService` keeps depending only on `IChatClient` and never puts the context into the messages (R4, [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)). Following [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md), BusinessLogic gains `ChatBlock` and `ChatProposedAction`, and `ChatReply` carries them, always `[]` and `null` in this feature. Web maps them to new response records through `IMapper` ([ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md)) (R5). `IMemberService` uses the existing `IMemberRepository.ExistsAsync` ([ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)), so DataAccess and the schema stay unchanged.

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Authentication/MemberIdAuthenticationDefaults.cs`: add. The scheme name `"X-Member-Id"`, the R2 `detail` text and the `title` "Unauthorized" (R2).
* `src/ChatApi/ChatApi.Web/Authentication/MemberIdHeader.cs`: add. A static class with the header name and `TryParse`. The value is valid only when: there is exactly one header value; after trimming surrounding spaces it is non-empty and contains only ASCII digits; `int.TryParse` with `NumberStyles.None` and the invariant culture succeeds (so overflow fails); and the result is greater than 0. Leading zeros are accepted (R1, R2).
* `src/ChatApi/ChatApi.Web/Authentication/MemberIdAuthenticationHandler.cs`: add. An `AuthenticationHandler<AuthenticationSchemeOptions>`.
  * `HandleAuthenticateAsync` reads `Request.Headers[MemberIdHeader.Name]` as raw `StringValues`, so a second value is seen. If `TryParse` fails, or `IMemberService.ExistsAsync` returns false, it returns `AuthenticateResult.Fail` with a fixed message that does not contain the value. Otherwise it returns a ticket for a `ClaimsPrincipal` with one `ClaimTypes.NameIdentifier` claim (R1, R2).
  * `HandleChallengeAsync` sets status 401 and `WWW-Authenticate: X-Member-Id`. It builds the body with MVC's `ProblemDetailsFactory` (status 401, the fixed `title` and `detail`) and writes it as `application/problem+json` (R2, R6).
  * It never logs the header value.
* `src/ChatApi/ChatApi.Web/Authentication/ClaimsPrincipalExtensions.cs`: add. `GetMemberId()` reads the `ClaimTypes.NameIdentifier` claim. It throws `InvalidOperationException` if the claim is missing or not an int, which cannot happen behind `[Authorize]` (R1).
* `src/ChatApi/ChatApi.Web/Program.cs`: change.
  * At the top, set the AppContext switch `Microsoft.AspNetCore.Authentication.SuppressAutoDefaultScheme` to `true`, with a comment that points to ADR-0007.
  * In `ConfigureServices` (Web-only services), call `AddAuthentication()` with no default scheme, then `.AddScheme<AuthenticationSchemeOptions, MemberIdAuthenticationHandler>(MemberIdAuthenticationDefaults.Scheme, null)`, then `AddAuthorization()`.
  * Before `MapControllers`, call `app.UseAuthentication()` and `app.UseAuthorization()` explicitly.
  * The JSON options do not skip nulls, so `proposedAction` is written as `null`.
* `src/ChatApi/ChatApi.Web/Controllers/ChatController.cs`: change. `SendMessage` gets `[Authorize(AuthenticationSchemes = MemberIdAuthenticationDefaults.Scheme)]` and `[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]`. It builds `new ChatRequestContext(User.GetMemberId())` and passes it to `SendMessageAsync`. It does not bind or read the header. The 400 and 503 behaviour is unchanged (R1, R7).
* `src/ChatApi/ChatApi.Web/Models/ChatMessageResponse.cs`: change. Add `Blocks` and `ProposedAction` (R5).
* `src/ChatApi/ChatApi.Web/Models/ChatBlockResponse.cs`: add. `{ kind, items }` (R5).
* `src/ChatApi/ChatApi.Web/Models/ChatProposedActionResponse.cs`: add. `{ kind, summary }` (R5).
* `src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs`: change. Declare `ChatBlock` → `ChatBlockResponse` and `ChatProposedAction` → `ChatProposedActionResponse`. The `ChatReply` → `ChatMessageResponse` rule keeps `Response ← Text`; `Blocks` and `ProposedAction` match by name (R5).
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_post_chat_message.http`: change.
  * The four existing requests get `X-Member-Id: 1`.
  * Add one request per acceptance criterion (see Test Plan).
  * Add a comment with the curl command for the duplicated header.
* `src/ChatApi/ChatApi.Web/sample-requests/ChatApi_member_bookings.http`: change. Add one `GET /class-sessions` request with `X-Member-Id: abc`. It must still return 200, which shows that the scheme does not run on REST routes (ADR-0007 Scope).

### BusinessLogic

* `src/ChatApi/ChatApi.BusinessLogic/Members/IMemberService.cs`: add. Answers whether a member exists (R1, R2).
* `src/ChatApi/ChatApi.BusinessLogic/Members/MemberService.cs`: add. Delegates to `IMemberRepository.ExistsAsync`. It does not use ASP.NET Core types or `GymDbContext`.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatRequestContext.cs`: add. The caller of a chat request. It holds only `MemberId` today (R1, ADR-0007).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatBlock.cs`: add. A data block: `Kind` and `Items` (R5, ADR-0008).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatProposedAction.cs`: add. `Kind` and `Summary` (R5, ADR-0008).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/Models/ChatReply.cs`: change. Add `Blocks` and `ProposedAction` (R5).
* `src/ChatApi/ChatApi.BusinessLogic/Chat/IChatService.cs`: change. `SendMessageAsync` takes `ChatRequestContext` as its first parameter.
* `src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs`: change. It returns `ChatReply` with `Blocks = []` and `ProposedAction = null`. The context is not used to build the messages, the system prompt is unchanged, and the class still depends only on `IChatClient` and its logger (R4, R5).
* `src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs`: change. Register `IMemberService` as scoped in `ConfigureBusinessLogic`.
* `Chat/Models/ChatResult.cs`, `Mapping/BusinessLogicMappingRegister.cs`: unchanged.

### DataAccess

DataAccess: unchanged. `IMemberRepository.ExistsAsync` already exists.

## Key Types and Signatures

```csharp
namespace ChatApi.BusinessLogic.Chat.Models;

/// The caller of a chat request. Built in Web from the authenticated user (ADR-0007). Never sent to the model.
public sealed record ChatRequestContext(int MemberId);

/// A data block of a chat reply (ADR-0008). Later features define the kinds and the item types.
public sealed record ChatBlock(string Kind, IReadOnlyList<object> Items);

/// An action the server proposes (ADR-0008). Carries no id or token.
public sealed record ChatProposedAction(string Kind, string Summary);

public sealed record ChatReply(
    string Text,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ChatBlock> Blocks,
    ChatProposedAction? ProposedAction);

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

namespace ChatApi.Web.Authentication;

public static class MemberIdAuthenticationDefaults
{
    public const string Scheme = "X-Member-Id";
    public const string ProblemTitle = "Unauthorized";
    public const string ProblemDetail = "X-Member-Id must be the id of an existing member.";
}

public static class MemberIdHeader
{
    public const string Name = "X-Member-Id";

    // True only for exactly one value that, after trimming spaces, is ASCII digits for an int greater than 0.
    public static bool TryParse(StringValues values, out int memberId);
}

public sealed class MemberIdAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IMemberService members)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync();
    protected override Task HandleChallengeAsync(AuthenticationProperties properties);
}

public static class ClaimsPrincipalExtensions
{
    // Reads ClaimTypes.NameIdentifier; throws InvalidOperationException if it is missing or not an int.
    public static int GetMemberId(this ClaimsPrincipal user);
}

namespace ChatApi.Web.Controllers;

// On ChatController
[HttpPost("message")]
[Authorize(AuthenticationSchemes = MemberIdAuthenticationDefaults.Scheme)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
public Task<ActionResult<ChatMessageResponse>> SendMessage([FromBody] ChatMessageRequest request, CancellationToken ct);

namespace ChatApi.Web.Models;

public sealed record ChatMessageResponse(
    string Response,
    DateTimeOffset ReceivedAt,
    IReadOnlyList<ChatBlockResponse> Blocks,
    ChatProposedActionResponse? ProposedAction);

public sealed record ChatBlockResponse(string Kind, IReadOnlyList<object> Items);

public sealed record ChatProposedActionResponse(string Kind, string Summary);
```

## Data and Migrations

No schema change. No migration, and no seed-data change.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| Header missing or empty, not ASCII digits after trimming, 0, larger than `int.MaxValue`, or sent more than once | Handler returns `AuthenticateResult.Fail`; the challenge writes the fixed `ProblemDetails`; model binding and the model are not reached | 401 `ProblemDetails` with `WWW-Authenticate: X-Member-Id` |
| Header well formed, member does not exist | `IMemberService.ExistsAsync` returns false; same result and body | 401 `ProblemDetails` |
| Header invalid (any case above) and body invalid | The challenge runs before model binding, so the body is never validated (R7) | 401 `ProblemDetails`, no `Message` error |
| Header valid, body invalid | Body errors only, as today | 400 `ValidationProblemDetails` |
| Header and body valid, model call fails | `ChatResult.ModelUnavailable`, unchanged | 503 `ProblemDetails` |
| Database error during the member check | Unhandled exception (no global handler; an overview known gap) | 500 |
| Authenticated user has no valid `NameIdentifier` claim | `InvalidOperationException` from `GetMemberId`; cannot happen while the handler is the only scheme on the action | 500 |

No error body contains the header value or any member, class session or booking id (R6). The `traceId` that `ProblemDetailsFactory` adds is not one of those ids.

## Test Plan

All tests are manual requests in the `.http` files against the seeded database, plus one curl command. "Host stopped" means Ollama is not running: a 401 instead of a 503 shows that the model was not called.

* Valid member gets a reply (R1, R5): `X-Member-Id: 1`, host running. 200, with `response`, a UTC `receivedAt`, `"blocks": []` and `"proposedAction": null`.
* Leading zeros and surrounding spaces are accepted (R1): `X-Member-Id:  007 `, host running. 200. Kestrel and some editors strip spaces around header values before they reach the app; `TryParse` trims as well, so the result is the same.
* A member without an active membership can chat (R1): `X-Member-Id: 12`, host running. 200.
* Model failure with a valid member (R1): `X-Member-Id: 1`, host stopped. 503 `ProblemDetails`, as today.
* Valid member with an invalid body (R1): `X-Member-Id: 1`, `{ "message": "" }`, host stopped. 400 `ValidationProblemDetails` with an entry for `Message` and none for `X-Member-Id`.
* Missing header (R2): no header, host stopped. 401 `ProblemDetails` with `title` "Unauthorized", the R2 `detail` and a `WWW-Authenticate: X-Member-Id` response header.
* Malformed header values (R2): one request each for `""`, `abc`, `+7`, `7.0`, `-1`, `0` and `2147483648`, host stopped. Each returns the same 401 body.
* Header sent twice (R2): curl with `-H "X-Member-Id: 1" -H "X-Member-Id: 2"`, host stopped. The same 401 body. curl is used because a `.http` client may merge duplicate headers.
* Unknown member (R2): `X-Member-Id: 9999`, host stopped. The same 401 body.
* Missing header and invalid body (R7): no header, `{ "message": "" }`, host stopped. 401 with the R2 body and no `Message` error.
* Unknown member and invalid body (R7): `X-Member-Id: 9999`, `{ "message": "" }`, host stopped. 401 with the R2 body and no `Message` error.
* The member id does not reach the model (R4): run with `Logging__LogLevel__Microsoft.Extensions.AI=Trace`, host running, `X-Member-Id: 7`. The logged model request has no `X-Member-Id`, no member id field and no text naming member 7. Code review confirms that `ChatService` does not read `context` when it builds the messages.
* No ids in the response (R6): read the bodies of "Valid member gets a reply" and "Unknown member". Neither contains a member, class session or booking id, and the 401 does not contain `9999`.
* Scheme scope (ADR-0007): `GET /class-sessions` with `X-Member-Id: abc` returns 200, and so do the existing REST requests in `ChatApi_member_bookings.http` without the header.
* Regression: the four existing chat requests, now with `X-Member-Id: 1`, behave as before: the reply uses the history, an empty message gives 400, and a `System` role gives 400.

## Tasks

- [x] Add `Members/IMemberService.cs` and `Members/MemberService.cs` in BusinessLogic, and register `IMemberService` as scoped in `ConfigureBusinessLogic` (`BusinessLogicServiceCollectionExtensions.cs`). Build. (R1, R2)
- [x] Add `Chat/Models/ChatRequestContext.cs`, `Chat/Models/ChatBlock.cs` and `Chat/Models/ChatProposedAction.cs`. Extend `Chat/Models/ChatReply.cs`, change `IChatService` and `ChatService` to take the context and return `[]` and `null`, and pass a placeholder context from `ChatController` for now so the solution builds. Build. (R4, R5)
- [x] Add `Models/ChatBlockResponse.cs` and `Models/ChatProposedActionResponse.cs`, extend `Models/ChatMessageResponse.cs`, and declare the new pairs in `Mapping/WebMappingRegister.cs`. Build, start the app (which runs `config.Compile()`), and check that a 200 body has `"blocks": []` and `"proposedAction": null`. (R5, R6)
- [x] Add `Authentication/MemberIdAuthenticationDefaults.cs`, `Authentication/MemberIdHeader.cs` and `Authentication/ClaimsPrincipalExtensions.cs` in Web. Build. (R2, R6)
- [x] Add `Authentication/MemberIdAuthenticationHandler.cs`. In `Program.cs`, set the `SuppressAutoDefaultScheme` switch, and register authentication, the scheme and authorization in `ConfigureServices`. Add `UseAuthentication` and `UseAuthorization` before `MapControllers`. Build. (R2, R7)
  - Deviation: the handler takes MVC's `ProblemDetailsFactory` as a fifth constructor parameter, because the challenge needs it and the signature above did not say where it comes from. Agreed with the user during implementation.
- [x] In `ChatController.SendMessage`, add `[Authorize(AuthenticationSchemes = …)]` and the 401 `ProducesResponseType`, and replace the placeholder with `new ChatRequestContext(User.GetMemberId())`. Build, then send "Valid member gets a reply", "Missing header", "Unknown member" and both R7 requests. (R1, R2, R4, R7)
- [x] Update `sample-requests/ChatApi_post_chat_message.http`: add `X-Member-Id: 1` to the existing requests, one request per acceptance criterion, and a comment with the curl command for the duplicated header. Add the scope-check request to `sample-requests/ChatApi_member_bookings.http`. (R1–R7)
- [x] Build the solution: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
- [x] Schema check: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no migration is added.
- [x] Review checks from the ADR Confirmation sections:
  - ADR-0007: only `SendMessage` requires the scheme; it is not the default scheme; the REST routes stay anonymous. The controller takes the caller only from `User`, never from the raw header. The handler checks existence through `IMemberService`, not through DataAccess or `GymDbContext`.
  - ADR-0003, ADR-0007: `MemberService` and `ChatService` use no `HttpContext`, headers, claims or ASP.NET Core types, and BusinessLogic references no Web DTO. No model message contains the member id.
  - ADR-0008: blocks and the proposed action come from BusinessLogic types, not from model text. The proposed action has no id or token. The controller maps through `IMapper`.
  - ADR-0005: `ChatService` depends only on `IChatClient` and its logger. No provider type appears outside the `IChatClient` registration.
  - ADR-0002: controllers use no Microsoft.Extensions.AI types and never `GymDbContext`.
  - ADR-0006: `MemberService` reaches data only through `IMemberRepository`.
  - No API key is in a committed file.
- [x] Run the whole Test Plan.
  - Note: "Model failure with a valid member" (503, host stopped) was not run; the user accepted it as unverified. Every other case passed; the "host stopped" 401 cases ran with the host up, where a 401 still shows the model was not called.
- [x] Update the docs:
  - `docs/architecture/overview.md`:
    - Purpose and Scope: the chat caller is identified by `X-Member-Id`, and there is still no real authentication.
    - Technology Stack: an Authentication row for the `X-Member-Id` scheme on chat only (ADR-0007).
    - Error handling: the scheme's challenge returns 401 `ProblemDetails` through `ProblemDetailsFactory`, before model binding.
    - Authentication and authorization: the scheme, its scope, the suppressed auto-default scheme, and that the header proves nothing (ADR-0007).
    - Constraints: the chat response shape and the no-internal-ids rule (ADR-0008).
    - Known gaps: replace "No authentication" with the `X-Member-Id` stand-in and its exit rule (ADR-0007 Confirmation).
  - `docs/architecture/c4-components.md`:
    - Add `MemberIdAuthenticationHandler` and `MemberService` (`IMemberService`) to the diagram and the Elements table.
    - Add the relationships developer → handler → MemberService → MemberRepository.
    - Describe ChatController's new job: caller from the claim, `ChatRequestContext`, the blocks and proposed action in the response.
    - In Notes, say that `ConfigureBusinessLogic` registers four scoped services and `ConfigureServices` registers the authentication scheme.
  - Spec: no change unless the behaviour differs.
  - CLAUDE.md: no change expected; apply the three-part test.

## Risks and Alternatives

* Risk: if the `SuppressAutoDefaultScheme` switch is removed or set too late, the only registered scheme becomes the default. The handler then runs on every request that has the header, against ADR-0007's Scope. The scope-check request in the Test Plan detects this.
* Risk: R7 depends on authorization running before MVC model binding. It does, as long as `UseAuthorization` stays in the pipeline before `MapControllers`, and the scheme is required by `[Authorize]`, not by a filter or the action. The two R7 requests detect a change.
* Risk: `IReadOnlyList<object>` items are mapped by Mapster from `ChatBlock` to `ChatBlockResponse`. This works for the empty list here. When a later feature adds real item types, Mapster may copy `object` items in ways it does not expect; that feature decides the item mapping.
* Risk: `AuthenticateResult.Fail` makes the framework log its failure message at Information level. The message is fixed and never contains the header value, so the logs do not reveal it.
* Risk: every chat request makes one database query in the handler. This costs little on local SQLite.
* Risk: CLAUDE.md says controllers map failure outcomes to `ProblemDetails`. The 401 is written by the handler, not by a controller, because authentication runs earlier. It uses the same `ProblemDetailsFactory` as `[ApiController]`, so the body shape matches, and the overview's error-handling text says so.
* Risk: a `.http` client may merge duplicate headers, and Kestrel strips spaces around header values. The duplicated-header case is tested with curl, and the surrounding-spaces case can only show that leading zeros and stripped spaces are accepted.
* Risk: the `NameIdentifier` claim fixes part of what the later auth ADR's token must provide. JWT handlers map `sub` to it by default, so a token handler can fill it without a controller change.
* Rejected: relying on review alone to keep the scheme from being the default. The framework would make it the default without any visible change in the code.
* Rejected: `AddProblemDetails()` with `IProblemDetailsService` for the 401. It is a global registration that also changes other error output. A hand-built `ProblemDetails` was also rejected: it has no `type` link or `traceId`, unlike the other errors.
* Rejected: a custom `member_id` claim. A later token would have to carry that custom claim.
* Rejected: a named authorization policy. The scheme on the attribute was chosen to keep the registration minimal; moving to tokens then changes the attribute's scheme as well as the handler.
* Rejected: no `WWW-Authenticate` header. RFC 9110 requires it on a 401.
* Rejected: an OpenAPI security-scheme transformer. Declaring the 401 response is enough for now; the header is documented in the spec and the `.http` file.
* Rejected: mapping `Blocks` and `ProposedAction` as constants in `WebMappingRegister` with no BusinessLogic types. ADR-0008 has BusinessLogic return them as its own types.
* Rejected: the earlier action-filter design (header errors in the 400 `ValidationProblemDetails`, R3). ADR-0007 chose the authentication scheme, and R3 is retired.
* Rejected: a test project with `WebApplicationFactory`. It is a new project with new packages and would need its own ADR; manual `.http` checks match the ADRs' Confirmation sections. ADR-0007 asks for integration tests once a test project exists.

## Related

* Spec: [spec.md](spec.md)
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess layering.
* [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): services take the member id as a parameter; the REST routes stay as they are.
* [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md): mapping through `IMapper` and `WebMappingRegister`.
* [ADR-0005](../../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md): the chat model call and client-sent history.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): BusinessLogic reaches data through repositories, and layer registration goes in `Configure*`.
* [ADR-0007](../../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md): the `X-Member-Id` authentication scheme, its scope, its 401 and `ChatRequestContext`.
* [ADR-0008](../../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md): the response shape with `blocks` and `proposedAction`, and the no-internal-ids rule.
* [Brainstorm: chat gym actions](../[brainstorm]-chat-gym-actions/brainstorm.md): the source of this feature and the later chat features.
