using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Serilog;
using Hexegg.Archivist;
using Hexegg.Archivist.Embedding;
using Hexegg.Archivist.Knowledge;
using Hexegg.Archivist.Sessions;
using Hexegg.Archivist.Wiki;
using Hexegg.Commander;
using Hexegg.Commander.Adapters;
using Hexegg.Core.Configuration;
using Hexegg.Core.Interfaces;
using Hexegg.Host;
using Hexegg.Host.Data;
using Hexegg.Host.Services;
using Hexegg.Host.Services.Auth;
using Hexegg.Host.Services.Channels;
using Hexegg.Host.Services.Channels.Adapters;
using Hexegg.Host.Services.Skills;
using Hexegg.Plugins;
using Hexegg.Plugins.BuiltIn;
using Hexegg.Plugins.BuiltIn.Skills;
using Hexegg.Scheduler;
using Hexegg.Thinker;
using Hexegg.Thinker.Agents;
using Hexegg.Thinker.Workflows;

// Configure Serilog early for bootstrap logging
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Runtime config overlay persisted by onboarding
    var configuredWikiPath = builder.Configuration["Hexegg:Wiki:BasePath"] ?? "/app/data/wiki";
    var configuredDataDir = ResolveWritableDataDirectory(configuredWikiPath);
    var configuredAgentsPath = builder.Configuration["Hexegg:Agents:BasePath"]
        ?? Path.Combine(configuredDataDir, "agents");

    var runtimeConfigPath = Path.Combine(configuredDataDir, "runtime-settings.json");
    var onboardingStatePath = Path.Combine(configuredDataDir, "onboarding-state.json");
    builder.Configuration.AddJsonFile(runtimeConfigPath, optional: true, reloadOnChange: true);
    // Re-apply environment variables so deployment-time values can override runtime overlay.
    builder.Configuration.AddEnvironmentVariables();

    builder.Services.AddSingleton(new HexeggHostPaths
    {
        DataDirectory = configuredDataDir,
        AgentsDirectory = configuredAgentsPath,
        RuntimeConfigPath = runtimeConfigPath,
        OnboardingStatePath = onboardingStatePath
    });

    // Serilog — structured logging to console + rolling file
    builder.Services.AddSerilog((services, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {SourceContext} {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            path: Path.Combine(
                Path.GetDirectoryName(
                    builder.Configuration["Hexegg:Wiki:BasePath"] ?? "/app/data/wiki") ?? "/app/data",
                "logs", "hexegg-.log"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            fileSizeLimitBytes: 10_000_000));

    // Bind configuration
    builder.Services.Configure<HexeggConfig>(
        builder.Configuration.GetSection(HexeggConfig.SectionName));

    // Core services
    builder.Services.AddSingleton<IWikiStore, WikiStore>();
    builder.Services.AddSingleton<ISessionStore>(sp =>
    {
        var config = sp.GetRequiredService<IOptions<HexeggConfig>>().Value;
        var sessionsPath = Path.Combine(
            Path.GetDirectoryName(config.Wiki.BasePath) ?? "/app/data",
            "sessions");
        return new SessionStore(sessionsPath, sp.GetRequiredService<ILogger<SessionStore>>());
    });
    builder.Services.AddSingleton<IEmbeddingService, EmbeddingService>();
    builder.Services.AddHttpClient<IEmbeddingService, EmbeddingService>((sp, client) =>
    {
        var config = sp.GetRequiredService<IOptions<HexeggConfig>>().Value;
        client.BaseAddress = new Uri(config.LiteLlm.BaseUrl);
        client.DefaultRequestHeaders.Add("Authorization", $"Bearer {config.LiteLlm.ApiKey}");
    });
    builder.Services.AddHttpClient("onboarding-probe");
    builder.Services.AddHttpClient("signal-daemon", client =>
    {
        // The long-poll endpoint blocks for up to 10 s; use a 60 s timeout so there is
        // plenty of headroom for slow attachment downloads too.
        client.Timeout = TimeSpan.FromSeconds(60);
    });

    // Archivist
    builder.Services.AddSingleton<IKnowledgeSearchService, KnowledgeSearchService>();
    builder.Services.AddSingleton<WikiCompiler>();
    builder.Services.AddSingleton<ConversationCompactor>();
    builder.Services.AddSingleton<IContextGatekeeper, ContextGatekeeper>();

    // Thinker
    builder.Services.AddSingleton<Hexegg.Thinker.Middleware.FunctionLoggingMiddleware>();
    builder.Services.AddSingleton<Hexegg.Thinker.Middleware.DiagnosticsMiddleware>();
    builder.Services.AddSingleton<Hexegg.Thinker.Middleware.ContextGatingMiddleware>();
    builder.Services.AddSingleton<AgentFactory>();
    builder.Services.AddSingleton<ToolFunctionAdapter>();
    builder.Services.AddSingleton<PromptAssembler>();

    // Intelligent routing (FR-1 through FR-8) — disabled by default until Hexegg:Routing:Enabled = true
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.TaskComplexityScorer>();
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.ProviderHealthTracker>(sp =>
    {
        var cfg = sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<HexeggConfig>>().Value;
        return new Hexegg.Thinker.Routing.ProviderHealthTracker(
            TimeSpan.FromSeconds(cfg.Routing.CooldownSeconds));
    });
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.SpendGuard>();
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.PolicyModelSelector>();
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.ResponseQualityGate>();
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.SelectionLogStore>();
    builder.Services.AddSingleton<Hexegg.Thinker.Routing.ModelRoutingService>();

    builder.Services.AddSingleton<IThinkerService, ThinkerService>();

    // Multi-Agent Orchestration
    builder.Services.AddSingleton<WorkerAgent, ResearchWorker>();
    builder.Services.AddSingleton<WorkerAgent, CodeWorker>();
    builder.Services.AddSingleton<WorkerAgent, ScheduleWorker>();
    builder.Services.AddSingleton<IAgentOrchestrator, AgentOrchestrator>();
    builder.Services.AddSingleton<Hexegg.Thinker.Workflows.HexeggWorkflowBuilder>();

    // Commander — channels
    builder.Services.AddSingleton<IChannel, SignalChannel>();
    builder.Services.AddSingleton<ChannelRouter>();

    // Plugins — Built-in tools
    builder.Services.AddSingleton<ITool, WikiQueryTool>();
    builder.Services.AddSingleton<ITool, KnowledgeSearchTool>();

    // Skill System — Runtime skill loading from filesystem
    builder.Services.AddSingleton<SkillParser>();
    builder.Services.AddSingleton<ISkillRegistry, RuntimeSkillRegistry>();
    builder.Services.AddSingleton<DynamicSkillToolFactory>();

    // Lifecycle listeners for skill changes
    builder.Services.AddSingleton<IEnumerable<ISkillLifecycleListener>>(sp => []);

    // Get skill directories for DynamicPluginHost initialization
    var skillDirs = builder.Configuration["Hexegg:Skills:BasePaths"]?.Split(',')
        ?? [Path.Combine(configuredDataDir, "skills"),
            Path.Combine(configuredDataDir, "../.github/skills-remote")];

    // Register DynamicPluginHost that wraps IToolRegistry for runtime skill loading
    builder.Services.AddSingleton(sp =>
    {
        var factory = sp.GetRequiredService<DynamicSkillToolFactory>();
        var logger = sp.GetRequiredService<ILogger<DynamicPluginHost>>();

        var host = new DynamicPluginHost(factory, logger);
        return host;
    });

    builder.Services.AddSingleton<IToolRegistry>(sp => sp.GetRequiredService<DynamicPluginHost>());

    // Skill Hosted Service — synchronous initialization + hot reload
    builder.Services.AddSingleton(sp =>
    {
        var skillRegistry = sp.GetRequiredService<ISkillRegistry>();
        var pluginHost = sp.GetRequiredService<DynamicPluginHost>();
        var listeners = sp.GetRequiredService<IEnumerable<ISkillLifecycleListener>>();
        var logger = sp.GetRequiredService<ILogger<SkillHostedService>>();

        return new SkillHostedService(
            skillRegistry,
            pluginHost,
            listeners,
            logger,
            skillDirs.Where(Directory.Exists).ToArray());
    });

    builder.Services.AddHostedService(sp => sp.GetRequiredService<SkillHostedService>());

    // Scheduler
    builder.Services.AddSingleton<IScheduler, CronScheduler>();
    builder.Services.AddSingleton<Hexegg.Scheduler.Jobs.WikiMaintenanceJob>();
    builder.Services.AddSingleton<Hexegg.Scheduler.Jobs.ModelLimitSyncJob>();
    builder.Services.AddSingleton<Hexegg.Scheduler.ProactiveTaskRunner>();

    // Web API services
    builder.Services.AddSingleton<LogReaderService>();
    builder.Services.AddSingleton<FileBrowserService>();
    builder.Services.AddHttpClient<IAttachmentTextExtractionService, AttachmentTextExtractionService>((sp, client) =>
    {
        var config = sp.GetRequiredService<IOptions<HexeggConfig>>().Value;
        client.BaseAddress = new Uri(config.Unstructured.BaseUrl);
        client.Timeout = TimeSpan.FromSeconds(config.Unstructured.TimeoutSeconds);
    });
    builder.Services.AddTransient<InboundAttachmentInputProcessor>();
    builder.Services.AddSingleton<IOnboardingStateStore, OnboardingStateStore>();
    builder.Services.AddSingleton<IRuntimeHexeggConfigStore, RuntimeHexeggConfigStore>();
    builder.Services.AddSingleton<IOnboardingOrchestrator, OnboardingOrchestrator>();

    // Authentication & Authorization
    builder.Services.AddHexeggAuth(builder.Configuration, configuredDataDir);
    builder.Services.AddHexeggOidc(builder.Configuration);

    // Engagement Rules (AGENTS.md) — rules of engagement between user and agent
    builder.Services.AddSingleton<IEngagementRulesProvider, EngagementRulesProvider>();
    builder.Services.AddSingleton<IActionAuthorizer>(sp =>
    {
        var rulesProvider = sp.GetRequiredService<IEngagementRulesProvider>();
        var logger = sp.GetRequiredService<ILogger<ActionAuthorizer>>();
        var rules = rulesProvider.GetCurrent();
        return new ActionAuthorizer(rules, logger);
    });
    builder.Services.AddSingleton(sp =>
    {
        var rulesProvider = sp.GetRequiredService<IEngagementRulesProvider>();
        var logger = sp.GetRequiredService<ILogger<TimeBoundaryService>>();
        var rules = rulesProvider.GetCurrent();
        return new TimeBoundaryService(rules, logger);
    });
    builder.Services.AddSingleton<ITimeBoundaryService>(sp => sp.GetRequiredService<TimeBoundaryService>());
    builder.Services.AddScoped<EngagementAuthorizationFilter>();

    // Phase 3: Persistent Message Queue with Database Storage
    builder.Services.AddDbContext<MessageQueueDbContext>(options =>
    {
        var dbPath = Path.Combine(configuredDataDir, "messagequeue.db");
        var dbDir = Path.GetDirectoryName(dbPath);
        if (dbDir != null && !Directory.Exists(dbDir))
        {
            Directory.CreateDirectory(dbDir);
        }
        options.UseSqlite($"Data Source={dbPath}");
    });

    // Phase 2: Message Queue and Agents Configuration
    // Register in-memory queue first (wrapped by persistent queue)
    builder.Services.AddSingleton<MessageQueueService>();
    
    // Register persistent queue as the primary IMessageQueue interface
    builder.Services.AddSingleton<IMessageQueue>(sp =>
    {
        var inMemoryQueue = sp.GetRequiredService<MessageQueueService>();
        var dbContext = sp.GetRequiredService<MessageQueueDbContext>();
        var logger = sp.GetRequiredService<ILogger<PersistentMessageQueueService>>();
        return new PersistentMessageQueueService(inMemoryQueue, dbContext, logger);
    });
    
    // Phase 4: Channel-specific message delivery
    builder.Services.AddSingleton<ChannelRegistry>();
    
    // Register channel adapters
    builder.Services.AddSingleton(sp =>
    {
        var logger = sp.GetRequiredService<ILogger<SignalChannelAdapter>>();
        var hexeggConfig = sp.GetRequiredService<IOptions<HexeggConfig>>().Value;
        
        var isEnabled = bool.TryParse(
            Environment.GetEnvironmentVariable("HEXEGG_SIGNAL_ENABLED"), 
            out var parsedEnabled)
            ? parsedEnabled
            : hexeggConfig.Signal.Enabled;

        var cliPath = Environment.GetEnvironmentVariable("HEXEGG_SIGNAL_CLI_PATH") 
            ?? hexeggConfig.Signal.CliPath;
        var account = Environment.GetEnvironmentVariable("HEXEGG_SIGNAL_ACCOUNT")
            ?? hexeggConfig.Signal.Account;

        return new SignalChannelAdapter(logger, cliPath, account, isEnabled);
    });
    
    builder.Services.AddSingleton(sp =>
    {
        var logger = sp.GetRequiredService<ILogger<DiscordChannelAdapter>>();
        var httpClientFactory = sp.GetRequiredService<IHttpClientFactory>();
        var httpClient = httpClientFactory.CreateClient();
        var hexeggConfig = sp.GetRequiredService<IOptions<HexeggConfig>>().Value;
        
        var botToken = Environment.GetEnvironmentVariable("HEXEGG_DISCORD_BOT_TOKEN") ?? hexeggConfig.DiscordBotToken;
        var channelId = Environment.GetEnvironmentVariable("HEXEGG_DISCORD_CHANNEL_ID") ?? hexeggConfig.DiscordChannelId;
        
        return new DiscordChannelAdapter(logger, httpClient, botToken, channelId);
    });
    
    // Initialize channels on startup
    builder.Services.AddHostedService<ChannelInitializationService>();
    
    builder.Services.AddScoped<AgentsConfigurationStep>();
    builder.Services.AddHostedService<MessageProcessingBackgroundService>();

    // Forwarded headers (for reverse proxy HTTPS detection)
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });

    // ASP.NET Core
    builder.Services.AddControllers(options =>
    {
        options.Filters.Add<EngagementAuthorizationFilter>();
    });
    builder.Services.AddRazorComponents()
        .AddInteractiveServerComponents();

    // HttpClient for Blazor components to call our own API
    builder.Services.AddScoped(sp =>
    {
        var nav = sp.GetRequiredService<NavigationManager>();
        return new HttpClient { BaseAddress = new Uri(nav.BaseUri) };
    });

    // Background service — channels + scheduler
    builder.Services.AddHostedService<HexeggHostedService>();

    // Health checks
    builder.Services.AddHealthChecks()
        .AddCheck<HexeggHealthCheck>("hexegg");

    // CORS — same-origin by default; explicit origins when configured
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
        {
            var authConfig = builder.Configuration.GetSection("Hexegg:Auth").Get<AuthConfig>();
            var origins = authConfig?.AllowedOrigins ?? [];
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins)
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .AllowCredentials();
            }
            else
            {
                // Same-origin only (no cross-origin requests)
                policy.SetIsOriginAllowed(_ => false);
            }
        });
    });

    var app = builder.Build();

    // Phase 3: Apply database migrations and recover undelivered messages
    using (var scope = app.Services.CreateScope())
    {
        var dbContext = scope.ServiceProvider.GetRequiredService<MessageQueueDbContext>();
        await dbContext.Database.MigrateAsync();

        var messageQueue = scope.ServiceProvider.GetRequiredService<IMessageQueue>();
        if (messageQueue is PersistentMessageQueueService persistentQueue)
        {
            await persistentQueue.RecoverUndeliveredMessagesAsync(CancellationToken.None);
        }
    }

    // Load engagement rules (AGENTS.md) on startup
    var rulesProvider = app.Services.GetRequiredService<IEngagementRulesProvider>();
    await rulesProvider.LoadAsync(CancellationToken.None);

    app.UseForwardedHeaders();
    app.UseCors();
    app.UseStaticFiles();
    app.UseHexeggAuth();
    app.UseAntiforgery();

    // API routes
    app.MapControllers();
    app.MapHealthChecks("/api/health");

    // Blazor
    app.MapRazorComponents<Hexegg.Host.Components.App>()
        .AddInteractiveServerRenderMode();

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Hexegg terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

