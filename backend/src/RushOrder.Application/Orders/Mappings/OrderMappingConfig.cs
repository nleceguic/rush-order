using Mapster;
using RushOrder.Application.Orders.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Orders.Mappings;

public class OrderMappingConfig : IRegister
{
    public void Register(TypeAdapterConfig config)
    {
        config.NewConfig<OrderItem, OrderItemDto>()
            .Map(dest => dest.UnitPrice, src => src.UnitPrice.Amount)
            .Map(dest => dest.Currency, src => src.UnitPrice.Currency)
            .Map(dest => dest.LineTotal, src => src.LineTotal.Amount);
    }
}
