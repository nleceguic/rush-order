using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RushOrder.API.IntegrationTests.Infrastructure;
using RushOrder.Application.Auth.Commands;
using RushOrder.Application.Common.Behaviors;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Events;
using RushOrder.Infrastructure.Persistence;

namespace RushOrder.API.IntegrationTests.Pipeline;

public sealed class ApplicationPipelineTests : IntegrationTestBase
{
    public ApplicationPipelineTests(ApiFactory factory) : base(factory) { }

    [Fact]
    public void Commands_RunThroughLoggingValidationAndTransaction_InThatOrder()
    {
        using var scope = Factory.Services.CreateScope();

        var behaviors = scope.ServiceProvider
            .GetServices<IPipelineBehavior<SetOwnPinCommand, Unit>>()
            .Select(b => b.GetType().GetGenericTypeDefinition());

        behaviors.Should().Equal(
            typeof(LoggingBehavior<,>), typeof(ValidationBehavior<,>), typeof(TransactionBehavior<,>));
    }

    [Fact]
    public void DomainEventHandlers_AreRegisteredOnce()
    {
        using var scope = Factory.Services.CreateScope();

        var handlers = scope.ServiceProvider
            .GetServices<INotificationHandler<OrderStatusChangedEvent>>()
            .Select(h => h.GetType())
            .ToList();

        handlers.Should().NotBeEmpty().And.OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task InvalidCommands_AreRejectedWith400BeforeTheHandlerRuns()
    {
        var owner = await Auth.GetOwnerClientAsync();
        var restaurantId = await WithDbAsync(db => db.Restaurants.IgnoreQueryFilters().Select(r => r.Id).FirstAsync());

        var response = await owner.PostAsJsonAsync(
            "/api/v1/terminals", new { restaurantId, name = new string('x', Terminal.MaxNameLength + 1) });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task AFailingUnitOfWork_LeavesNothingBehind()
    {
        var name = $"rolled-back-{Guid.NewGuid():N}";

        var act = () => InTransactionAsync(async db =>
        {
            await AddTerminalAsync(db, name);
            await db.SaveChangesAsync();
            throw new BusinessRuleException("fails after saving");
        });

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await TerminalExistsAsync(name)).Should().BeFalse();
    }

    [Fact]
    public async Task ACommittedRuleViolation_KeepsItsChanges_AndStillFails()
    {
        var name = $"kept-{Guid.NewGuid():N}";

        var act = () => InTransactionAsync(async db =>
        {
            await AddTerminalAsync(db, name);
            throw new CommittedBusinessRuleException("recorded, then refused");
        });

        await act.Should().ThrowAsync<CommittedBusinessRuleException>().WithMessage("recorded, then refused");
        (await TerminalExistsAsync(name)).Should().BeTrue();
    }

    private async Task InTransactionAsync(Func<AppDbContext, Task> work)
    {
        using var scope = Factory.Services.CreateScope();
        // The unit of work is the request's own context, as rushorder_app: bound to a tenant first.
        var tenantId = (await Factory.CreateOwnerDbContext(scope).Restaurants.IgnoreQueryFilters().FirstAsync()).TenantId;
        scope.ServiceProvider.GetRequiredService<ICurrentTenantService>().BindTenant(tenantId);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        await scope.ServiceProvider.GetRequiredService<IUnitOfWork>()
            .ExecuteInTransactionAsync(async _ => { await work(db); return true; });
    }

    private static async Task AddTerminalAsync(AppDbContext db, string name)
    {
        var restaurant = await db.Restaurants.IgnoreQueryFilters().FirstAsync();
        var ownerId = await db.Users.IgnoreQueryFilters().Where(u => u.TenantId == restaurant.TenantId).Select(u => u.Id).FirstAsync();
        db.Terminals.Add(Terminal.Pair(restaurant.TenantId, restaurant.Id, name, Terminal.HashToken(name), ownerId));
    }

    private Task<bool> TerminalExistsAsync(string name)
        => WithDbAsync(db => db.Terminals.IgnoreQueryFilters().AnyAsync(t => t.Name == name));

    private async Task<T> WithDbAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();
        return await query(Factory.CreateOwnerDbContext(scope));
    }
}
