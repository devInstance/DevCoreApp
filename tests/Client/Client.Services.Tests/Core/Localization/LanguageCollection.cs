using Xunit;

namespace DevInstance.DevCoreApp.Client.Services.Tests.Core.Localization;

/// <summary>These tests change the default culture of the process, so nothing else may run next to them.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public class LanguageCollection
{
    public const string Name = "Language";
}
