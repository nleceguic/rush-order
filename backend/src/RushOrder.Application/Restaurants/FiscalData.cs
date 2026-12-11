using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.ValueObjects;

namespace RushOrder.Application.Restaurants;

/// <summary>Who issues the restaurant's tickets; everything is null until the owner fills it in.</summary>
public record FiscalDataDto(string? LegalName, string? TaxId, string? FiscalAddress)
{
    public static FiscalDataDto From(Restaurant restaurant) =>
        new(restaurant.LegalName, restaurant.TaxId, restaurant.FiscalAddress);
}

public record GetFiscalDataQuery(Guid RestaurantId) : IQuery<FiscalDataDto>;

public sealed class GetFiscalDataQueryHandler : IRequestHandler<GetFiscalDataQuery, FiscalDataDto>
{
    private readonly IRestaurantRepository _restaurants;

    public GetFiscalDataQueryHandler(IRestaurantRepository restaurants) => _restaurants = restaurants;

    public async Task<FiscalDataDto> Handle(GetFiscalDataQuery request, CancellationToken cancellationToken) =>
        FiscalDataDto.From(await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken));
}

public record UpdateFiscalDataCommand(Guid RestaurantId, string LegalName, string TaxId, string FiscalAddress)
    : ICommand<FiscalDataDto>;

public sealed class UpdateFiscalDataCommandValidator : AbstractValidator<UpdateFiscalDataCommand>
{
    public UpdateFiscalDataCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.LegalName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.FiscalAddress).NotEmpty().MaximumLength(500);
        RuleFor(x => x.TaxId).Must(id => SpanishTaxId.Normalise(id) is not null).WithMessage("The tax id is not valid.");
    }
}

public sealed class UpdateFiscalDataCommandHandler : IRequestHandler<UpdateFiscalDataCommand, FiscalDataDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateFiscalDataCommandHandler(IRestaurantRepository restaurants, IUnitOfWork unitOfWork)
    {
        _restaurants = restaurants;
        _unitOfWork = unitOfWork;
    }

    public async Task<FiscalDataDto> Handle(UpdateFiscalDataCommand request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        restaurant.SetFiscalData(request.LegalName, request.TaxId, request.FiscalAddress);
        await _restaurants.UpdateAsync(restaurant, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);
        return FiscalDataDto.From(restaurant);
    }
}
