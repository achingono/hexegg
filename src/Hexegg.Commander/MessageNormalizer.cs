using Hexegg.Core.Models;

namespace Hexegg.Commander;

/// <summary>
/// Normalizes platform-specific message formats into HexeggMessage.
/// </summary>
public static class MessageNormalizer
{
    public static HexeggMessage Normalize(
        string channelId,
        string senderId,
        string rawContent,
        string? replyToId = null,
        Dictionary<string, string>? metadata = null)
    {
        return new HexeggMessage
        {
            Id = Guid.NewGuid().ToString("N"),
            ChannelId = channelId,
            SenderId = senderId,
            Content = rawContent.Trim(),
            Timestamp = DateTimeOffset.UtcNow,
            ReplyToId = replyToId,
            Metadata = metadata ?? []
        };
    }
}
