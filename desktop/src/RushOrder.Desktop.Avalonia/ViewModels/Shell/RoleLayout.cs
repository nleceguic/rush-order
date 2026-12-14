using RushOrder.Desktop.Core.Session;

namespace RushOrder.Desktop.Avalonia.ViewModels.Shell;

/// <summary>A screen reachable from the sidebar. <see cref="IconKey"/> names a geometry in Styles/Icons.axaml.</summary>
public sealed record Destination(string RouteKey, string Label, string IconKey);

/// <summary>What a role sees once signed in: the screens in its sidebar, the one it lands on,
/// and whether it works in kitchen mode (full screen, no sidebar, never closed for inactivity).</summary>
public sealed record RoleLayout(StaffRole Role, string SectionLabel, IReadOnlyList<Destination> Destinations, string HomeRoute)
{
    public bool IsKitchenMode => Role == StaffRole.Kitchen;
    public bool ShowsSidebar => !IsKitchenMode;
}

/// <summary>Passed with <see cref="Routes.Orders"/> to start a new order at a table, or add
/// dishes to the one it already has.</summary>
public sealed record NewOrderForTable(Guid TableId);

/// <summary>Passed with <see cref="Routes.Orders"/> to charge the bill of a table.</summary>
public sealed record ChargeTable(Guid TableId);

public static class Routes
{
    public const string Home = "home";
    public const string Tables = "tables";
    public const string Orders = "orders";
    public const string Kitchen = "kitchen";
    public const string Menu = "menu";
    public const string Settings = "settings";

    /// <summary>Passed with <see cref="Orders"/> to open it on a new order instead of the board.</summary>
    public const string NewOrderParameter = "new";

    private static readonly Destination HomeScreen = new(Home, "Inicio", "IconLayoutDashboard");
    private static readonly Destination TablesScreen = new(Tables, "Mesas", "IconArmchair");
    private static readonly Destination OrdersScreen = new(Orders, "Pedidos", "IconReceiptText");
    private static readonly Destination KitchenScreen = new(Kitchen, "Cocina", "IconChefHat");
    private static readonly Destination MenuScreen = new(Menu, "Carta", "IconBookOpen");
    private static readonly Destination SettingsScreen = new(Settings, "Ajustes", "IconSlidersHorizontal");

    /// <summary>Every screen of the app, in the order of an owner's sidebar.</summary>
    public static IReadOnlyList<Destination> All { get; } =
        [HomeScreen, TablesScreen, OrdersScreen, KitchenScreen, MenuScreen, SettingsScreen];

    public static RoleLayout For(StaffRole role) => role switch
    {
        StaffRole.Owner or StaffRole.Manager => new(role, "Gestión", All, Home),
        StaffRole.Waiter => new(role, "Sala", [TablesScreen, OrdersScreen], Tables),
        _ => new(role, "Cocina", [KitchenScreen], Kitchen),
    };
}
