using MediatR;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Products.DTOs;

namespace RushOrder.Application.Products.Queries;

public record GetProductByIdQuery(Guid ProductId) : IQuery<ProductDetailDto?>;

public sealed class GetProductByIdQueryHandler : IRequestHandler<GetProductByIdQuery, ProductDetailDto?>
{
    private readonly IProductRepository _productRepository;

    public GetProductByIdQueryHandler(IProductRepository productRepository)
        => _productRepository = productRepository;

    public async Task<ProductDetailDto?> Handle(GetProductByIdQuery request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByIdAsync(request.ProductId, cancellationToken);
        return product is null ? null : ProductDetailDto.From(product);
    }
}

/// <summary>Every dish with its options, hidden and sold-out ones too: what a terminal keeps to take
/// orders without a connection.</summary>
public record GetProductDetailsQuery(Guid RestaurantId) : IQuery<IReadOnlyList<ProductDetailDto>>;

public sealed class GetProductDetailsQueryHandler : IRequestHandler<GetProductDetailsQuery, IReadOnlyList<ProductDetailDto>>
{
    private readonly IProductRepository _productRepository;

    public GetProductDetailsQueryHandler(IProductRepository productRepository) => _productRepository = productRepository;

    public async Task<IReadOnlyList<ProductDetailDto>> Handle(GetProductDetailsQuery request, CancellationToken cancellationToken) =>
        (await _productRepository.GetByRestaurantAsync(request.RestaurantId, onlyAvailable: false, cancellationToken))
            .Select(ProductDetailDto.From)
            .ToList();
}
