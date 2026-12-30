using Lisscribe.App.Composition;
using Lisscribe.Core.Tests.Fakes;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Lisscribe.App.Tests;

/// <summary>日志要分得清进程死活：起时一条，正常退出时一条，中间断掉的就是没正常退出。</summary>
public sealed class ProcessLifetimeLogTests
{
    private readonly RecordingLogger<ProcessLifetimeLog> _logger = new();

    [Fact]
    public void Starting_LeavesTheVersionAndTheProcessId()
    {
        new ProcessLifetimeLog(_logger, "1.2.3", 4567).LogStarted();

        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("已启动", entry.Message);
        Assert.Contains("1.2.3", entry.Message);
        Assert.Contains("4567", entry.Message);
    }

    [Fact]
    public async Task ExitingNormally_LeavesALine_WhileTheLogIsStillOpen()
    {
        var logClosed = false;
        var linesWhenClosed = 0;
        var closeLog = new Closing(() =>
        {
            logClosed = true;
            linesWhenClosed = _logger.Entries.Count;
        });

        var sequence = new ShutdownSequence(
            detachTray: () => { },
            stopTranscription: _ => Task.FromResult(true),
            shutdownController: _ => Task.CompletedTask,
            releaseInOrder: [new ProcessLifetimeLog(_logger, "1.2.3", 4567), closeLog],
            new RecordingLogger<ShutdownSequence>());

        await sequence.RunAsync();

        Assert.True(logClosed);
        Assert.Equal(1, linesWhenClosed);
        Assert.Contains("正常退出", _logger.Entries[0].Message);
        Assert.Contains("4567", _logger.Entries[0].Message);
    }

    private sealed class Closing(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }
}
