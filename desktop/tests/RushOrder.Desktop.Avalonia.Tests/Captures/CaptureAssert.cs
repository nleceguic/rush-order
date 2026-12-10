using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace RushOrder.Desktop.Avalonia.Tests.Captures;

/// <summary>Compares a region of a rendered frame with a reference PNG, pixel by pixel in RGBA.
///
/// References live in Captures/Baselines/{os}/ because text rasterises differently on Windows
/// and Linux. A missing or different image fails the test and leaves the actual image (and a
/// diff with changed pixels in magenta) under the test output's captures folder. To accept new
/// images, run the tests with RUSH_UPDATE_CAPTURES=1: they are written into the source tree.</summary>
internal static class CaptureAssert
{
    // Anti-aliasing can move a channel by a step or two between runs on the same machine.
    private const int ChannelTolerance = 6;
    private const double MaxDifferentPixelRatio = 0.0005;

    public static string Platform =>
        OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    public static void Matches(WriteableBitmap frame, PixelRect region, string name)
    {
        var actual = Crop(frame, region);
        var outputDir = Path.Combine(AppContext.BaseDirectory, "captures");
        Directory.CreateDirectory(outputDir);

        if (Environment.GetEnvironmentVariable("RUSH_UPDATE_CAPTURES") == "1")
        {
            var target = Path.Combine(SourceBaselineDir(), $"{name}.png");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            Save(actual, target);
            return;
        }

        var baselinePath = Path.Combine(AppContext.BaseDirectory, "Captures", "Baselines", Platform, $"{name}.png");
        var actualPath = Path.Combine(outputDir, $"{name}.actual.png");
        if (!File.Exists(baselinePath))
        {
            Save(actual, actualPath);
            throw new CaptureMismatchException(
                $"No reference image for '{name}' on {Platform}. Actual saved to {actualPath}; " +
                "run with RUSH_UPDATE_CAPTURES=1 to accept it.");
        }

        var expected = Read(baselinePath);
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            Save(actual, actualPath);
            throw new CaptureMismatchException(
                $"'{name}' is {actual.Width}×{actual.Height}, the reference is {expected.Width}×{expected.Height}. " +
                $"Actual saved to {actualPath}.");
        }

        var diff = new byte[actual.Pixels.Length];
        var different = 0;
        for (var i = 0; i < actual.Pixels.Length; i += 4)
        {
            var changed = false;
            for (var c = 0; c < 4; c++)
            {
                if (Math.Abs(actual.Pixels[i + c] - expected.Pixels[i + c]) > ChannelTolerance) changed = true;
            }
            if (changed)
            {
                different++;
                diff[i] = 255; diff[i + 1] = 0; diff[i + 2] = 255; diff[i + 3] = 255; // magenta
            }
            else
            {
                // Faded copy of the expected image so the changed pixels stand out.
                diff[i] = (byte)(expected.Pixels[i] / 3);
                diff[i + 1] = (byte)(expected.Pixels[i + 1] / 3);
                diff[i + 2] = (byte)(expected.Pixels[i + 2] / 3);
                diff[i + 3] = 255;
            }
        }

        var ratio = different / (double)(actual.Width * actual.Height);
        if (ratio > MaxDifferentPixelRatio)
        {
            Save(actual, actualPath);
            var diffPath = Path.Combine(outputDir, $"{name}.diff.png");
            Save(actual with { Pixels = diff }, diffPath);
            throw new CaptureMismatchException(
                $"'{name}' differs from its reference in {different} pixels ({ratio:P2}). " +
                $"Actual: {actualPath}. Diff: {diffPath}.");
        }
    }

    private sealed record Image(int Width, int Height, byte[] Pixels);

    private static Image Crop(WriteableBitmap frame, PixelRect region)
    {
        using var fb = frame.Lock();
        var swapRedBlue = IsBgra(fb.Format);
        var bounds = new PixelRect(0, 0, fb.Size.Width, fb.Size.Height);
        if (!bounds.Contains(region))
        {
            throw new ArgumentOutOfRangeException(nameof(region), $"{region} is outside the {fb.Size} frame.");
        }
        var pixels = new byte[region.Width * region.Height * 4];
        unsafe
        {
            for (var y = 0; y < region.Height; y++)
            {
                var source = new ReadOnlySpan<byte>(
                    (byte*)fb.Address + (region.Y + y) * fb.RowBytes + region.X * 4, region.Width * 4);
                source.CopyTo(pixels.AsSpan(y * region.Width * 4));
            }
        }
        if (swapRedBlue)
        {
            for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
        }
        return new Image(region.Width, region.Height, pixels);
    }

    private static Image Read(string path)
    {
        using var stream = File.OpenRead(path);
        using var bitmap = WriteableBitmap.Decode(stream);
        return Crop(bitmap, new PixelRect(bitmap.PixelSize));
    }

    private static void Save(Image image, string path)
    {
        using var bitmap = new WriteableBitmap(
            new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Premul);
        using (var fb = bitmap.Lock())
        {
            unsafe
            {
                for (var y = 0; y < image.Height; y++)
                {
                    image.Pixels.AsSpan(y * image.Width * 4, image.Width * 4)
                        .CopyTo(new Span<byte>((byte*)fb.Address + y * fb.RowBytes, image.Width * 4));
                }
            }
        }
        bitmap.Save(path, new PngBitmapEncoderOptions());
    }

    // Headless frames are RGBA and decoded PNGs may come back BGRA; pixels are compared as RGBA.
    private static bool IsBgra(PixelFormat format)
    {
        if (format == PixelFormat.Bgra8888) return true;
        if (format == PixelFormat.Rgba8888) return false;
        throw new NotSupportedException($"Captures are compared as 32-bit RGBA; this image is {format}.");
    }

    // bin/{Configuration}/{tfm}/ → the project folder, found by its .csproj.
    private static string SourceBaselineDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && dir.GetFiles("*.csproj").Length == 0) dir = dir.Parent;
        if (dir is null) throw new DirectoryNotFoundException("Could not find the test project folder.");
        return Path.Combine(dir.FullName, "Captures", "Baselines", Platform);
    }
}

internal sealed class CaptureMismatchException(string message) : Exception(message);
