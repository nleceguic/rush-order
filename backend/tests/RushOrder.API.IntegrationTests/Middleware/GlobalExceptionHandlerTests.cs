using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using RushOrder.API.Middleware;
using RushOrder.Application.Common.Exceptions;

namespace RushOrder.API.IntegrationTests.Middleware;

public sealed class GlobalExceptionHandlerTests
{
    public static TheoryData<Exception, int> RefusedRequests => new()
    {
        { new ValidationException([new ValidationFailure("Pin", "bad")]), 400 },
        { new UnauthorizedAccessException("Invalid terminal token."), 401 },
        { new NotFoundException("Order", Guid.Empty), 404 },
        { new BusinessRuleException("Invalid PIN."), 422 },
    };

    [Theory]
    [MemberData(nameof(RefusedRequests))]
    public async Task RefusedRequests_AreOneLineWarnings_WithoutAStackTrace(Exception exception, int status)
    {
        var (logger, context) = await HandleAsync(exception);

        context.Response.StatusCode.Should().Be(status);
        logger.Entries.Should().ContainSingle().Which.Should().Match<LogEntry>(e =>
            e.Level == LogLevel.Warning && e.Exception == null && e.Message.Contains(exception.GetType().Name));
    }

    // The request log writes the 403's line, with the tenant and the user this handler lacks.
    [Fact]
    public async Task AForbiddenRequest_LeavesItsLineToTheRequestLog_WithTheReason()
    {
        var (logger, context, diagnostics) = await HandleWithDiagnosticsAsync(new ForbiddenAccessException("Only owners can do that."));

        context.Response.StatusCode.Should().Be(403);
        logger.Entries.Should().BeEmpty();
        diagnostics.Properties.Should().Contain("Reason", "Only owners can do that.");
    }

    [Fact]
    public async Task UnexpectedFailures_AreErrors_WithTheException()
    {
        var boom = new InvalidOperationException("boom");

        var (logger, context) = await HandleAsync(boom);

        context.Response.StatusCode.Should().Be(500);
        logger.Entries.Should().ContainSingle().Which.Should().Match<LogEntry>(e =>
            e.Level == LogLevel.Error && e.Exception == boom);
    }

    private static async Task<(CapturingLogger Logger, HttpContext Context)> HandleAsync(Exception exception)
    {
        var (logger, context, _) = await HandleWithDiagnosticsAsync(exception);
        return (logger, context);
    }

    private static async Task<(CapturingLogger Logger, HttpContext Context, CapturingDiagnostics Diagnostics)> HandleWithDiagnosticsAsync(
        Exception exception)
    {
        var logger = new CapturingLogger();
        var diagnostics = new CapturingDiagnostics();
        var context = new DefaultHttpContext { Response = { Body = new MemoryStream() } };

        (await new GlobalExceptionHandler(logger, diagnostics).TryHandleAsync(context, exception, CancellationToken.None))
            .Should().BeTrue();

        return (logger, context, diagnostics);
    }

    private sealed class CapturingDiagnostics : Serilog.IDiagnosticContext
    {
        public Dictionary<string, object?> Properties { get; } = [];

        public void Set(string propertyName, object? value, bool destructureObjects = false) => Properties[propertyName] = value;

        public void SetException(Exception exception) { }
    }

    public sealed record LogEntry(LogLevel Level, Exception? Exception, string Message);

    private sealed class CapturingLogger : ILogger<GlobalExceptionHandler>
    {
        public List<LogEntry> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add(new LogEntry(logLevel, exception, formatter(state, exception)));
    }
}
