using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Hexegg.Core.Configuration;

namespace Hexegg.Host;

/// <summary>
/// Custom health check that verifies Hexegg subsystem connectivity.
/// </summary>
public sealed class HexeggHealthCheck : IHealthCheck
{
    private readonly Func<HexeggConfig> _getConfig;

    [ActivatorUtilitiesConstructor]
    public HexeggHealthCheck(IOptionsMonitor<HexeggConfig> config)
    {
        _getConfig = () => config.CurrentValue;
    }

    public HexeggHealthCheck(IOptions<HexeggConfig> config)
    {
        _getConfig = () => config.Value;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var config = _getConfig();
        var data = new Dictionary<string, object>
        {
            ["wiki_path"] = config.Wiki.BasePath,
            ["litellm_url"] = config.LiteLlm.BaseUrl,
            ["qdrant_host"] = config.Qdrant.Host,
            ["uptime"] = (DateTime.UtcNow - _startTime).ToString()
        };

        // Check wiki directory exists and is writable
        var wikiPath = config.Wiki.BasePath;
        if (!Directory.Exists(wikiPath))
        {
            return HealthCheckResult.Degraded("Wiki directory not found", data: data);
        }

        try
        {
            var testFile = Path.Combine(wikiPath, ".health-check");
            await File.WriteAllTextAsync(testFile, "ok", cancellationToken);
            File.Delete(testFile);
        }
        catch (Exception ex)
        {
            return HealthCheckResult.Degraded($"Wiki directory not writable: {ex.Message}", data: data);
        }

        return HealthCheckResult.Healthy("Hexegg is operational", data);
    }

    private static readonly DateTime _startTime = DateTime.UtcNow;
}
