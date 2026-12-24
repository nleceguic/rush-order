using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Storage;

namespace RushOrder.Desktop.Core.Session;

/// <summary>A shift kept open across the restart that installs an update: who was signed in on
/// which terminal, and the refresh token that reopens their session.</summary>
public sealed record ShiftResume(Guid TerminalId, UserInfo User, string RefreshToken, DateTimeOffset SavedAt);

/// <summary>Holds at most one <see cref="ShiftResume"/> in a <see cref="ProtectedFile"/>. It is
/// read once: <see cref="Take"/> deletes it, so a token on disk never outlives the next start.</summary>
public sealed class ShiftResumeStore
{
    public const string FileName = "shift-resume.dat";

    private readonly ProtectedFile _file;
    private readonly ILogger<ShiftResumeStore> _logger;

    public ShiftResumeStore(AppDataPaths paths, ILogger<ShiftResumeStore> logger)
    {
        _file = new ProtectedFile(Path.Combine(paths.Root, FileName), "RushOrder.Desktop.ShiftResume.v1");
        _logger = logger;
    }

    public void Save(ShiftResume resume) => _file.Write(JsonSerializer.SerializeToUtf8Bytes(resume));

    /// <summary>The saved shift, removed from disk; null when there is none or it cannot be read.</summary>
    public ShiftResume? Take()
    {
        if (!_file.Exists) return null;
        try
        {
            return JsonSerializer.Deserialize<ShiftResume>(_file.Read());
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or IOException)
        {
            _logger.LogWarning(ex, "The shift saved at {Path} could not be read", _file.Path);
            return null;
        }
        finally
        {
            Clear();
        }
    }

    public void Clear()
    {
        try
        {
            _file.Delete();
        }
        catch (IOException ex)
        {
            _logger.LogWarning(ex, "The shift saved at {Path} could not be deleted", _file.Path);
        }
    }
}
