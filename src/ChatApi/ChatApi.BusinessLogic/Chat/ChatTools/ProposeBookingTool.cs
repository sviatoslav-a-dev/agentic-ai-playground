using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using MapsterMapper;
using Microsoft.Extensions.AI;

using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat.ChatTools;

/// <summary>
/// <c>propose_booking</c>: finds the one session of a class on a day, optionally at a time, checks the booking rules
/// for the caller, and appends the proposal sentence and its <c>BookClass</c> action to the run (R1–R8). Nothing is
/// booked; <see cref="ConfirmPendingBookingTool"/> books after the member confirms (ADR 0011).
/// </summary>
public sealed partial class ProposeBookingTool(IClassSessionService classSessions, IBookingService bookings, IMapper mapper)
    : IChatTool
{
    private static readonly AIFunctionFactoryOptions FactoryOptions = new()
    {
        Name = "propose_booking",
        Description = "Proposes booking one class session for the calling member. Nothing is booked until the member confirms.",
    };

    private static readonly Dictionary<string, DayOfWeek> WeekdayWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["monday"] = DayOfWeek.Monday,
        ["tuesday"] = DayOfWeek.Tuesday,
        ["wednesday"] = DayOfWeek.Wednesday,
        ["thursday"] = DayOfWeek.Thursday,
        ["friday"] = DayOfWeek.Friday,
        ["saturday"] = DayOfWeek.Saturday,
        ["sunday"] = DayOfWeek.Sunday,
    };

    public AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run) =>
        new SchemaFunction(AIFunctionFactory.Create(
            (string? class_name = null, JsonElement? day = null, JsonElement? time = null, CancellationToken ct = default) =>
                ProposeAsync(context, run, class_name, day, time, ct),
            FactoryOptions));

    /// <summary>
    /// Works in the order of the spec's Business Rules: the class (R2, R3), the day (R2), the time (R4), the candidates
    /// (R5), the rules (R6) and the proposal (R7). Appends exactly one output on every path and returns its sentence,
    /// which the middleware never sends to the model.
    /// </summary>
    private async Task<string> ProposeAsync(ChatRequestContext context, ChatToolRun run, string? classNameArgument,
        JsonElement? dayArgument, JsonElement? timeArgument, CancellationToken ct)
    {
        // Read once, so the day, the candidates and the sentences use the same instant.
        var now = DateTime.UtcNow;
        var today = now.Date;

        try
        {
            // 1. The class (R2, R3).
            var className = classNameArgument?.Trim();
            if (string.IsNullOrEmpty(className))
            {
                return AddOutput(run, "Which class would you like to book?");
            }

            var gymClass = await classSessions.FindClassByNameAsync(className, ct);
            if (gymClass is null)
            {
                return AddOutput(run, $"There is no class called {className}.");
            }

            // 2. The day (R2).
            if (ReadDay(dayArgument, today) is not { } date)
            {
                return AddOutput(run, $"Which day would you like to book {gymClass.Name}?");
            }

            // 3. The time (R4): anything but a well-formed string counts as not given.
            var time = ReadTime(timeArgument);

            // 4. The candidates (R5): from the later of the day's start and just after now, so a started session is
            // excluded, to the next day's start. The service keeps the repository order: by start, then by id.
            var from = now.AddTicks(1) > date ? now.AddTicks(1) : date;
            var criteria = new ClassSessionSearchCriteria(
                new DateTimeOffset(from, TimeSpan.Zero), new DateTimeOffset(date.AddDays(1), TimeSpan.Zero), gymClass.GymClassId);
            var sessions = await classSessions.FindForMemberAsync(context.MemberId, criteria, ct);
            var candidates = time is { } wanted
                ? sessions.Where(s => s.Session.StartsAt.UtcDateTime.TimeOfDay == wanted).ToList()
                : sessions.ToList();

            var noSession = NoSessionSentence(gymClass.Name, date, time);
            if (candidates.Count == 0)
            {
                return AddOutput(run, noSession);
            }

            if (candidates.Count > 1)
            {
                if (time is not null)
                {
                    return AddOutput(run, MoreThanOneSentence(gymClass.Name, candidates[0].Session.StartsAt));
                }

                return AddSeveralCandidates(run, gymClass.Name, date, candidates);
            }

            // 5. The rules (R6), checked by the booking service in the order of POST /members/{memberId}/bookings.
            var session = candidates[0].Session;
            var check = await bookings.CheckBookingAsync(context.MemberId, session.ClassSessionId, ct);
            if (!check.Passed)
            {
                var sentence = check.Failure switch
                {
                    // The session changed between the search and the check (tech design, Risks).
                    BookingFailure.SessionNotFound or BookingFailure.SessionCancelled or BookingFailure.SessionStarted => noSession,
                    { } failure => RuleFailureSentence(failure, session.ClassName, session.StartsAt),
                    null => null,
                };

                // MemberNotFound, or a failure without a rule: unexpected, so the turn fails (R15).
                return AddOutput(run, sentence
                    ?? throw new ChatToolException($"propose_booking could not check the booking: {check.Failure}"));
            }

            // 6. The proposal (R7).
            var proposal = new BookingProposal(session.ClassName, session.StartsAt, session.Room, session.FreePlaces);
            return AddOutput(run, proposal.ToSentence(), proposal.ToProposedAction());
        }
        catch (Exception ex) when (ex is not ChatToolException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
        {
            throw new ChatToolException("propose_booking failed.", ex);
        }
    }

    /// <summary>
    /// The R6 sentence for a failed booking rule, used by both booking tools, or null for a failure that has none
    /// (the member or session missing, cancelled or started). {date} and {time} are the session's.
    /// </summary>
    internal static string? RuleFailureSentence(BookingFailure failure, string className, DateTimeOffset startsAt) => failure switch
    {
        BookingFailure.NoActiveMembership =>
            $"You have no active membership on {BookingProposal.FormatDate(startsAt)}.",
        BookingFailure.AlreadyBooked =>
            $"You have already booked {className} on {BookingProposal.FormatDate(startsAt)} at {BookingProposal.FormatTime(startsAt)}.",
        BookingFailure.SessionFull =>
            $"{className} on {BookingProposal.FormatDate(startsAt)} at {BookingProposal.FormatTime(startsAt)} is full.",
        _ => null,
    };

    /// <summary>The R5 sentence for twin sessions at one start, used by both booking tools.</summary>
    internal static string MoreThanOneSentence(string className, DateTimeOffset startsAt) =>
        $"I found more than one {className} class on {BookingProposal.FormatDate(startsAt)} at {BookingProposal.FormatTime(startsAt)}, so I cannot book it here.";

    private string AddSeveralCandidates(ChatToolRun run, string className, DateTime date, List<MemberClassSession> candidates)
    {
        // The find_classes item fields and order: by start, then by class name (R5).
        var items = mapper.Map<List<ClassSessionsItem>>(candidates
            .OrderBy(s => s.Session.StartsAt)
            .ThenBy(s => s.Session.ClassName, StringComparer.Ordinal)
            .ToList());
        var times = candidates
            .Select(s => BookingProposal.FormatTime(s.Session.StartsAt))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var sentence =
            $"There are {candidates.Count} {className} classes on {FormatDate(date)}: at {JoinTimes(times)}. Which time would you like?";

        return AddOutput(run, sentence, block: new ChatBlock<ClassSessionsItem>(ChatBlockKind.ClassSessions, items));
    }

    private static string AddOutput(ChatToolRun run, string sentence, ChatProposedAction? action = null, ChatBlock? block = null)
    {
        run.AddOutput(new ChatToolOutput(block, sentence, action));
        return sentence;
    }

    private static string NoSessionSentence(string className, DateTime date, TimeSpan? time) => time is { } value
        ? $"There is no {className} class on {FormatDate(date)} at {BookingProposal.FormatTime(new DateTimeOffset(date.Add(value), TimeSpan.Zero))}."
        : $"There is no {className} class on {FormatDate(date)}.";

    private static string FormatDate(DateTime date) => BookingProposal.FormatDate(new DateTimeOffset(date, TimeSpan.Zero));

    // "a", "a and b", "a, b and c".
    private static string JoinTimes(List<string> times) => times.Count == 1
        ? times[0]
        : $"{string.Join(", ", times.Take(times.Count - 1))} and {times[^1]}";

    /// <summary>
    /// Reads the day (R2): a JSON string, trimmed and compared ignoring case with the nine day words. A weekday is the
    /// first date from today to today + 6 with that weekday, so today's weekday means today. Anything else is null.
    /// </summary>
    private static DateTime? ReadDay(JsonElement? argument, DateTime today)
    {
        if (argument is not { ValueKind: JsonValueKind.String } element)
        {
            return null;
        }

        var word = element.GetString()!.Trim();
        if (word.Equals("today", StringComparison.OrdinalIgnoreCase))
        {
            return today;
        }

        if (word.Equals("tomorrow", StringComparison.OrdinalIgnoreCase))
        {
            return today.AddDays(1);
        }

        if (WeekdayWords.TryGetValue(word, out var weekday))
        {
            return today.AddDays(((int)weekday - (int)today.DayOfWeek + 7) % 7);
        }

        return null;
    }

    /// <summary>Reads the time (R4): a JSON string that, trimmed, is H:mm or HH:mm from 0:00 to 23:59. Otherwise null.</summary>
    private static TimeSpan? ReadTime(JsonElement? argument)
    {
        if (argument is not { ValueKind: JsonValueKind.String } element)
        {
            return null;
        }

        var match = TimePattern().Match(element.GetString()!.Trim());
        if (!match.Success)
        {
            return null;
        }

        var parts = match.Value.Split(':');
        return new TimeSpan(
            int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture), 0);
    }

    // ASCII digits only; one or two hour digits.
    [GeneratedRegex("^([01]?[0-9]|2[0-3]):[0-5][0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex TimePattern();

    /// <summary>
    /// The function with the schema the model sees (R1, R17): <c>day</c> has the nine day words as an enum, and
    /// <c>class_name</c> and <c>day</c> are required. The factory-made inner function binds <c>day</c> and <c>time</c> as
    /// <see cref="JsonElement"/>s, so a non-string value reaches the code and counts as unknown or not given instead
    /// of failing the binding. The schema has no member id.
    /// </summary>
    private sealed class SchemaFunction(AIFunction inner) : DelegatingAIFunction(inner)
    {
        private static readonly JsonElement Schema = JsonDocument.Parse(
            """
            {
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
            """).RootElement.Clone();

        public override JsonElement JsonSchema => Schema;
    }
}
