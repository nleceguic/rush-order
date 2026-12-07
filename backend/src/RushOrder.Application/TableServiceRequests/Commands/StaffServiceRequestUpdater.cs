using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;
using RushOrder.Domain.Entities;

namespace RushOrder.Application.TableServiceRequests.Commands;

/// <summary>Loads a request of the caller's tenant, applies a staff transition and saves it.</summary>
internal sealed class StaffServiceRequestUpdater
{
    private readonly ITableServiceRequestRepository _requests;
    private readonly ITableRepository _tables;
    private readonly ICurrentUserService _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public StaffServiceRequestUpdater(
        ITableServiceRequestRepository requests,
        ITableRepository tables,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
    {
        _requests = requests;
        _tables = tables;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    public async Task<TableServiceRequestDto> UpdateAsync(
        Guid requestId,
        Action<TableServiceRequest, Guid> transition,
        CancellationToken cancellationToken)
    {
        var staffUserId = _currentUser.UserId
            ?? throw new UnauthorizedAccessException("Only staff can update a service request.");

        // The tenant query filter hides other tenants' requests, so they read as not found.
        var serviceRequest = await _requests.GetByIdAsync(requestId, cancellationToken)
            ?? throw new NotFoundException(nameof(TableServiceRequest), requestId);

        try
        {
            transition(serviceRequest, staffUserId);
        }
        catch (InvalidOperationException ex)
        {
            throw new BusinessRuleException(ex.Message);
        }

        await _unitOfWork.SaveChangesAsync(cancellationToken);

        var table = await _tables.GetByIdPublicAsync(serviceRequest.TableId, cancellationToken);
        return TableServiceRequestDto.From(serviceRequest, table?.Name ?? string.Empty);
    }
}
