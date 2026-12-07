using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Domain.Entities;
using RushOrder.Domain.Enums;

namespace RushOrder.Application.TableServiceRequests.Commands;

public record CreateTableServiceRequestCommand(
    Guid TableId,
    TableServiceRequestType Type) : ICommand<CreateTableServiceRequestResult>;

public sealed class CreateTableServiceRequestCommandValidator
    : AbstractValidator<CreateTableServiceRequestCommand>
{
    public CreateTableServiceRequestCommandValidator()
    {
        RuleFor(x => x.TableId).NotEmpty().WithMessage("TableId is required.");
        RuleFor(x => x.Type).IsInEnum();
    }
}

public sealed class CreateTableServiceRequestCommandHandler
    : IRequestHandler<CreateTableServiceRequestCommand, CreateTableServiceRequestResult>
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly ITableRepository _tables;
    private readonly ICurrentTenantService _tenantService;
    private readonly IQrSessionContext _session;
    private readonly IUnitOfWork _unitOfWork;

    public CreateTableServiceRequestCommandHandler(
        ITableServiceRequestRepository requests,
        ITableRepository tables,
        ICurrentTenantService tenantService,
        IQrSessionContext session,
        IUnitOfWork unitOfWork)
    {
        _requests = requests;
        _tables = tables;
        _tenantService = tenantService;
        _session = session;
        _unitOfWork = unitOfWork;
    }

    public async Task<CreateTableServiceRequestResult> Handle(
        CreateTableServiceRequestCommand request,
        CancellationToken cancellationToken)
    {
        var tenantId = _tenantService.TenantId
            ?? throw new UnauthorizedAccessException("Creating a service request requires a tenant.");

        if (!_session.CanAccessTable(request.TableId))
            throw new ForbiddenAccessException("The table session was issued for a different table.");

        var table = await _tables.GetByIdPublicAsync(request.TableId, cancellationToken);
        if (table is null || table.TenantId != tenantId)
            throw new NotFoundException(nameof(Table), request.TableId);

        // A guest tapping the button again, or two guests at the same table, must not stack
        // duplicate alerts on the staff screen: they all get the request that is still open.
        var open = await _requests.GetOpenByTableAsync(tenantId, table.Id, request.Type, cancellationToken);
        if (open is not null)
            return new CreateTableServiceRequestResult(TableServiceRequestDto.From(open, table.Name), Created: false);

        var serviceRequest = TableServiceRequest.Create(tenantId, table.RestaurantId, table.Id, request.Type);
        await _requests.AddAsync(serviceRequest, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return new CreateTableServiceRequestResult(TableServiceRequestDto.From(serviceRequest, table.Name), Created: true);
    }
}
