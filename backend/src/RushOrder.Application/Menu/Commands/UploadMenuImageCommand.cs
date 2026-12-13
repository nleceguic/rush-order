using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Menu.Commands;

public record UploadMenuImageCommand(byte[] Content) : ICommand<string>;

public sealed class UploadMenuImageCommandHandler : IRequestHandler<UploadMenuImageCommand, string>
{
    public const int MaxBytes = 5 * 1024 * 1024;

    private readonly IImageStorage _storage;
    private readonly ICurrentTenantService _tenant;
    private readonly IDemoMode _demo;

    public UploadMenuImageCommandHandler(IImageStorage storage, ICurrentTenantService tenant, IDemoMode demo)
    {
        _storage = storage;
        _tenant = tenant;
        _demo = demo;
    }

    public async Task<string> Handle(UploadMenuImageCommand request, CancellationToken cancellationToken)
    {
        var tenantId = _tenant.TenantId
            ?? throw new UnauthorizedAccessException("Tenant context is required.");

        // Anyone can sign in to the demo as its owner, and photos outlive the nightly reset: they
        // would pile up on the server's disk.
        if (_demo.Enabled && tenantId == _demo.TenantId)
            throw new ForbiddenAccessException("Photos cannot be uploaded in the public demo.");

        if (request.Content.Length > MaxBytes)
            throw new BusinessRuleException("The image is larger than 5 MB.", "image.too_large");
        var extension = ExtensionOf(request.Content)
            ?? throw new BusinessRuleException("The image must be a JPG, PNG or WebP.", "image.unsupported");

        return await _storage.SaveAsync(tenantId, request.Content, extension, cancellationToken);
    }

    // Read from the content: a file's name and declared type are the sender's word.
    private static string? ExtensionOf(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ".jpg";
        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ".png";
        if (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        return null;
    }
}
