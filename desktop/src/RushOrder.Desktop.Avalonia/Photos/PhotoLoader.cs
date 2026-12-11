using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Microsoft.Extensions.Logging;

namespace RushOrder.Desktop.Avalonia.Photos;

/// <summary>Reads the dishes' photos. A photo's address never changes content, so each one is read
/// once per shift. It uses a client of its own: a dish may point at another site, which must not
/// be sent the staff's token.</summary>
public sealed class PhotoLoader
{
    public const string HttpClientName = "photos";

    // A whole category appears at once; the API has orders to answer meanwhile.
    private const int MaxParallel = 4;

    private readonly HttpClient _http;
    private readonly ILogger<PhotoLoader> _logger;
    private readonly SemaphoreSlim _slots = new(MaxParallel);
    private readonly ConcurrentDictionary<(string Url, int Width), Task<Bitmap?>> _photos = new();

    public PhotoLoader(HttpClient http, ILogger<PhotoLoader> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <param name="url">A full address or a path on the API.</param>
    /// <param name="width">In pixels; a dish's photo can be far larger than it is drawn.</param>
    /// <returns>Null when there is no photo or it cannot be read.</returns>
    public async Task<Bitmap?> LoadAsync(string? url, int width)
    {
        if (string.IsNullOrWhiteSpace(url)) return null;
        var photo = await _photos.GetOrAdd((url, width), key => ReadAsync(key.Url, key.Width));
        // A photo that could not be read is tried again the next time it is asked for.
        if (photo is null) _photos.TryRemove((url, width), out _);
        return photo;
    }

    private async Task<Bitmap?> ReadAsync(string url, int width)
    {
        await _slots.WaitAsync();
        try
        {
            var bytes = await _http.GetByteArrayAsync(url);
            return await Task.Run(() => Decode(bytes, width));
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Could not read the photo {Url}: {Reason}", url, ex.Message);
            return null;
        }
        finally
        {
            _slots.Release();
        }
    }

    /// <summary>Throws when the bytes are not an image.</summary>
    public static Bitmap Decode(byte[] bytes, int width)
    {
        using var stream = new MemoryStream(bytes);
        return Bitmap.DecodeToWidth(stream, width);
    }
}
