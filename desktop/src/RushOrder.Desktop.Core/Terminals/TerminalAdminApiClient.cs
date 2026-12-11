using Microsoft.Extensions.Logging;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Results;

namespace RushOrder.Desktop.Core.Terminals;

/// <summary>What an owner or a manager does to a terminal, on their own session. The terminal's own
/// calls are in <see cref="TerminalApiClient"/>.</summary>
public sealed class TerminalAdminApiClient : ApiClientBase
{
    public TerminalAdminApiClient(HttpClient http, ILogger<TerminalAdminApiClient> logger) : base(http, logger) { }

    public Task<Result<TerminalDto>> RenameAsync(Guid terminalId, string name, CancellationToken ct = default) =>
        SendAsync<TerminalDto>(HttpMethod.Patch, $"api/v1/terminals/{terminalId}", new { name }, ct);

    public Task<Result<Unit>> RevokeAsync(Guid terminalId, CancellationToken ct = default) =>
        SendWithoutResultAsync(HttpMethod.Post, $"api/v1/terminals/{terminalId}/revoke", null, ct);
}
