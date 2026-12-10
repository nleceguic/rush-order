using RushOrder.Desktop.Core.Results;
using Xunit;

namespace RushOrder.Desktop.Avalonia.Tests.Core;

public class ResultTests
{
    [Fact]
    public void Ok_carries_the_value_and_no_error()
    {
        var result = Result<int>.Ok(42);

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Fail_carries_the_error_and_no_value()
    {
        var error = new ApiError(ApiErrorKind.Offline, "down");
        var result = Result<int>.Fail(error);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, result.Value);
        Assert.Same(error, result.Error);
    }

    [Fact]
    public void Map_keeps_the_error_of_a_failure()
    {
        var error = new ApiError(ApiErrorKind.Server, "boom", 500);

        var mapped = Result<int>.Fail(error).Map(v => v.ToString());

        Assert.False(mapped.IsSuccess);
        Assert.Same(error, mapped.Error);
    }
}
