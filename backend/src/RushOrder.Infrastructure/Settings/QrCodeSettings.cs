using Microsoft.Extensions.Options;
using RushOrder.Application.Common.Interfaces;
using RushOrder.Application.Common.Options;

namespace RushOrder.Infrastructure.Settings;

public sealed class QrCodeSettings(IOptions<FrontendOptions> frontend) : IQrCodeSettings
{
    public string BaseUrl => frontend.Value.UrlFor("menu");
}
