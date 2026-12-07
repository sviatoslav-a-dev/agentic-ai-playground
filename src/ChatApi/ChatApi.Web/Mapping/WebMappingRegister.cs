using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.Web.Models;
using Mapster;

namespace ChatApi.Web.Mapping;

/// <summary>
/// Mapster rules between Web DTOs and BusinessLogic types. The members match by name, so the pairs are only
/// declared here to keep every Web mapping in one place; add <c>Map(...)</c> rules when names diverge.
/// </summary>
public sealed class WebMappingRegister : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<MemberBookingsQuery, MemberBookingsFilter>();
        config.NewConfig<ClassSessionsQuery, ClassSessionSearchCriteria>();

        config.NewConfig<MemberBooking, MemberBookingResponse>();
        config.NewConfig<ClassSessionSummary, ClassSessionResponse>();

        // Role is validated with [AllowedValues] before mapping, so the parse cannot fail on a valid request.
        config.NewConfig<ChatHistoryItem, ChatTurn>()
            .Map(dest => dest.Role, src => Enum.Parse<ChatTurnRole>(src.Role));
        config.NewConfig<ChatBlock, ChatBlockResponse>();
        config.NewConfig<ChatProposedAction, ChatProposedActionResponse>();
        // Blocks and ProposedAction match by name.
        config.NewConfig<ChatReply, ChatMessageResponse>()
            .Map(dest => dest.Response, src => src.Text);
    }
}
