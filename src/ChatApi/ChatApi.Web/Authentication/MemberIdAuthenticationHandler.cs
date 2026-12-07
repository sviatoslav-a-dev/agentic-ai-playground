using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using ChatApi.BusinessLogic.Members;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace ChatApi.Web.Authentication;

/// <summary>
/// Turns the <c>X-Member-Id</c> header into an authenticated user with a <see cref="ClaimTypes.NameIdentifier"/> claim
/// (ADR 0007). Only a single well-formed id of an existing member authenticates. Every failure gets the same 401
/// <c>ProblemDetails</c>. The header value is never logged or written to a response.
/// </summary>
public sealed class MemberIdAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    IMemberService members,
    ProblemDetailsFactory problemDetailsFactory)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    // The framework logs this message, so it must never contain the header value.
    private const string FailureMessage = "The X-Member-Id header does not name an existing member.";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        // Raw StringValues, so a header sent more than once is seen as several values.
        if (!MemberIdHeader.TryParse(Request.Headers[MemberIdHeader.Name], out var memberId)
            || !await members.ExistsAsync(memberId, Context.RequestAborted))
        {
            return AuthenticateResult.Fail(FailureMessage);
        }

        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, memberId.ToString(CultureInfo.InvariantCulture))],
            Scheme.Name);

        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers.WWWAuthenticate = MemberIdAuthenticationDefaults.Scheme;

        // MVC's factory, so the body has the same type link and traceId as the controllers' ProblemDetails (R2, R6).
        var problem = problemDetailsFactory.CreateProblemDetails(
            Context,
            statusCode: StatusCodes.Status401Unauthorized,
            title: MemberIdAuthenticationDefaults.ProblemTitle,
            detail: MemberIdAuthenticationDefaults.ProblemDetail);

        return Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", Context.RequestAborted);
    }
}
