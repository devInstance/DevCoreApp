using DevInstance.LogScope;

namespace DevInstance.DevCoreApp.Shared.TestUtils.Core
{
    public class IScopeManagerMock : IScopeManager
    {
        public ILogProvider Provider => null;

        public LogLevel BaseLevel => LogLevel.DEBUG;

        public IScopeLog CreateLogger(string scope)
        {
            return new IScopeLogMock();
        }

        public IScopeLog CreateLogger(string scope, LogLevel levelOverride)
        {
            return new IScopeLogMock();
        }
    }
}
