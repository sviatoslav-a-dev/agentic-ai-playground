using ChatApi.BusinessLogic.Bookings;
using ChatApi.BusinessLogic.Bookings.Models;
using ChatApi.BusinessLogic.Chat.Models;
using ChatApi.BusinessLogic.ClassSessions;
using ChatApi.BusinessLogic.ClassSessions.Models;
using ChatApi.DataAccess.Entities;
using Mapster;
using BookingStatus = ChatApi.BusinessLogic.Bookings.Models.BookingStatus;
using EntityBookingStatus = ChatApi.DataAccess.Entities.BookingStatus;

namespace ChatApi.BusinessLogic.Mapping;

/// <summary>Mapster rules from DataAccess entities to BusinessLogic results. Used in memory only, never inside EF queries.</summary>
public sealed class BusinessLogicMappingRegister : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        // Entity times are UTC (UtcDateTimeConverter), so they are returned with a zero offset.
        config.NewConfig<DateTime, DateTimeOffset>()
            .MapWith(src => new DateTimeOffset(DateTime.SpecifyKind(src, DateTimeKind.Utc)));

        config.NewConfig<EntityBookingStatus, BookingStatus>()
            .EnumMappingStrategy(EnumMappingStrategy.ByName);
        config.NewConfig<BookingStatus, EntityBookingStatus>()
            .EnumMappingStrategy(EnumMappingStrategy.ByName);

        config.NewConfig<Booking, MemberBooking>()
            .Map(dest => dest.BookingId, src => src.Id)
            .Map(dest => dest.ClassName, src => src.ClassSession.GymClass.Name)
            .Map(dest => dest.StartsAt, src => src.ClassSession.StartsAt)
            .Map(dest => dest.EndsAt, src => src.ClassSession.EndsAt)
            .Map(dest => dest.Room, src => src.ClassSession.Room)
            .Map(dest => dest.TrainerName, src => src.ClassSession.Trainer.FirstName + " " + src.ClassSession.Trainer.LastName);

        // The chat item has no ids; the other members match by name (R4, ADR 0008).
        config.NewConfig<MemberBooking, MemberBookingsItem>();

        // Bookings must hold only the live (non-cancelled) bookings; IClassSessionRepository.SearchBookableAsync loads them that way.
        config.NewConfig<ClassSession, ClassSessionSummary>()
            .Map(dest => dest.ClassSessionId, src => src.Id)
            .Map(dest => dest.ClassName, src => src.GymClass.Name)
            .Map(dest => dest.TrainerName, src => src.Trainer.FirstName + " " + src.Trainer.LastName)
            .Map(dest => dest.FreePlaces, src => Math.Max(0, src.Capacity - src.Bookings.Count));

        // The chat item takes the session's fields without its ids (R5, ADR 0008); full means no free place (R6).
        config.NewConfig<MemberClassSession, ClassSessionsItem>()
            .Map(dest => dest.ClassName, src => src.Session.ClassName)
            .Map(dest => dest.StartsAt, src => src.Session.StartsAt)
            .Map(dest => dest.EndsAt, src => src.Session.EndsAt)
            .Map(dest => dest.Room, src => src.Session.Room)
            .Map(dest => dest.TrainerName, src => src.Session.TrainerName)
            .Map(dest => dest.Capacity, src => src.Session.Capacity)
            .Map(dest => dest.FreePlaces, src => src.Session.FreePlaces)
            .Map(dest => dest.IsFull, src => src.Session.FreePlaces == 0);
    }
}
