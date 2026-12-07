using System.Globalization;
using Microsoft.Extensions.Primitives;

namespace ChatApi.Web.Authentication;

/// <summary>The <c>X-Member-Id</c> request header and its format (R1, R2).</summary>
public static class MemberIdHeader
{
    public const string Name = "X-Member-Id";

    /// <summary>
    /// True only for exactly one value that, after trimming surrounding spaces, is ASCII digits for an int greater than 0.
    /// Leading zeros are accepted; a sign, a decimal point, other whitespace and overflow are not.
    /// </summary>
    public static bool TryParse(StringValues values, out int memberId)
    {
        memberId = 0;

        if (values.Count != 1)
        {
            return false;
        }

        var value = (values[0] ?? string.Empty).Trim(' ');
        if (value.Length == 0 || !value.All(char.IsAsciiDigit))
        {
            return false;
        }

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out memberId) && memberId > 0;
    }
}
