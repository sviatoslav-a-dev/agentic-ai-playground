using System.Text.Json;
using MapsterMapper;
using Microsoft.Extensions.AI;

using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.Exceptions;

namespace ChatApi.BusinessLogic.Chat.ChatTools;

/// <summary>
/// <c>list_my_bookings</c>: lists the caller's bookings that are not cancelled for a scope, and appends a
/// MemberBookings block and its sentence to the run (R1–R5).
/// </summary>
public sealed class ListMyBookingsTool(IBookingService bookings, IMapper mapper) : IChatTool
{
    private const string UpcomingScope = "upcoming";
    private const string PastScope = "past";
    private const string AllScope = "all";

    private static readonly AIFunctionFactoryOptions FactoryOptions = new()
    {
        Name = "list_my_bookings",
        Description = "Lists the calling member's own bookings.",
    };

    private static readonly IReadOnlyCollection<BookingStatus> ListedStatuses =
        [BookingStatus.Booked, BookingStatus.Attended, BookingStatus.NoShow];

    public AIFunction CreateFunction(ChatRequestContext context, ChatToolRun run) =>
        new SchemaFunction(AIFunctionFactory.Create(
            (string? scope = null, CancellationToken ct = default) => ListAsync(context, run, scope, ct),
            FactoryOptions));

    /// <summary>
    /// Lists the bookings for the scope (R2, R3), appends the block and its sentence to the run (R4, R5), and returns
    /// the sentence. The middleware never sends it to the model.
    /// </summary>
    private async Task<string> ListAsync(ChatRequestContext context, ChatToolRun run, string? scopeArgument, CancellationToken ct)
    {
        // Matched exactly; anything else, including "" and a missing value, means upcoming (R2).
        var scope = scopeArgument is PastScope or AllScope ? scopeArgument : UpcomingScope;

        List<MemberBookingsItem> items;
        try
        {
            // The start bound is inclusive and the end bound exclusive, so "now + 1 tick" selects start > now for
            // upcoming and start <= now for past: a session in progress is past (R2).
            var justAfterNow = new DateTimeOffset(DateTime.UtcNow.AddTicks(1), TimeSpan.Zero);
            var filter = new MemberBookingsFilter
            {
                Statuses = ListedStatuses,
                StartDate = scope == UpcomingScope ? justAfterNow : null,
                EndDate = scope == PastScope ? justAfterNow : null,
            };

            var result = await bookings.GetMemberBookingsAsync(context.MemberId, filter, ct);
            if (result.Outcome != BookingOutcome.Success)
            {
                throw new ChatToolException($"list_my_bookings could not read the bookings: {result.Reason}");
            }

            // The service orders by start ascending; past lists the latest first (R3).
            items = mapper.Map<List<MemberBookingsItem>>(result.Bookings);
            if (scope == PastScope)
            {
                items.Reverse();
            }
        }
        catch (Exception ex) when (ex is not ChatToolException && (ex is not OperationCanceledException || !ct.IsCancellationRequested))
        {
            throw new ChatToolException("list_my_bookings failed.", ex);
        }

        var sentence = CreateSentence(scope, items.Count);
        run.AddOutput(new ChatToolOutput(new ChatBlock<MemberBookingsItem>(ChatBlockKind.MemberBookings, items), sentence));
        return sentence;
    }

    // The R5 templates.
    private static string CreateSentence(string scope, int count)
    {
        var (singular, plural) = scope switch
        {
            UpcomingScope => ("upcoming booking", "upcoming bookings"),
            PastScope => ("past booking", "past bookings"),
            _ => ("booking", "bookings"),
        };

        return count switch
        {
            0 => $"You have no {plural}.",
            1 => $"You have 1 {singular}.",
            _ => $"You have {count} {plural}.",
        };
    }

    /// <summary>
    /// The function with the schema the model sees: <c>scope</c> is an optional string with an enum. The enum steers
    /// the model, while the factory-made inner function still binds a plain string, so "", "future" or a missing value
    /// reach the code and fall back to "upcoming" (R1, R2). The schema has no member id (R11).
    /// The schema callback of <see cref="AIFunctionFactoryOptions.JsonSchemaCreateOptions"/> does not get the
    /// parameter name for a lambda parameter, so the schema is set here instead.
    /// </summary>
    private sealed class SchemaFunction(AIFunction inner) : DelegatingAIFunction(inner)
    {
        private static readonly JsonElement Schema = JsonDocument.Parse(
            """
            {
              "type": "object",
              "properties": {
                "scope": {
                  "type": "string",
                  "enum": ["upcoming", "past", "all"],
                  "description": "Which bookings: upcoming (default), past or all."
                }
              }
            }
            """).RootElement.Clone();

        public override JsonElement JsonSchema => Schema;
    }
}
