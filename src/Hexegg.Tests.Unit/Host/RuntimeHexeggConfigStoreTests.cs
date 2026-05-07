using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Hexegg.Core.Configuration;
using Hexegg.Host.Services;

namespace Hexegg.Tests.Unit.Host;

public class RuntimeHexeggConfigStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly HexeggHostPaths _paths;

    public RuntimeHexeggConfigStoreTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"hexegg_runtimecfg_{Guid.NewGuid():N}");
        _paths = new HexeggHostPaths
        {
            DataDirectory = _tempDir,
            AgentsDirectory = Path.Combine(_tempDir, "agents"),
            RuntimeConfigPath = Path.Combine(_tempDir, "runtime-settings.json"),
            OnboardingStatePath = Path.Combine(_tempDir, "onboarding-state.json")
        };
    }

    [Fact]
    public async Task SaveAsync_WritesRuntimeSettingsFile()
    {
        var current = new HexeggConfig
        {
            LiteLlm = new LiteLlmConfig { BaseUrl = "http://litellm:4000", ApiKey = "key" },
            Qdrant = new QdrantConfig { Host = "qdrant", Port = 6334 },
            Signal = new SignalConfig
            {
                Enabled = false,
                CliPath = "/usr/local/bin/signal-cli",
                Account = "",
                AllowedSenders = ["+15551234567"]
            },
            Wiki = new WikiConfig { BasePath = "/app/data/wiki" },
            Context = new ContextConfig(),
            Scheduler = new SchedulerConfig()
        };

        var store = new RuntimeHexeggConfigStore(
            new TestOptionsMonitor(current),
            _paths,
            NullLogger<RuntimeHexeggConfigStore>.Instance);

        await store.SaveAsync(current, CancellationToken.None);

        Assert.True(File.Exists(_paths.RuntimeConfigPath));
        var json = await File.ReadAllTextAsync(_paths.RuntimeConfigPath);
        using var doc = JsonDocument.Parse(json);
        Assert.True(doc.RootElement.TryGetProperty("hexegg", out var hexegg));
        var sender = hexegg.GetProperty("signal")
            .GetProperty("allowedSenders")[0]
            .GetString();
        Assert.Equal("+15551234567", sender);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, recursive: true);
    }

    private sealed class TestOptionsMonitor : IOptionsMonitor<HexeggConfig>
    {
        private readonly HexeggConfig _value;

        public TestOptionsMonitor(HexeggConfig value)
        {
            _value = value;
        }

        public HexeggConfig CurrentValue => _value;
        public HexeggConfig Get(string? name) => _value;
        public IDisposable? OnChange(Action<HexeggConfig, string?> listener) => null;
    }
}
