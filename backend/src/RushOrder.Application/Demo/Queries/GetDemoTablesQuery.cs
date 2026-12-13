using MediatR;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;

namespace RushOrder.Application.Demo.Queries;

public sealed record DemoTableDto(string Name, string MenuUrl, string QrPngBase64);

public sealed record DemoInfoDto(string ResetTime, string TimeZone, IReadOnlyList<DemoTableDto> Tables);

/// <summary>What the public demo page shows: the tables to scan and when the data is reset.</summary>
public sealed record GetDemoTablesQuery : IRequest<DemoInfoDto>;

public sealed class GetDemoTablesQueryHandler : IRequestHandler<GetDemoTablesQuery, DemoInfoDto>
{
    private readonly IDemoMode _demo;
    private readonly ITableQrResolver _tables;
    private readonly IQrCodeSettings _qrSettings;
    private readonly IQrCodeImageService _qrImages;

    public GetDemoTablesQueryHandler(
        IDemoMode demo, ITableQrResolver tables, IQrCodeSettings qrSettings, IQrCodeImageService qrImages)
    {
        _demo = demo;
        _tables = tables;
        _qrSettings = qrSettings;
        _qrImages = qrImages;
    }

    public async Task<DemoInfoDto> Handle(GetDemoTablesQuery request, CancellationToken cancellationToken)
    {
        if (!_demo.Enabled || _demo.TenantId is not { } demoTenant)
            throw new NotFoundException("Demo", "this deployment");

        var tables = new List<DemoTableDto>();
        foreach (var (name, qrCode) in DemoTables.Public)
        {
            // A code that no longer resolves would print a QR leading nowhere: leave it out.
            var table = await _tables.ResolveAsync(qrCode, cancellationToken);
            if (table is null || table.TenantId != demoTenant) continue;

            var menuUrl = $"{_qrSettings.BaseUrl.TrimEnd('/')}/{qrCode}";
            tables.Add(new DemoTableDto(name, menuUrl, Convert.ToBase64String(_qrImages.GeneratePng(menuUrl, 8))));
        }

        return new DemoInfoDto(_demo.ResetTime, _demo.TimeZone, tables);
    }
}
