using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Serialization;
using Hexegg.Core.Models;

namespace Hexegg.Core.Configuration;

/// <summary>
/// System.Text.Json source generation context for all Hexegg models.
/// Eliminates runtime reflection for serialization — keeps the binary lean.
/// </summary>
[ExcludeFromCodeCoverage]
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(WikiEntry))]
[JsonSerializable(typeof(WikiFact))]
[JsonSerializable(typeof(WikiQuery))]
[JsonSerializable(typeof(HexeggMessage))]
[JsonSerializable(typeof(ContextBudget))]
[JsonSerializable(typeof(RelevanceScore))]
[JsonSerializable(typeof(ToolResult))]
[JsonSerializable(typeof(ConversationContext))]
[JsonSerializable(typeof(ConversationTurn))]
[JsonSerializable(typeof(List<WikiEntry>))]
[JsonSerializable(typeof(List<ConversationTurn>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
public partial class HexeggJsonContext : JsonSerializerContext;
