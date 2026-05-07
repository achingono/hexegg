using Microsoft.Extensions.Logging.Abstractions;
using Hexegg.Core.Models;
using Hexegg.Thinker;
using Xunit;

namespace Hexegg.Tests.Unit.Thinker;

public class PromptAssemblerFullTests
{
    private readonly PromptAssembler _assembler = new(NullLogger<PromptAssembler>.Instance);

    [Fact]
    public void Assemble_MinimalContext_ReturnsSystemPrompt()
    {
        var ctx = MakeContext("You are Hexegg.");
        var result = _assembler.Assemble(ctx);
        Assert.Contains("You are Hexegg.", result);
    }

    [Fact]
    public void Assemble_WithWikiHexeggs_IncludesKnowledge()
    {
        var ctx = MakeContext("System", wikiHexeggs:
        [
            new RelevanceScore { EntryId = "e1", Content = "Alice is a developer", EstimatedTokens = 5 }
        ]);
        var result = _assembler.Assemble(ctx);
        Assert.Contains("Relevant Knowledge", result);
        Assert.Contains("Alice is a developer", result);
    }

    [Fact]
    public void Assemble_WithRetrievedHexeggs_IncludesContext()
    {
        var ctx = MakeContext("System", retrievedHexeggs:
        [
            new RelevanceScore { EntryId = "e2", Content = "RAG result", EstimatedTokens = 3 }
        ]);
        var result = _assembler.Assemble(ctx);
        Assert.Contains("Related Context", result);
        Assert.Contains("RAG result", result);
    }

    [Fact]
    public void Assemble_WithHistory_IncludesConversation()
    {
        var ctx = MakeContext("System", history:
        [
            new ConversationTurn { Role = "user", Content = "Hello", Timestamp = DateTimeOffset.UtcNow },
            new ConversationTurn { Role = "assistant", Content = "Hi there", Timestamp = DateTimeOffset.UtcNow }
        ]);
        var result = _assembler.Assemble(ctx);
        Assert.Contains("Conversation", result);
        Assert.Contains("User: Hello", result);
        Assert.Contains("Hexegg: Hi there", result);
    }

    [Fact]
    public void Assemble_CompactedTurn_ShowsMarker()
    {
        var ctx = MakeContext("System", history:
        [
            new ConversationTurn { Role = "user", Content = "Old msg", Timestamp = DateTimeOffset.UtcNow, IsCompacted = true }
        ]);
        var result = _assembler.Assemble(ctx);
        Assert.Contains("[compacted]", result);
    }

    [Fact]
    public void AssembleSystemMessage_MinimalContext()
    {
        var ctx = MakeContext("You are lean.");
        var result = _assembler.AssembleSystemMessage(ctx);
        Assert.Contains("You are lean.", result);
    }

    [Fact]
    public void AssembleSystemMessage_WithWikiHexeggs_FormattedAsList()
    {
        var ctx = MakeContext("System", wikiHexeggs:
        [
            new RelevanceScore { EntryId = "e1", Content = "Fact one", EstimatedTokens = 2 }
        ]);
        var result = _assembler.AssembleSystemMessage(ctx);
        Assert.Contains("## Relevant Knowledge", result);
        Assert.Contains("- Fact one", result);
    }

    [Fact]
    public void AssembleSystemMessage_WithRetrievedHexeggs()
    {
        var ctx = MakeContext("System", retrievedHexeggs:
        [
            new RelevanceScore { EntryId = "e2", Content = "Context data", EstimatedTokens = 3 }
        ]);
        var result = _assembler.AssembleSystemMessage(ctx);
        Assert.Contains("## Related Context", result);
        Assert.Contains("- Context data", result);
    }

    [Fact]
    public void AssembleSystemMessage_WithActiveTools()
    {
        var ctx = MakeContext("System", toolNames: ["wiki_query", "web_search"]);
        var result = _assembler.AssembleSystemMessage(ctx);
        Assert.Contains("## Available Tools", result);
        Assert.Contains("wiki_query", result);
        Assert.Contains("web_search", result);
    }

    [Fact]
    public void AssembleSystemMessage_NoHexeggs_NoSections()
    {
        var ctx = MakeContext("Just system.");
        var result = _assembler.AssembleSystemMessage(ctx);
        Assert.DoesNotContain("## Relevant Knowledge", result);
        Assert.DoesNotContain("## Related Context", result);
        Assert.DoesNotContain("## Available Tools", result);
    }

    private static ConversationContext MakeContext(
        string systemPrompt,
        List<RelevanceScore>? wikiHexeggs = null,
        List<RelevanceScore>? retrievedHexeggs = null,
        List<ConversationTurn>? history = null,
        List<string>? toolNames = null)
        => new()
        {
            SystemPrompt = systemPrompt,
            History = history ?? [],
            WikiHexeggs = wikiHexeggs ?? [],
            RetrievedHexeggs = retrievedHexeggs ?? [],
            ActiveToolNames = toolNames ?? []
        };
}
