using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.ClassSessions;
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
    }
}
