namespace RushOrder.Desktop.Core.Session;

/// <summary>The roles that work on a restaurant terminal. The API also has platform roles
/// (Admin, Customer) that have no screen here.</summary>
public enum StaffRole { Owner, Manager, Waiter, Kitchen }

public static class StaffRoles
{
    /// <summary>Reads the role name the API sends; null for a role the terminal does not serve.</summary>
    public static StaffRole? Parse(string? role) =>
        Enum.TryParse<StaffRole>(role, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : null;

    public static string Label(StaffRole role) => role switch
    {
        StaffRole.Owner => "Propietario",
        StaffRole.Manager => "Encargado",
        StaffRole.Waiter => "Camarero",
        _ => "Cocina",
    };
}
