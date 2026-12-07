namespace ChatApi.Web.Authentication;

/// <summary>
/// The <c>X-Member-Id</c> authentication scheme (ADR 0007): a stand-in that identifies the chat caller and proves nothing.
/// The ADR that introduces real authentication removes it.
/// </summary>
public static class MemberIdAuthenticationDefaults
{
    public const string Scheme = "X-Member-Id";

    // One fixed body for every failure, so the response never reveals which member ids exist or echoes the value (R2, R6).
    public const string ProblemTitle = "Unauthorized";
    public const string ProblemDetail = "X-Member-Id must be the id of an existing member.";
}
