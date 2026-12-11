using FluentValidation;
using MediatR;
using RushOrder.Application.Analytics.Home;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.Kitchen;

/// <param name="Id">Null for a station that does not exist yet.</param>
public record KitchenStationInput(Guid? Id, string Name, IReadOnlyList<Guid> CategoryIds);

/// <summary>Replaces the kitchen's thresholds and its list of stations, in the order given.</summary>
public record UpdateKitchenSettingsCommand(
    Guid RestaurantId,
    int WarnAfterMinutes,
    int LateAfterMinutes,
    IReadOnlyList<KitchenStationInput> Stations) : ICommand<KitchenSettingsDto>;

public sealed class UpdateKitchenSettingsCommandValidator : AbstractValidator<UpdateKitchenSettingsCommand>
{
    public const int MaxStations = 12;

    public UpdateKitchenSettingsCommandValidator()
    {
        RuleFor(x => x.RestaurantId).NotEmpty();
        RuleFor(x => x.WarnAfterMinutes).InclusiveBetween(1, 119);
        RuleFor(x => x.LateAfterMinutes).LessThanOrEqualTo(120)
            .GreaterThan(x => x.WarnAfterMinutes).WithMessage("The late threshold must be above the warning one.");
        RuleFor(x => x.Stations).NotNull().Must(s => s is null || s.Count <= MaxStations)
            .WithMessage($"A kitchen can have at most {MaxStations} stations.");
        RuleFor(x => x.Stations)
            .Must(s => s is null || s.Where(x => x.Name is not null)
                .GroupBy(x => x.Name.Trim(), StringComparer.CurrentCultureIgnoreCase).All(g => g.Count() == 1))
            .WithMessage("Two stations cannot have the same name.");
        RuleForEach(x => x.Stations).ChildRules(s =>
        {
            s.RuleFor(x => x.Name).NotEmpty().MaximumLength(KitchenStation.MaxNameLength);
            s.RuleFor(x => x.CategoryIds).NotNull();
        });
    }
}

public sealed class UpdateKitchenSettingsCommandHandler : IRequestHandler<UpdateKitchenSettingsCommand, KitchenSettingsDto>
{
    private readonly IRestaurantRepository _restaurants;
    private readonly IKitchenStationRepository _stations;
    private readonly ICategoryRepository _categories;
    private readonly IUnitOfWork _unitOfWork;

    public UpdateKitchenSettingsCommandHandler(
        IRestaurantRepository restaurants, IKitchenStationRepository stations,
        ICategoryRepository categories, IUnitOfWork unitOfWork)
    {
        _restaurants = restaurants;
        _stations = stations;
        _categories = categories;
        _unitOfWork = unitOfWork;
    }

    public async Task<KitchenSettingsDto> Handle(UpdateKitchenSettingsCommand request, CancellationToken cancellationToken)
    {
        var restaurant = await _restaurants.GetRequiredAsync(request.RestaurantId, cancellationToken);
        restaurant.UpdateSettings(restaurant.Settings with
        {
            KitchenWarnAfterMinutes = request.WarnAfterMinutes,
            KitchenLateAfterMinutes = request.LateAfterMinutes,
        });
        await _restaurants.UpdateAsync(restaurant, cancellationToken);

        // A category deleted while the settings were open is dropped rather than refused.
        var known = (await _categories.GetByRestaurantAsync(request.RestaurantId, cancellationToken))
            .Select(c => c.Id).ToHashSet();
        var current = await _stations.GetByRestaurantAsync(request.RestaurantId, cancellationToken);
        var saved = new List<KitchenStation>();

        foreach (var (input, position) in request.Stations.Select((s, i) => (s, i)))
        {
            var categoryIds = input.CategoryIds.Where(known.Contains);
            if (current.FirstOrDefault(s => s.Id == input.Id) is { } existing)
            {
                existing.Update(input.Name, position, categoryIds);
                saved.Add(existing);
            }
            else
            {
                saved.Add(await _stations.AddAsync(
                    KitchenStation.Create(restaurant.TenantId, request.RestaurantId, input.Name, position, categoryIds),
                    cancellationToken));
            }
        }

        foreach (var removed in current.Except(saved)) await _stations.DeleteAsync(removed, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return KitchenSettingsDto.From(restaurant, saved);
    }
}
