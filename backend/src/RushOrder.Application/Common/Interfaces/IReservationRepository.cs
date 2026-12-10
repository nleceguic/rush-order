using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Common.Interfaces;

public interface IReservationRepository : IRepository<Reservation>
{
    /// <summary>Bookings in the 24 hours from <paramref name="dayStart"/>, the instant the asked-for day begins.</summary>
    Task<IReadOnlyList<Reservation>> GetByDateAsync(Guid restaurantId, DateTimeOffset dayStart, ReservationStatus? status, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Reservation>> GetUpcomingAsync(Guid restaurantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
    Task<bool> HasAvailabilityAsync(Guid restaurantId, int partySize, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);
}
