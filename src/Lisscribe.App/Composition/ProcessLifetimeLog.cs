using System.Reflection;
using Microsoft.Extensions.Logging;

namespace Lisscribe.App.Composition;

/// <summary>进程起止各留一条日志。有启动而没有退出，就是没正常退出。</summary>
/// <remarks>排在日志工厂之前释放，否则退出那条写不出去。</remarks>
public sealed class ProcessLifetimeLog(ILogger logger, string version, int processId) : IDisposable
{
    /// <summary>本程序的版本，出自 Directory.Build.props。</summary>
    public static string CurrentVersion =>
        typeof(ProcessLifetimeLog).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? "未知";

    public void LogStarted() =>
        logger.LogInformation("lisscribe {Version} 已启动，PID {ProcessId}", version, processId);

    public void Dispose() =>
        logger.LogInformation("lisscribe {Version} 正常退出，PID {ProcessId}", version, processId);
}