static string ResolveWritableDataDirectory(string configuredWikiPath)
{
    var parentDirectory = Path.GetFullPath(Path.GetDirectoryName(configuredWikiPath) ?? "/app/data");
    if (CanWriteToDirectory(parentDirectory))
        return parentDirectory;

    var wikiDirectory = Path.GetFullPath(configuredWikiPath);
    if (CanWriteToDirectory(wikiDirectory))
        return wikiDirectory;

    throw new UnauthorizedAccessException(
        $"Neither '{parentDirectory}' nor '{wikiDirectory}' is writable for runtime configuration persistence.");
}

static bool CanWriteToDirectory(string directoryPath)
{
    try
    {
        Directory.CreateDirectory(directoryPath);
        var probePath = Path.Combine(directoryPath, $".hexegg-write-probe-{Guid.NewGuid():N}");
        using var probe = File.Create(probePath);
        probe.WriteByte(0);
        File.Delete(probePath);
        return true;
    }
    catch (UnauthorizedAccessException)
    {
        return false;
    }
    catch (IOException)
    {
        return false;
    }
}

/// <summary>
/// Background service that starts the channel router and scheduler.
/// </summary>
[System.Diagnostics.CodeAnalysis.ExcludeFromCodeCoverage]
public sealed class HexeggHostedService : BackgroundService
{
    private readonly IServiceProvider _services;
    private readonly IOnboardingStateStore _onboardingState;
    private readonly ILogger<HexeggHostedService> _logger;

    public HexeggHostedService(
        IServiceProvider services,
        IOnboardingStateStore onboardingState,
        ILogger<HexeggHostedService> logger)
    {
        _services = services;
        _onboardingState = onboardingState;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Hexegg engine starting...");
        var waitingLogged = false;
        while (!stoppingToken.IsCancellationRequested && !await _onboardingState.IsCompletedAsync(stoppingToken))
        {
            if (!waitingLogged)
            {
                _logger.LogInformation("Onboarding not complete yet; channel startup deferred");
                waitingLogged = true;
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }

        if (stoppingToken.IsCancellationRequested)
            return;

        var router = _services.GetRequiredService<ChannelRouter>();
        await router.StartAsync(stoppingToken);

        var taskRunner = _services.GetRequiredService<Hexegg.Scheduler.ProactiveTaskRunner>();
        await taskRunner.StartAsync(stoppingToken);

        _logger.LogInformation("Hexegg engine running. Waiting for messages.");

        try
        {
            await Task.Delay(Timeout.Infinite, stoppingToken);
        }
        catch (OperationCanceledException)
        {
            _logger.LogInformation("Hexegg engine shutting down...");
        }

        await router.StopAsync(stoppingToken);
    }
}
