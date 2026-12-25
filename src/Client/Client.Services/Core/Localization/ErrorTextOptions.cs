namespace DevInstance.DevCoreApp.Client.Services.Core.Localization;

/// <summary>
/// Where <see cref="ErrorTranslator"/> looks for error texts. A product adds the class that names its own
/// resources: <c>services.Configure&lt;ErrorTextOptions&gt;(o => o.Resources.Add(typeof(InvoiceErrors)))</c>.
/// </summary>
public class ErrorTextOptions
{
    public List<Type> Resources { get; } = [typeof(ErrorMessages)];
}
