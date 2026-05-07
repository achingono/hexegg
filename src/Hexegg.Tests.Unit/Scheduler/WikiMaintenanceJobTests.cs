using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Hexegg.Archivist.Wiki;
using Hexegg.Core.Configuration;
using Hexegg.Core.Interfaces;
using Hexegg.Scheduler.Jobs;
using NSubstitute;
using Xunit;

namespace Hexegg.Tests.Unit.Scheduler;

public class WikiMaintenanceJobTests
{
    [Fact]
    public async Task ExecuteAsync_CallsCompiler()
    {
        var wiki = Substitute.For<IWikiStore>();
        foreach (var dim in Enum.GetValues<Hexegg.Core.Enums.WikiDimension>())
            wiki.ListByDimensionAsync(dim, Arg.Any<CancellationToken>())
                .Returns(Task.FromResult<IReadOnlyList<Hexegg.Core.Models.WikiEntry>>([]));

        var compiler = new WikiCompiler(wiki, Options.Create(new HexeggConfig()), NullLogger<WikiCompiler>.Instance);
        var job = new WikiMaintenanceJob(compiler, NullLogger<WikiMaintenanceJob>.Instance);

        await job.ExecuteAsync(CancellationToken.None);

        // Compiler should have queried all dimensions
        foreach (var dim in Enum.GetValues<Hexegg.Core.Enums.WikiDimension>())
            await wiki.Received(1).ListByDimensionAsync(dim, Arg.Any<CancellationToken>());
    }
}
