using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Tables.DTOs;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.Tables.Queries;

public record GetTableFloorPlanQuery(Guid RestaurantId) : IQuery<List<TableFloorPlanDto>>;

public sealed class GetTableFloorPlanQueryHandler : IRequestHandler<GetTableFloorPlanQuery, List<TableFloorPlanDto>>
{
    // How far ahead a table held for a booking shows its time.
    private static readonly TimeSpan ReservationHorizon = TimeSpan.FromHours(12);

    private readonly ITableRepository _tableRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly ITableServiceRequestRepository _serviceRequests;
    private readonly IReservationRepository _reservations;
    private readonly TimeProvider _clock;

    public GetTableFloorPlanQueryHandler(
        ITableRepository tableRepository,
        IOrderRepository orderRepository,
        ITableServiceRequestRepository serviceRequests,
        IReservationRepository reservations,
        TimeProvider clock)
    {
        _tableRepository = tableRepository;
        _orderRepository = orderRepository;
        _serviceRequests = serviceRequests;
        _reservations = reservations;
        _clock = clock;
    }

    public async Task<List<TableFloorPlanDto>> Handle(GetTableFloorPlanQuery request, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var tables = await _tableRepository.GetByRestaurantAsync(request.RestaurantId, cancellationToken);
        var activeOrders = await _orderRepository.GetActiveByRestaurantAsync(request.RestaurantId, cancellationToken);
        var openRequests = await _serviceRequests.GetOpenByRestaurantAsync(request.RestaurantId, cancellationToken);
        // Guests can be late: a booking that started a little ago still holds its table.
        var held = await _reservations.GetAwaitingWithTableAsync(
            request.RestaurantId, now.AddHours(-2), now.Add(ReservationHorizon), cancellationToken);

        var ordersByTable = activeOrders
            .GroupBy(o => o.TableId)
            .ToDictionary(g => g.Key, g => g.ToList());
        var billRequested = openRequests
            .Where(r => r.Type == TableServiceRequestType.RequestBill)
            .Select(r => r.TableId)
            .ToHashSet();
        var nextReservation = held
            .GroupBy(r => r.TableId!.Value)
            .ToDictionary(g => g.Key, g => g.Min(r => r.ReservedAt));

        return tables.Select(t =>
        {
            ordersByTable.TryGetValue(t.Id, out var orders);
            var activeCount = orders?.Count ?? 0;
            var currentOrderNumber = orders?.OrderByDescending(o => o.CreatedAt).FirstOrDefault()?.OrderNumber;
            return new TableFloorPlanDto(
                t.Id, t.Name, t.Capacity, t.Zone,
                t.Status.ToString(), t.PositionX, t.PositionY,
                activeCount, currentOrderNumber,
                t.Shape.ToString(), t.Width, t.Height,
                t.GuestCount, t.OccupiedSince,
                billRequested.Contains(t.Id),
                nextReservation.TryGetValue(t.Id, out var at) ? at : null);
        }).ToList();
    }
}
