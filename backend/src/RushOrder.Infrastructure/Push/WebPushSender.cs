using System.Net;
using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RushOrder.Infrastructure.Push;

/// <summary>What the service worker turns into a notification.</summary>
public sealed record WebPushMessage(string Title, string Body, string Url, string Tag);

/// <summary>A browser to deliver to, copied out of the database before the save commits.</summary>
public sealed record WebPushTarget(string Endpoint, string P256dh, string Auth);

public interface IWebPushSender
{
    bool IsConfigured { get; }

    Task SendAsync(WebPushTarget target, WebPushMessage message, CancellationToken cancellationToken = default);
}

public sealed class WebPushSender : IWebPushSender
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly PushServiceClient _client;
    private readonly WebPushOptions _options;
    private readonly ILogger<WebPushSender> _logger;

    public WebPushSender(HttpClient httpClient, IOptions<WebPushOptions> options, ILogger<WebPushSender> logger)
    {
        _options = options.Value;
        _logger = logger;
        _client = new PushServiceClient(httpClient);
        if (_options.IsConfigured)
        {
            _client.DefaultAuthentication = new VapidAuthentication(_options.PublicKey, _options.PrivateKey)
            {
                Subject = _options.Subject,
            };
        }
    }

    public bool IsConfigured => _options.IsConfigured;

    public async Task SendAsync(WebPushTarget target, WebPushMessage message, CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured) return;

        var subscription = new PushSubscription { Endpoint = target.Endpoint };
        subscription.SetKey(PushEncryptionKeyName.P256DH, target.P256dh);
        subscription.SetKey(PushEncryptionKeyName.Auth, target.Auth);

        var push = new PushMessage(JsonSerializer.Serialize(message, Json))
        {
            // The guest is waiting at the table: deliver now or not at all.
            Urgency = PushMessageUrgency.High,
            TimeToLive = 60 * 30,
            Topic = message.Tag,
        };

        try
        {
            await _client.RequestPushMessageDeliveryAsync(subscription, push, cancellationToken);
        }
        catch (PushServiceClientException ex) when (ex.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            // The guest revoked the permission or cleared the browser; nothing to retry.
            _logger.LogInformation("Push subscription expired at {Host}.", new Uri(target.Endpoint).Host);
        }
    }
}
