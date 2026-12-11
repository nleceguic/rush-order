using System.Globalization;
using RushOrder.Desktop.Avalonia.ViewModels.Orders;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Avalonia.ViewModels.Menu;

/// <summary>How the menu screen names and reads what staff type.</summary>
public static class MenuFormat
{
    public const int MaxStock = 99_999;
    public const int MaxPhotoBytes = 5 * 1024 * 1024;

    /// <summary>The API's tags with their names on screen.</summary>
    public static readonly IReadOnlyList<(string Id, string Label)> Tags =
    [
        ("Popular", "Popular"), ("Recommended", "Recomendado"), ("New", "Nuevo"), ("Vegetarian", "Vegetariano"),
        ("Vegan", "Vegano"), ("GlutenFree", "Sin gluten"), ("Spicy", "Picante"),
    ];

    /// <summary>The fourteen allergens EU law requires on a menu. The other spellings are the ones
    /// the customer app reads as the same allergen.</summary>
    public static readonly IReadOnlyList<(string Name, string[] Spellings)> Allergens =
    [
        ("Gluten", []),
        ("Crustáceos", ["crustaceo", "crustaceans"]),
        ("Huevos", ["huevo", "egg", "eggs"]),
        ("Pescado", ["fish"]),
        ("Cacahuetes", ["cacahuete", "mani", "peanut", "peanuts"]),
        ("Soja", ["soy", "soya", "soybeans"]),
        ("Lácteos", ["leche", "lactosa", "milk", "dairy"]),
        ("Frutos secos", ["frutos de cascara", "nuts"]),
        ("Apio", ["celery"]),
        ("Mostaza", ["mustard"]),
        ("Sésamo", ["sesame"]),
        ("Sulfitos", ["sulphites", "sulfites"]),
        ("Altramuces", ["altramuz", "lupin"]),
        ("Moluscos", ["molluscs"]),
    ];

    public static string TagLabel(string id) => Tags.FirstOrDefault(t => t.Id == id).Label ?? id;

    public static string Dishes(int count) => count == 1 ? "1 plato" : $"{count} platos";

    public static string Stock(int? quantity) => quantity?.ToString(CultureInfo.InvariantCulture) ?? "";

    /// <summary>Reads a stock typed by hand; an empty box means it is not counted.</summary>
    /// <returns>False when the text is neither.</returns>
    public static bool TryParseStock(string? text, out int? quantity)
    {
        quantity = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var typed) || typed > MaxStock)
            return false;
        quantity = typed;
        return true;
    }

    /// <summary>An amount as it is typed: "12,50".</summary>
    public static string Amount(decimal amount) => amount.ToString("0.00", AppCulture.Spanish);

    public static string Explain(ApiError error) => error.Code switch
    {
        "image.too_large" => PhotoTooLarge,
        "image.unsupported" => PhotoUnsupported,
        _ when error.StatusCode == 413 => PhotoTooLarge,
        _ when error.Kind == ApiErrorKind.NotFound => "Ya no está en la carta: alguien lo ha quitado.",
        _ => OrderFormat.Explain(error),
    };

    public const string PhotoTooLarge = "La foto ocupa más de 5 MB. Elige una más pequeña.";
    public const string PhotoUnsupported = "La foto tiene que ser JPG, PNG o WebP.";

    /// <summary>The formats the API takes, told by the first bytes as the API does.</summary>
    public static bool IsPhoto(ReadOnlySpan<byte> content) =>
        content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])
        || content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])
        || (content.Length >= 12 && content.StartsWith("RIFF"u8) && content[8..12].SequenceEqual("WEBP"u8));
}
