namespace RushOrder.Application.Demo;

/// <summary>
/// The demo tables visitors are invited to scan. Their QR codes are fixed, so a printed or
/// screenshotted code keeps working after the nightly reset recreates the tables. All three are
/// free in the seeded service, so a visitor never lands on a table with someone else's order.
/// </summary>
public static class DemoTables
{
    public static readonly IReadOnlyList<(string Name, string QrCode)> Public =
    [
        ("Mesa 1",  "DEMOTABLE001"),
        ("Mesa 10", "DEMOTABLE010"),
        ("Mesa 13", "DEMOTABLE013"),
    ];
}
