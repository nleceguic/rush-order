using FluentAssertions;
using Moq;
using RushOrder.Application.Common.Exceptions;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Menu.Commands;

namespace RushOrder.Application.Tests.Menu.Commands;

public sealed class UploadMenuImageCommandHandlerTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00];

    private readonly Mock<IImageStorage> _storage = new();
    private readonly Mock<ICurrentTenantService> _tenant = new();
    private readonly Mock<IDemoMode> _demo = new();

    public UploadMenuImageCommandHandlerTests()
    {
        _tenant.SetupGet(t => t.TenantId).Returns(TenantId);
        _storage.Setup(s => s.SaveAsync(TenantId, It.IsAny<byte[]>(), ".png", It.IsAny<CancellationToken>()))
            .ReturnsAsync("/media/photo.png");
    }

    private UploadMenuImageCommandHandler Handler() => new(_storage.Object, _tenant.Object, _demo.Object);

    [Fact]
    public async Task APhotoIsStoredUnderItsTenant()
    {
        var path = await Handler().Handle(new UploadMenuImageCommand(Png), CancellationToken.None);

        path.Should().Be("/media/photo.png");
    }

    [Fact]
    public async Task ThePublicDemoStoresNoPhotos()
    {
        _demo.SetupGet(d => d.Enabled).Returns(true);
        _demo.SetupGet(d => d.TenantId).Returns(TenantId);

        var act = () => Handler().Handle(new UploadMenuImageCommand(Png), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _storage.Verify(s => s.SaveAsync(It.IsAny<Guid>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task OtherRestaurantsOnADemoDeploymentStillUploadPhotos()
    {
        _demo.SetupGet(d => d.Enabled).Returns(true);
        _demo.SetupGet(d => d.TenantId).Returns(Guid.NewGuid());

        var path = await Handler().Handle(new UploadMenuImageCommand(Png), CancellationToken.None);

        path.Should().Be("/media/photo.png");
    }
}
