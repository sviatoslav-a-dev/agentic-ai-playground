using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.Web.Models;
using Mapster;
using MapsterMapper;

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
        config.NewConfig<MemberBookingsItem, MemberBookingsItemResponse>();
        config.NewConfig<ClassSessionsItem, ClassSessionsItemResponse>();
        // Mapster's Include cannot map to the abstract ChatBlockResponse, so MapBlock picks the response type.
        config.NewConfig<ChatBlock, ChatBlockResponse>()
            .MapWith(block => MapBlock(config, block));
        config.NewConfig<ChatProposedAction, ChatProposedActionResponse>();
        // Blocks and ProposedAction match by name.
        config.NewConfig<ChatReply, ChatMessageResponse>()
            .Map(dest => dest.Response, src => src.Text);
    }

    /// <summary>
    /// Maps a block by its type, with one arm per block type. Each block type a chat feature adds gets an arm here and
    /// a <c>JsonDerivedType</c> on <see cref="ChatBlockResponse"/> (R4, ADR 0008). The items are mapped with the config
    /// this register fills, which is the injected one (ADR 0004).
    /// </summary>
    private static ChatBlockResponse MapBlock(TypeAdapterConfig config, ChatBlock block) => block switch
    {
        ChatBlock<MemberBookingsItem> bookings => new ChatBlockResponse<MemberBookingsItemResponse>(
            bookings.Kind, new Mapper(config).Map<List<MemberBookingsItemResponse>>(bookings.Items)),
        ChatBlock<ClassSessionsItem> sessions => new ChatBlockResponse<ClassSessionsItemResponse>(
            sessions.Kind, new Mapper(config).Map<List<ClassSessionsItemResponse>>(sessions.Items)),
        _ => throw new InvalidOperationException($"No response mapping for the chat block type {block.GetType().Name}."),
    };
}
