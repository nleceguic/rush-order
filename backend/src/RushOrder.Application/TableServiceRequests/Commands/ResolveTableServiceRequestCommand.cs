using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;

namespace RushOrder.Application.TableServiceRequests.Commands;

public record ResolveTableServiceRequestCommand(Guid RequestId) : ICommand<TableServiceRequestDto>;

public sealed class ResolveTableServiceRequestCommandValidator
    : AbstractValidator<ResolveTableServiceRequestCommand>
{
    public ResolveTableServiceRequestCommandValidator()
        => RuleFor(x => x.RequestId).NotEmpty();
}

public sealed class ResolveTableServiceRequestCommandHandler
    : IRequestHandler<ResolveTableServiceRequestCommand, TableServiceRequestDto>
{
    private readonly StaffServiceRequestUpdater _updater;

    public ResolveTableServiceRequestCommandHandler(
        ITableServiceRequestRepository requests,
        ITableRepository tables,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
        => _updater = new StaffServiceRequestUpdater(requests, tables, currentUser, unitOfWork);

    public Task<TableServiceRequestDto> Handle(
        ResolveTableServiceRequestCommand request,
        CancellationToken cancellationToken)
        => _updater.UpdateAsync(
            request.RequestId,
            (serviceRequest, staffUserId) => serviceRequest.Resolve(staffUserId),
            cancellationToken);
}
