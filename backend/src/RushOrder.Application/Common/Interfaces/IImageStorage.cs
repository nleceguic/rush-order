namespace RushOrder.Application.Common.Interfaces;

/// <summary>Keeps the pictures staff upload and says where the browser can read them.</summary>
public interface IImageStorage
{
    /// <param name="extension">With its dot, such as ".jpg".</param>
    /// <returns>The picture's path on the API's own address.</returns>
    Task<string> SaveAsync(Guid tenantId, byte[] content, string extension, CancellationToken cancellationToken = default);
}
