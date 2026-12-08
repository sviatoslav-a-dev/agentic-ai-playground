using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace ChatApi.BusinessLogic.Chat.Models;

/// <summary>
/// A booking proposal and its sentence, written and read by this one definition (R7, R9, R10, ADR 0011). The
/// sentence is what <c>confirm_pending_booking</c> reads back from the last assistant turn, so a change to its
/// wording must keep the old wording readable. Times are UTC.
/// </summary>
/// <param name="ClassName">The class name as stored.</param>
/// <param name="StartsAt">The session start, UTC.</param>
/// <param name="Room">The session's room, or null when it has none.</param>
/// <param name="FreePlaces">The session's free places when proposed. Never compared with the current free places.</param>
public sealed partial record BookingProposal(string ClassName, DateTimeOffset StartsAt, string? Room, int FreePlaces)
{
    public const string ActionKind = "BookClass";

    private const string DateFormat = "ddd d MMM";
    private const string TimeFormat = "HH:mm";

    private static readonly string[] Weekdays = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    /// <summary>"Book {class} on {date} at {time} in {room} ({N} places left)? Reply yes to book it." (R7).</summary>
    public string ToSentence()
    {
        var room = Room is null ? "" : $" in {Room}";
        var places = FreePlaces == 1 ? "1 place left" : $"{FreePlaces.ToString(CultureInfo.InvariantCulture)} places left";
        return $"Book {ClassName} on {FormatDate(StartsAt)} at {FormatTime(StartsAt)}{room} ({places})? Reply yes to book it.";
    }

    /// <summary>"{class}, {date} {time}, {room}", without ", {room}" when there is no room (R7).</summary>
    public string ToSummary()
    {
        var room = Room is null ? "" : $", {Room}";
        return $"{ClassName}, {FormatDate(StartsAt)} {FormatTime(StartsAt)}{room}";
    }

    /// <summary>The <c>BookClass</c> proposed action: display only, with no id or token (ADR 0008).</summary>
    public ChatProposedAction ToProposedAction() => new(ActionKind, ToSummary());

    /// <summary>The UTC date as <c>ddd d MMM</c> in English, for example "Thu 10 Dec".</summary>
    public static string FormatDate(DateTimeOffset value) => value.UtcDateTime.ToString(DateFormat, CultureInfo.InvariantCulture);

    /// <summary>The UTC time as <c>HH:mm</c>, for example "18:00".</summary>
    public static string FormatTime(DateTimeOffset value) => value.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);

    /// <summary>
    /// Reads the proposal from <paramref name="text"/> (R9, R10). The text is split into lines on <c>\r\n</c>,
    /// <c>\n</c> or <c>\r</c>, with no other trimming, and exactly one line must match the <see cref="ToSentence"/>
    /// form in full, case-sensitively. The date is the existing date with that day and month nearest to
    /// <paramref name="today"/>, among the previous, current and next year (the later one on a tie), and its weekday
    /// must be the one in the text. The class is returned as written; the caller checks that it exists.
    /// </summary>
    public static bool TryReadSingle(string text, DateTime today, [NotNullWhen(true)] out BookingProposal? proposal)
    {
        proposal = null;

        Match? single = null;
        foreach (var line in LineBreak().Split(text))
        {
            var match = SentencePattern().Match(line);
            if (!match.Success)
            {
                continue;
            }

            if (single is not null)
            {
                return false;
            }

            single = match;
        }

        if (single is null)
        {
            return false;
        }

        var day = int.Parse(single.Groups["day"].Value, CultureInfo.InvariantCulture);
        var month = Array.IndexOf(Months, single.Groups["month"].Value) + 1;
        if (!TryFindNearestDate(day, month, today.Date, out var date)
            || Weekdays[(int)date.DayOfWeek] != single.Groups["weekday"].Value)
        {
            return false;
        }

        var placesGroup = single.Groups["one"].Success ? single.Groups["one"] : single.Groups["places"];
        if (!int.TryParse(placesGroup.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var freePlaces))
        {
            return false;
        }

        var hour = int.Parse(single.Groups["hour"].Value, CultureInfo.InvariantCulture);
        var minute = int.Parse(single.Groups["minute"].Value, CultureInfo.InvariantCulture);
        var startsAt = new DateTimeOffset(date.Year, date.Month, date.Day, hour, minute, 0, TimeSpan.Zero);
        var room = single.Groups["room"].Success ? single.Groups["room"].Value : null;

        proposal = new BookingProposal(single.Groups["class"].Value, startsAt, room, freePlaces);
        return true;
    }

    // Only the years in which the date exists count (so 29 Feb may skip a year, and 31 Feb never matches).
    private static bool TryFindNearestDate(int day, int month, DateTime today, out DateTime date)
    {
        date = default;
        var found = false;
        for (var year = today.Year - 1; year <= today.Year + 1; year++)
        {
            if (year < DateTime.MinValue.Year || year > DateTime.MaxValue.Year || day > DateTime.DaysInMonth(year, month))
            {
                continue;
            }

            var candidate = new DateTime(year, month, day);
            // The years ascend, so "<=" keeps the later date on a tie.
            if (!found || (candidate - today).Duration() <= (date - today).Duration())
            {
                date = candidate;
                found = true;
            }
        }

        return found;
    }

    [GeneratedRegex(@"\r\n|\n|\r")]
    private static partial Regex LineBreak();

    // The ToSentence form, anchored and case-sensitive, with ASCII digits only: a two-digit hour, a day without a
    // leading zero, "1 place left" or "N places left" with N >= 2 and no leading zero.
    [GeneratedRegex(
        @"\ABook (?<class>.+) on (?<weekday>Mon|Tue|Wed|Thu|Fri|Sat|Sun) (?<day>[1-9]|[12][0-9]|3[01]) " +
        @"(?<month>Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec) at (?<hour>[01][0-9]|2[0-3]):(?<minute>[0-5][0-9])" +
        @"(?: in (?<room>.+))? \((?:(?<one>1) place left|(?<places>[2-9]|[1-9][0-9]+) places left)\)\? Reply yes to book it\.\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex SentencePattern();
}
