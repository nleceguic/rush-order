using FluentValidation;
using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.TableServiceRequests.DTOs;

namespace RushOrder.Application.TableServiceRequests.Commands;

public record AcknowledgeTableServiceRequestCommand(Guid RequestId) : ICommand<TableServiceRequestDto>;

public sealed class AcknowledgeTableServiceRequestCommandValidator
    : AbstractValidator<AcknowledgeTableServiceRequestCommand>
{
    public AcknowledgeTableServiceRequestCommandValidator()
        => RuleFor(x => x.RequestId).NotEmpty();
}

public sealed class AcknowledgeTableServiceRequestCommandHandler
    : IRequestHandler<AcknowledgeTableServiceRequestCommand, TableServiceRequestDto>
{
    private readonly StaffServiceRequestUpdater _updater;

    public AcknowledgeTableServiceRequestCommandHandler(
        ITableServiceRequestRepository requests,
        ITableRepository tables,
        ICurrentUserService currentUser,
        IUnitOfWork unitOfWork)
        => _updater = new StaffServiceRequestUpdater(requests, tables, currentUser, unitOfWork);

    public Task<TableServiceRequestDto> Handle(
        AcknowledgeTableServiceRequestCommand request,
        CancellationToken cancellationToken)
        => _updater.UpdateAsync(
            request.RequestId,
            (serviceRequest, staffUserId) => serviceRequest.Acknowledge(staffUserId),
            cancellationToken);
}
