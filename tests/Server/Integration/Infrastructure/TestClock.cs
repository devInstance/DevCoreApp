using DevInstance.DevCoreApp.Shared.Utils.Core;

namespace DevInstance.DevCoreApp.Integration.Tests.Infrastructure;

/// <summary>A clock the test can move.</summary>
public sealed class TestClock : ITimeProvider
{
    public DateTime CurrentTime { get; set; } = DateTime.UtcNow;
    public int UtcTimeOffset => 0;
}
