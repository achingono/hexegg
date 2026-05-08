using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Hexegg.Core.Configuration;
using Hexegg.Core.Interfaces;
using Hexegg.Scheduler;
using NSubstitute;
using Xunit;

namespace Hexegg.Tests.Unit.Scheduler;

public class ProactiveTaskRunnerTests
{
    [Fact]
    public async Task StartAsync_Disabled_NoScheduling()
    {
        var scheduler = Substitute.For<IScheduler>();
        var job = new Hexegg.Scheduler.Jobs.WikiMaintenanceJob(
            new Hexegg.Archivist.Wiki.WikiCompiler(
                Substitute.For<IWikiStore>(),
                Options.Create(new HexeggConfig()),
                NullLogger<Hexegg.Archivist.Wiki.WikiCompiler>.Instance),
            NullLogger<Hexegg.Scheduler.Jobs.WikiMaintenanceJob>.Instance);

        var config = Options.Create(new HexeggConfig { Scheduler = new SchedulerConfig { Enabled = false } });
        var scrubJob = new Hexegg.Scheduler.Jobs.ChatFactScrubJob(
            Substitute.For<ISessionStore>(),
            Substitute.For<IWikiStore>(),
            NullLogger<Hexegg.Scheduler.Jobs.ChatFactScrubJob>.Instance);
        var syncJob = new Hexegg.Scheduler.Jobs.ModelLimitSyncJob(config, NullLogger<Hexegg.Scheduler.Jobs.ModelLimitSyncJob>.Instance);
        var runner = new ProactiveTaskRunner(scheduler, job, scrubJob, syncJob, config, NullLogger<ProactiveTaskRunner>.Instance);

        await runner.StartAsync(CancellationToken.None);

        await scheduler.DidNotReceive().ScheduleAsync(
            Arg.Any<string>(), Arg.Any<string>(),
            Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartAsync_Enabled_SchedulesWikiMaintenance()
    {
        var scheduler = Substitute.For<IScheduler>();
        scheduler.ListScheduledJobs().Returns(new List<string> { "wiki-maintenance" });

        var job = new Hexegg.Scheduler.Jobs.WikiMaintenanceJob(
            new Hexegg.Archivist.Wiki.WikiCompiler(
                Substitute.For<IWikiStore>(),
                Options.Create(new HexeggConfig()),
                NullLogger<Hexegg.Archivist.Wiki.WikiCompiler>.Instance),
            NullLogger<Hexegg.Scheduler.Jobs.WikiMaintenanceJob>.Instance);

        var config = Options.Create(new HexeggConfig
        {
            Scheduler = new SchedulerConfig
            {
                Enabled = true,
                WikiMaintenanceCron = "0 3 * * *",
                ChatFactScrubCron = "30 2 * * *"
            }
        });
        var scrubJob = new Hexegg.Scheduler.Jobs.ChatFactScrubJob(
            Substitute.For<ISessionStore>(),
            Substitute.For<IWikiStore>(),
            NullLogger<Hexegg.Scheduler.Jobs.ChatFactScrubJob>.Instance);
        var syncJob = new Hexegg.Scheduler.Jobs.ModelLimitSyncJob(config, NullLogger<Hexegg.Scheduler.Jobs.ModelLimitSyncJob>.Instance);
        var runner = new ProactiveTaskRunner(scheduler, job, scrubJob, syncJob, config, NullLogger<ProactiveTaskRunner>.Instance);

        await runner.StartAsync(CancellationToken.None);

        await scheduler.Received(1).ScheduleAsync(
            "wiki-maintenance", "0 3 * * *",
            Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());

        await scheduler.Received(1).ScheduleAsync(
            "chat-fact-scrub", "30 2 * * *",
            Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
    }
}
