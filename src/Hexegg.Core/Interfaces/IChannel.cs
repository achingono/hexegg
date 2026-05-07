using Hexegg.Core.Models;

namespace Hexegg.Core.Interfaces;

/// <summary>
/// Abstraction for messaging channels (Signal, Telegram, Discord, etc.).
/// Each channel adapter implements this interface.
/// </summary>
public interface IChannel : IAsyncDisposable
{
    string ChannelId { get; }
    bool IsAuthorizedSender(string senderId);
    Task StartAsync(CancellationToken ct);
    Task StopAsync(CancellationToken ct);
    Task SendAsync(string recipientId, string content, CancellationToken ct);
    event Func<HexeggMessage, CancellationToken, Task> OnMessageReceived;
}
