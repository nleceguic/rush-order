using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Demo;
using RushOrder.Application.Demo.Queries;

namespace RushOrder.Application.Tests.Demo;

public sealed class GetDemoTablesQueryTests
{
    private static readonly Guid DemoTenant = Guid.NewGuid();

    [Fact]
    public async Task ListsTheFixedTables_WithTheirMenuAddressAndQrImage()
    {
        var resolver = new Mock<ITableQrResolver>();
        resolver.Setup(r => r.ResolveAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QrTableReference(DemoTenant, Guid.NewGuid(), Guid.NewGuid()));

        var result = await Handler(Demo(enabled: true, DemoTenant), resolver.Object).Handle(new GetDemoTablesQuery(), default);

        result.ResetTime.Should().Be("04:00");
        result.TimeZone.Should().Be("Europe/Madrid");
        result.Tables.Select(t => t.Name).Should().Equal(DemoTables.Public.Select(t => t.Name));
        result.Tables[0].MenuUrl.Should().Be("https://app.example.org/menu/DEMOTABLE001");
        result.Tables[0].QrPngBase64.Should().Be(Convert.ToBase64String([1, 2, 3]));
    }

    [Fact]
    public async Task LeavesOutCodesThatNoLongerOpenADemoTable()
    {
        var resolver = new Mock<ITableQrResolver>();
        resolver.Setup(r => r.ResolveAsync("DEMOTABLE001", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QrTableReference(DemoTenant, Guid.NewGuid(), Guid.NewGuid()));
        resolver.Setup(r => r.ResolveAsync("DEMOTABLE010", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new QrTableReference(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

        var result = await Handler(Demo(enabled: true, DemoTenant), resolver.Object).Handle(new GetDemoTablesQuery(), default);

        result.Tables.Select(t => t.Name).Should().Equal("Mesa 1");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task IsNotFound_OutsideAStartedDemo(bool enabled, bool seeded)
    {
        var handler = Handler(Demo(enabled, seeded ? DemoTenant : null), Mock.Of<ITableQrResolver>());

        await handler.Invoking(h => h.Handle(new GetDemoTablesQuery(), default)).Should().ThrowAsync<NotFoundException>();
    }

    private static IDemoMode Demo(bool enabled, Guid? tenant) =>
        Mock.Of<IDemoMode>(d => d.Enabled == enabled && d.TenantId == tenant && d.ResetTime == "04:00" && d.TimeZone == "Europe/Madrid");

    private static GetDemoTablesQueryHandler Handler(IDemoMode demo, ITableQrResolver resolver)
    {
        var images = new Mock<IQrCodeImageService>();
        images.Setup(i => i.GeneratePng(It.IsAny<string>(), It.IsAny<int>())).Returns([1, 2, 3]);
        return new GetDemoTablesQueryHandler(
            demo, resolver, Mock.Of<IQrCodeSettings>(s => s.BaseUrl == "https://app.example.org/menu/"), images.Object);
    }
}
