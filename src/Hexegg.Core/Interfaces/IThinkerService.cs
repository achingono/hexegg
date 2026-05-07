using Hexegg.Core.Models;

namespace Hexegg.Core.Interfaces;

/// <summary>
/// The Thinker's main contract — takes a message, produces a response
/// using gated context from the Archivist.
/// </summary>
public interface IThinkerService
{
    Task<string> ProcessAsync(HexeggMessage message, CancellationToken ct);
}
