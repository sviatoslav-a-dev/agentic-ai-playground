using System.Globalization;
using System.Security.Claims;

namespace ChatApi.Web.Authentication;

public static class ClaimsPrincipalExtensions
{
    /// <summary>
    /// Returns the caller's member id from the <see cref="ClaimTypes.NameIdentifier"/> claim (ADR 0007). Use it only
    /// behind <c>[Authorize]</c> with the <see cref="MemberIdAuthenticationDefaults.Scheme"/> scheme.
    /// </summary>
    /// <exception cref="InvalidOperationException">The claim is missing or not an int.</exception>
    public static int GetMemberId(this ClaimsPrincipal user)
    {
        var value = user.FindFirstValue(ClaimTypes.NameIdentifier);

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var memberId)
            ? memberId
            : throw new InvalidOperationException("The authenticated user has no member id claim.");
    }
}
