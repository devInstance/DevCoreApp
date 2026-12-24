using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.FeatureFlags;

public interface IFeatureFlagService
{
    Task<bool> IsEnabledAsync(string name);

    /// <summary>Names of every flag that is on for the current user and organization.</summary>
    Task<IReadOnlyList<string>> GetEnabledFlagsAsync();

    void InvalidateCache(string name);
}
