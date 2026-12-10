using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests;

public sealed class AppCultureTests
{
    [Fact]
    public void Amounts_are_formatted_the_Spanish_way()
    {
        Assert.Equal("€ 1.847,30", string.Format(AppCulture.Spanish, "€ {0:N2}", 1847.3m));
        Assert.Equal("16,2", string.Format(AppCulture.Spanish, "{0:F1}", 16.2m));
    }
}
