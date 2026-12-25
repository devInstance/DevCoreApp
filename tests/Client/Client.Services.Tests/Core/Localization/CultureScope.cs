using System.Globalization;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

/// <summary>Runs a test in one language and puts the previous one back.</summary>
public sealed class CultureScope : IDisposable
{
    private readonly (CultureInfo, CultureInfo, CultureInfo?, CultureInfo?) before = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture,
        CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture);

    public CultureScope(string culture) => CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);

    public void Dispose() => (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture,
        CultureInfo.DefaultThreadCurrentCulture, CultureInfo.DefaultThreadCurrentUICulture) = before;
}
