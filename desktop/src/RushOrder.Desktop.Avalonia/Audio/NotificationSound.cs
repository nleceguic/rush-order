using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Storage;

namespace RushOrder.Desktop.Avalonia.Audio;

public interface INotificationSound
{
    /// <summary>Sounds a new order without waiting for it to finish.</summary>
    /// <param name="volume">From 0, silent, to 100.</param>
    void PlayNewOrder(int volume);
}

/// <summary>Plays the new order beep with what each system already has: the Windows multimedia
/// library, or the first of PulseAudio, PipeWire and ALSA's players found on Linux.</summary>
public sealed class NotificationSound : INotificationSound
{
    private static readonly string[] LinuxPlayers = ["paplay", "pw-play", "aplay"];

    private readonly AppDataPaths _paths;
    private readonly ILogger<NotificationSound> _logger;
    private readonly Lock _playing = new();

    public NotificationSound(AppDataPaths paths, ILogger<NotificationSound> logger)
    {
        _paths = paths;
        _logger = logger;
    }

    public void PlayNewOrder(int volume)
    {
        if (volume <= 0) return;
        _ = Task.Run(() =>
        {
            // One at a time: two orders arriving together are two beeps, not a louder one.
            lock (_playing)
            {
                try
                {
                    var wav = BeepWav.NewOrder(volume);
                    if (OperatingSystem.IsWindows()) PlayOnWindows(wav);
                    else PlayOnLinux(wav);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "The new order sound could not be played");
                }
            }
        });
    }

    private void PlayOnWindows(byte[] wav)
    {
        const uint memory = 0x0004, noDefault = 0x0002;
        if (!PlaySound(wav, IntPtr.Zero, memory | noDefault))
            _logger.LogWarning("Windows refused to play the new order sound");
    }

    private void PlayOnLinux(byte[] wav)
    {
        var file = Path.Combine(_paths.Root, "new-order.wav");
        File.WriteAllBytes(file, wav);
        foreach (var player in LinuxPlayers)
        {
            try
            {
                var start = new ProcessStartInfo(player) { UseShellExecute = false };
                start.ArgumentList.Add(file);
                using var process = Process.Start(start);
                if (process is null) continue;
                process.WaitForExit(TimeSpan.FromSeconds(5));
                if (process is { HasExited: true, ExitCode: 0 }) return;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // Not installed; try the next one.
            }
        }
        _logger.LogWarning("No audio player worked: tried {Players}", string.Join(", ", LinuxPlayers));
    }

    [DllImport("winmm.dll", EntryPoint = "PlaySoundW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PlaySound(byte[] sound, IntPtr module, uint flags);
}

/// <summary>The beep as a WAV file in memory: a short 880 Hz tone, faded at both ends so it does not click.</summary>
internal static class BeepWav
{
    private const int SampleRate = 44100;
    private const int Frequency = 880;
    private const int DurationMs = 180;
    private const int FadeSamples = SampleRate / 100;
    private const double FullAmplitude = 28000;

    public static byte[] NewOrder(int volume)
    {
        var amplitude = FullAmplitude * Math.Clamp(volume, 0, 100) / 100;
        var count = SampleRate * DurationMs / 1000;
        var dataSize = count * sizeof(short);

        using var stream = new MemoryStream(44 + dataSize);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(36 + dataSize);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((short)1); // PCM
        writer.Write((short)1); // mono
        writer.Write(SampleRate);
        writer.Write(SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8);
        writer.Write(dataSize);
        for (var i = 0; i < count; i++)
        {
            var fade = Math.Min(1.0, Math.Min(i, count - 1 - i) / (double)FadeSamples);
            writer.Write((short)(Math.Sin(2 * Math.PI * Frequency * i / SampleRate) * fade * amplitude));
        }
        return stream.ToArray();
    }
}
