using Hexegg.Core.Models;

namespace Hexegg.Core.Interfaces;

/// <summary>
/// The Archivist's core contract — decides what context to include
/// in the LLM prompt using a deny-by-default gating strategy.
/// </summary>
public interface IContextGatekeeper
{
    /// <summary>
    /// Build a minimal, budget-aware context window for the given query.
    /// Starts from nothing and only adds hexeggs that earn their place.
    /// </summary>
    Task<ConversationContext> GateContextAsync(
        HexeggMessage query,
        ContextBudget budget,
        string sessionId,
        CancellationToken ct);

    /// <summary>
    /// Build a minimal, budget-aware context window with agent-scoped knowledge access.
    /// </summary>
    Task<ConversationContext> GateContextAsync(
        HexeggMessage query,
        ContextBudget budget,
        string sessionId,
        IReadOnlyList<string> agentKnowledgeTags,
        CancellationToken ct);
}
