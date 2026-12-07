using MediatR;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Common.Behaviors;

public sealed class TransactionBehavior<TRequest, TResponse> : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private readonly IUnitOfWork _unitOfWork;

    public TransactionBehavior(IUnitOfWork unitOfWork)
        => _unitOfWork = unitOfWork;

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        // Only wrap commands in an explicit DB transaction
        if (request is not IBaseCommand)
            return await next();

        return await _unitOfWork.ExecuteInTransactionAsync(_ => next(), cancellationToken);
    }
}
