using RushOrder.Domain.Entities;

namespace RushOrder.Application.Terminals.DTOs;

public sealed record TerminalDto(
    Guid Id,
    Guid RestaurantId,
    string Name,
    DateTimeOffset PairedAt,
    DateTimeOffset? LastUsedAt,
    DateTimeOffset? RevokedAt)
{
    public static TerminalDto From(Terminal terminal) => new(
        terminal.Id, terminal.RestaurantId, terminal.Name, terminal.CreatedAt, terminal.LastUsedAt, terminal.RevokedAt);
}

/// <summary>The raw token appears here once, at pairing; only its hash is kept.</summary>
public sealed record PairedTerminalDto(TerminalDto Terminal, string Token);

public sealed record TerminalStaffMemberDto(Guid UserId, string DisplayName, string Initials, string Role)
{
    public static TerminalStaffMemberDto From(User user) => new(
        user.Id,
        user.FirstName,
        string.Concat(Initial(user.FirstName), Initial(user.LastName)),
        user.Role.ToString());

    private static string Initial(string name)
        => string.IsNullOrWhiteSpace(name) ? string.Empty : char.ToUpperInvariant(name.Trim()[0]).ToString();
}

/// <summary>What a terminal shows before anyone signs in on it.</summary>
public sealed record TerminalInfoDto(Guid TerminalId, string TerminalName, Guid RestaurantId, string RestaurantName);
