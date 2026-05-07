using Hexegg.Core.Models;

namespace Hexegg.Tests.Unit.Thinker;

public class PromptAssemblerTests
{
    [Fact]
    public void Assemble_IncludesSystemPrompt()
    {
        var assembler = new Hexegg.Thinker.PromptAssembler(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Hexegg.Thinker.PromptAssembler>.Instance);

        var context = CreateMinimalContext("You are Hexegg.");
        var result = assembler.Assemble(context);

        Assert.Contains("You are Hexegg.", result);
    }

    [Fact]
    public void Assemble_IncludesWikiHexeggs()
    {
        var assembler = new Hexegg.Thinker.PromptAssembler(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Hexegg.Thinker.PromptAssembler>.Instance);

        var context = CreateMinimalContext("system") with
        {
            WikiHexeggs =
            [
                new RelevanceScore { EntryId = "w1", Content = "[Who:Alice] Project manager", EstimatedTokens = 5, Score = 0.9 }
            ]
        };

        var result = assembler.Assemble(context);
        Assert.Contains("[Who:Alice] Project manager", result);
        Assert.Contains("Relevant Knowledge", result);
    }

    [Fact]
    public void Assemble_MarksCompactedTurns()
    {
        var assembler = new Hexegg.Thinker.PromptAssembler(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<Hexegg.Thinker.PromptAssembler>.Instance);

        var context = CreateMinimalContext("system") with
        {
            History =
            [
                new ConversationTurn { Role = "user", Content = "old msg", IsCompacted = true },
                new ConversationTurn { Role = "assistant", Content = "old reply", IsCompacted = false }
            ]
        };

        var result = assembler.Assemble(context);
        Assert.Contains("[compacted]", result);
    }

    private static ConversationContext CreateMinimalContext(string systemPrompt) =>
        new()
        {
            SystemPrompt = systemPrompt,
            History = [],
            WikiHexeggs = [],
            RetrievedHexeggs = [],
            ActiveToolNames = [],
            EstimatedTotalTokens = 0
        };
}
