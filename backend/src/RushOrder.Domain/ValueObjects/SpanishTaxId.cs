namespace RushOrder.Domain.ValueObjects;

/// <summary>A Spanish tax id: the NIF of a person (DNI or NIE) or of a company (the old CIF).</summary>
public static class SpanishTaxId
{
    private const string PersonLetters = "TRWAGMYFPDXBNJZSQVHLCKE";
    private const string CompanyLetters = "JABCDEFGHI";

    /// <summary>The id in capitals with no spaces, dots or dashes, or null if its control character is wrong.</summary>
    public static string? Normalise(string? raw)
    {
        if (raw is null) return null;
        var id = new string([.. raw.Where(c => c is not (' ' or '.' or '-'))]).ToUpperInvariant();
        if (id.Length != 9 || !id.All(char.IsAsciiLetterOrDigit)) return null;
        return IsPerson(id) || IsCompany(id) ? id : null;
    }

    private static bool IsPerson(string id)
    {
        var digits = id[0] switch { 'X' => "0", 'Y' => "1", 'Z' => "2", _ => id[..1] } + id[1..8];
        return digits.All(char.IsAsciiDigit) && id[8] == PersonLetters[int.Parse(digits) % 23];
    }

    private static bool IsCompany(string id)
    {
        if (!"ABCDEFGHJNPQRSUVW".Contains(id[0]) || !id[1..8].All(char.IsAsciiDigit)) return false;

        var sum = 0;
        for (var i = 1; i <= 7; i++)
        {
            var digit = id[i] - '0';
            if (i % 2 == 0) sum += digit;
            else sum += digit * 2 / 10 + digit * 2 % 10;
        }
        var control = (10 - sum % 10) % 10;
        // Some kinds of company use the digit, some the letter and some either.
        return id[8] == '0' + control || id[8] == CompanyLetters[control];
    }
}
