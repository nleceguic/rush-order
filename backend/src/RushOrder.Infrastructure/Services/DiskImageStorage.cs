using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Infrastructure.Services;

/// <summary>Keeps pictures in a folder of the server, which the API serves under
/// <see cref="RequestPath"/>. The folder has to be a persistent volume in production.</summary>
public sealed class DiskImageStorage : IImageStorage
{
    /// <summary>Under /api so it goes through the same proxies as the rest of the API.</summary>
    public const string RequestPath = "/api/v1/media";

    public DiskImageStorage(IConfiguration configuration, IHostEnvironment environment)
    {
        Root = Path.GetFullPath(Path.Combine(environment.ContentRootPath, configuration["Media:Path"] ?? "media"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public async Task<string> SaveAsync(Guid tenantId, byte[] content, string extension, CancellationToken cancellationToken = default)
    {
        var folder = tenantId.ToString("N");
        Directory.CreateDirectory(Path.Combine(Root, folder));

        // A new name every time, so browsers can keep a picture forever.
        var name = $"{Guid.NewGuid():N}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(Root, folder, name), content, cancellationToken);
        return $"{RequestPath}/{folder}/{name}";
    }
}
