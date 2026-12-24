using DevInstance.LogScope;
using System;

namespace DevInstance.DevCoreApp.Shared.TestUtils.Core
{
    public class IScopeLogMock : IScopeLog
    {
        public string Name { get { return ""; } }

        public LogLevel Level => throw new NotImplementedException();

        public string Id => "id";

        public void Dispose()
        {
        }

        public void Line(LogLevel level, string message)
        {
        }

        public void Line(string message)
        {
        }

        public IScopeLog Scope(LogLevel level, string scope)
        {
            return new IScopeLogMock();
        }

        public IScopeLog Scope(string scope)
        {
            return new IScopeLogMock();
        }
    }
}
