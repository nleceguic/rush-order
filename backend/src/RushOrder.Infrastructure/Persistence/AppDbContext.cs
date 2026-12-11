using System.Runtime.ExceptionServices;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Domain.Common;
using RushOrder.Domain.Entities;

namespace RushOrder.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext, IUnitOfWork
{
    private readonly ICurrentTenantService _currentTenant;
    private readonly IMediator _mediator;
    private readonly AfterCommitActions _afterCommit;
    private IDbContextTransaction? _currentTransaction;

    public AppDbContext(
        DbContextOptions<AppDbContext> options,
        ICurrentTenantService currentTenant,
        IMediator mediator,
        AfterCommitActions afterCommit) : base(options)
    {
        _currentTenant = currentTenant;
        _mediator = mediator;
        _afterCommit = afterCommit;
    }

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<Plan> Plans => Set<Plan>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Restaurant> Restaurants => Set<Restaurant>();
    public DbSet<Table> Tables => Set<Table>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Reservation> Reservations => Set<Reservation>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<ProductPairingRule> ProductPairingRules => Set<ProductPairingRule>();
    public DbSet<Experiment> Experiments => Set<Experiment>();
    public DbSet<ExperimentResult> ExperimentResults => Set<ExperimentResult>();
    public DbSet<OrderStatusHistory> OrderStatusHistories => Set<OrderStatusHistory>();
    public DbSet<OrderRating> OrderRatings => Set<OrderRating>();
    public DbSet<DemandForecast> DemandForecasts => Set<DemandForecast>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<TableServiceRequest> TableServiceRequests => Set<TableServiceRequest>();
    public DbSet<Terminal> Terminals => Set<Terminal>();
    public DbSet<KitchenStation> KitchenStations => Set<KitchenStation>();
    public DbSet<OrderPushSubscription> OrderPushSubscriptions => Set<OrderPushSubscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        modelBuilder.Entity<Restaurant>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Table>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<User>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Customer>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Order>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Product>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Category>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId && !e.IsDeleted);
        modelBuilder.Entity<Payment>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Reservation>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<ProductPairingRule>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Experiment>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<ExperimentResult>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<OrderStatusHistory>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<OrderRating>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<DemandForecast>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Promotion>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<TableServiceRequest>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<Terminal>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<KitchenStation>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
        modelBuilder.Entity<OrderPushSubscription>().HasQueryFilter(e => e.TenantId == _currentTenant.TenantId);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        // Dispatch first: handlers may add entities (e.g. order status history) that
        // ride along in this save and need audit fields too.
        await DispatchDomainEventsAsync(cancellationToken);
        SetAuditFields();
        var written = await base.SaveChangesAsync(cancellationToken);

        // Inside a transaction the changes are not visible yet; they run once it commits.
        if (_currentTransaction is null)
            await _afterCommit.RunAsync();

        return written;
    }

    private void SetAuditFields()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in ChangeTracker.Entries<BaseEntity>())
        {
            if (entry.State == EntityState.Added)
                entry.Property(nameof(BaseEntity.UpdatedAt)).CurrentValue = now;
            else if (entry.State == EntityState.Modified)
                entry.Property(nameof(BaseEntity.UpdatedAt)).CurrentValue = now;
        }

        foreach (var entry in ChangeTracker.Entries<TenantEntity>())
        {
            if (entry.State == EntityState.Added && _currentTenant.TenantId.HasValue)
            {
                var current = (Guid)entry.Property(nameof(TenantEntity.TenantId)).CurrentValue!;
                if (current == Guid.Empty)
                    entry.Property(nameof(TenantEntity.TenantId)).CurrentValue = _currentTenant.TenantId.Value;
            }
        }
    }

    private async Task DispatchDomainEventsAsync(CancellationToken cancellationToken)
    {
        // Handlers may change other entities, which raise events of their own (paying an order
        // resolves the table's bill request), so keep going until nothing is left to publish.
        while (true)
        {
            var entities = ChangeTracker
                .Entries<BaseEntity>()
                .Where(e => e.Entity.DomainEvents.Count > 0)
                .Select(e => e.Entity)
                .ToList();

            if (entities.Count == 0) return;

            var domainEvents = entities.SelectMany(e => e.DomainEvents).ToList();
            entities.ForEach(e => e.ClearDomainEvents());

            foreach (var domainEvent in domainEvents)
                await _mediator.Publish((object)domainEvent, cancellationToken);
        }
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(
        Func<CancellationToken, Task<TResult>> operation,
        CancellationToken cancellationToken = default)
    {
        if (_currentTransaction is not null)
            throw new InvalidOperationException("A transaction is already in progress.");

        // The retrying strategy refuses transactions opened outside it, because after a
        // transient failure it can only replay the whole unit. A replay starts from a clean
        // change tracker so nothing from the failed attempt is saved twice.
        var strategy = Database.CreateExecutionStrategy();
        var attempt = 0;

        var (result, committedFailure) = await strategy.ExecuteAsync(async ct =>
        {
            if (attempt++ > 0)
                ChangeTracker.Clear();

            _currentTransaction = await Database.BeginTransactionAsync(ct);
            try
            {
                TResult? value = default;
                CommittedBusinessRuleException? failure = null;
                try
                {
                    value = await operation(ct);
                }
                catch (CommittedBusinessRuleException ex)
                {
                    failure = ex;
                }

                await SaveChangesAsync(ct);
                await _currentTransaction.CommitAsync(ct);
                return (value, failure);
            }
            catch
            {
                _afterCommit.Clear();
                throw;
            }
            finally
            {
                await _currentTransaction.DisposeAsync();
                _currentTransaction = null;
            }
        }, cancellationToken);

        await _afterCommit.RunAsync();

        if (committedFailure is not null)
            ExceptionDispatchInfo.Throw(committedFailure);

        return result!;
    }
}
