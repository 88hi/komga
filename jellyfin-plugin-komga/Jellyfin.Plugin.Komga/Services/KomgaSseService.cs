using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;

namespace Jellyfin.Plugin.Komga.Services;

public sealed record KomgaSseEvent(string EventName, string JsonData);

public class KomgaSseService
{
    private readonly ConcurrentDictionary<Guid, Channel<KomgaSseEvent>> _clients = new();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public (Guid ClientId, ChannelReader<KomgaSseEvent> Reader) Subscribe()
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<KomgaSseEvent>(new BoundedChannelOptions(256)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false,
        });
        _clients[id] = channel;
        return (id, channel.Reader);
    }

    public void Unsubscribe(Guid clientId)
    {
        if (_clients.TryRemove(clientId, out var channel))
        {
            channel.Writer.TryComplete();
        }
    }

    public void Publish(string eventName, object payload)
    {
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var evt = new KomgaSseEvent(eventName, json);
        foreach (var (_, channel) in _clients)
        {
            channel.Writer.TryWrite(evt);
        }
    }
}
