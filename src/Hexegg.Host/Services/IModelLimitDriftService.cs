using Hexegg.Host.Models.Routing;

namespace Hexegg.Host.Services;

public interface IModelLimitDriftService
{
    /// <summary>Run the drift script in dry-run mode and return the field-level diff.</summary>
    Task<DriftReport> PreviewDriftAsync(CancellationToken ct = default);
}
