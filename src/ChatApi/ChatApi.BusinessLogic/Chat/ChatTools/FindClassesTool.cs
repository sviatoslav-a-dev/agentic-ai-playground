using System.Globalization;
using System.Text.Json;
using MapsterMapper;
using Microsoft.Extensions.AI;

using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat.ChatTools;

/// <summary>
/// <c>find_classes</c>: lists the class sessions in a range of UTC days, optionally of one class, with their free places
/// and whether the caller booked them, and appends a ClassSessions block and its sentence to the run (R1–R7).
/// </summary>
public sealed class FindClassesTool(IClassSessionService classSessions, IMapper mapper) : IChatTool
{
    private const int DefaultRangeDays = 6;
    private const int MaxRangeDays = 30;

    private static readonly AIFunctionFactoryOptions FactoryOptions = new()
    {
        Name = "find_classes",
        Description = "Lists the gym's class sessions with their free places. Default range: today and the next 6 days.",
    };

    // The last day number (days since 0001-01-01) that is a valid DateTime.
    private static readonly long MaxDayNumber = DateTime.MaxValue.Ticks / TimeSpan.TicksPerDay;

    public AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run) =>
        new SchemaFunction(AIFunctionFactory.Create(
            (string? class_name = null, JsonElement? from_day = null, JsonElement? to_day = null, CancellationToken ct = default) =>
                FindAsync(context, run, class_name, from_day, to_day, ct),
            FactoryOptions));

    /// <summary>
    /// Works out the range (R2, R3), lists the sessions (R4, R6), appends the block and its sentence to the run (R5, R7),
    /// and returns the sentence. The middleware never sends it to the model. Every path appends exactly one output.
    /// </summary>
    private async Task<string> FindAsync(ChatRequestContext context, ChatToolRun run, string? classNameArgument,
        JsonElement? fromDayArgument, JsonElement? toDayArgument, CancellationToken ct)
    {
        // Read once, so the range and the sentence use the same day.
        var now = DateTime.UtcNow;
        var today = now.Date;

        List<ClassSessionsItem> items;
        string sentence;
        try
        {
            // The class name is checked before the range (Business Rules). Missing, empty or whitespace: no filter (R4).
            var className = classNameArgument?.Trim();
            GymClassSummary? gymClass = null;
            if (!string.IsNullOrEmpty(className))
            {
                gymClass = await classSessions.FindClassByNameAsync(className, ct);
                if (gymClass is null)
                {
                    return AddOutput(run, [], $"There is no class called {className}.");
                }
            }

            // R2: missing or negative from_day is 0; missing to_day is from_day + 6; to_day is at most from_day + 30.
            var fromDay = Math.Max(0, ReadDay(fromDayArgument, today) ?? 0);
            var toDay = ReadDay(toDayArgument, today) ?? fromDay + DefaultRangeDays;
            toDay = Math.Min(toDay, fromDay + MaxRangeDays);

            if (toDay < fromDay)
            {
                var classes = gymClass is null ? "classes" : $"{gymClass.Name} classes";
                return AddOutput(run, [], $"There are no {classes} in that range.");
            }

            // R3: from the later of now and the from day's start, up to the start of the day after the to day.
            var fromDate = today.AddDays(fromDay);
            var start = now > fromDate ? now : fromDate;
            var end = today.AddDays(toDay + 1);
            var criteria = new ClassSessionSearchCriteria(
                new DateTimeOffset(start, TimeSpan.Zero), new DateTimeOffset(end, TimeSpan.Zero), gymClass?.GymClassId);

            var sessions = await classSessions.FindForMemberAsync(context.MemberId, criteria, ct);

            // R5: by start, then by class name.
            items = mapper.Map<List<ClassSessionsItem>>(sessions
                .OrderBy(s => s.Session.StartsAt)
                .ThenBy(s => s.Session.ClassName, StringComparer.Ordinal)
                .ToList());
            sentence = CreateSentence(gymClass?.Name, fromDay, toDay, today, items.Count);
        }
        catch (Exception ex) when (ex is not ChatToolException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
        {
            throw new ChatToolException("find_classes failed.", ex);
        }

        return AddOutput(run, items, sentence);
    }

    private static string AddOutput(ChatToolRun run, List<ClassSessionsItem> items, string sentence)
    {
        run.AddOutput(new ChatToolOutput(new ChatBlock<ClassSessionsItem>(ChatBlockKind.ClassSessions, items), sentence));
        return sentence;
    }

    /// <summary>
    /// Reads a day value (R2): a JSON number with a whole value, or a string that parses as an integer. Anything else is
    /// missing, and so is a day for which today + value is before the first date or today + value + 31 days is after
    /// the last date, so every derived bound is a valid <see cref="DateTime"/>.
    /// </summary>
    private static int? ReadDay(JsonElement? argument, DateTime today)
    {
        if (argument is not { } element)
        {
            return null;
        }

        int day;
        switch (element.ValueKind)
        {
            case JsonValueKind.Number when element.TryGetInt32(out day):
                break;
            case JsonValueKind.Number when element.TryGetDecimal(out var number)
                && number == decimal.Truncate(number) && number is >= int.MinValue and <= int.MaxValue:
                day = (int)number;
                break;
            case JsonValueKind.String when int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out day):
                break;
            default:
                return null;
        }

        var dayNumber = today.Ticks / TimeSpan.TicksPerDay + day;
        return dayNumber >= 0 && dayNumber + MaxRangeDays + 1 <= MaxDayNumber ? day : null;
    }

    // The R7 templates for a range that is not reversed.
    private static string CreateSentence(string? className, int fromDay, int toDay, DateTime today, int count)
    {
        var plural = className is null ? "classes" : $"{className} classes";
        var singular = className is null ? "class" : $"{className} class";
        var period = fromDay == toDay
            ? $"on {FormatDate(today.AddDays(fromDay))}"
            : $"from {FormatDate(today.AddDays(fromDay))} to {FormatDate(today.AddDays(toDay))}";

        return count switch
        {
            0 => $"There are no {plural} {period}.",
            1 => $"There is 1 {singular} {period}.",
            _ => $"There are {count} {plural} {period}.",
        };
    }

    private static string FormatDate(DateTime date) => date.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    /// <summary>
    /// The function with the schema the model sees: <c>from_day</c> and <c>to_day</c> are integers. The factory-made
    /// inner function binds them as <see cref="JsonElement"/>s, so "abc", 2.5 or "" reach the code and count as missing
    /// instead of failing the binding (R2). The schema has no member id (R1, R12).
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
            """).RootElement.Clone();

        public override JsonElement JsonSchema => Schema;
    }
}
