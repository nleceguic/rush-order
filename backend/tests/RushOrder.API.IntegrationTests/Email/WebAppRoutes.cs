using System.Text.RegularExpressions;

namespace RushOrder.API.IntegrationTests.Email;

/// <summary>The addresses the web app answers, read from its own route table.</summary>
internal static partial class WebAppRoutes
{
    private static readonly string[] Paths = Read();

    public static bool Contains(string path) => Paths.Any(route => Matches(route, path));

    private static bool Matches(string route, string path)
    {
        var expected = route.Trim('/').Split('/');
        var actual = path.Trim('/').Split('/');
        return expected.Length == actual.Length
            && expected.Zip(actual).All(pair => pair.First.StartsWith(':') ? pair.Second.Length > 0 : pair.First == pair.Second);
    }

    private static string[] Read()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "rush-order.sln"))) root = root.Parent;
        var routes = Path.Combine(
            root?.FullName ?? throw new DirectoryNotFoundException("The repository root was not found."),
            "pwa", "src", "app", "routes.tsx");
        return AbsolutePath().Matches(File.ReadAllText(routes)).Select(match => match.Groups[1].Value).ToArray();
    }

    [GeneratedRegex(@"\bpath:\s*'(/[^']*)'")]
    private static partial Regex AbsolutePath();
}
