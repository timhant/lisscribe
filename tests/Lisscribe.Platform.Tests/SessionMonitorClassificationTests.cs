using Microsoft.Win32;
using Xunit;

namespace Lisscribe.Platform.Tests;

/// <summary>
/// 哪种会话切换算「离开」、哪种算「回来」。直接喂原因，不 Start、不投消息，故不需要桌面。
/// 「系统的消息真能走到这里」由 <see cref="SessionMonitorTests"/> 守着。
/// </summary>
public sealed class SessionMonitorClassificationTests : IDisposable
{
    private readonly SessionMonitor _monitor = new(new RecordingLogger<SessionMonitor>());

    private readonly List<string> _events = [];

    public SessionMonitorClassificationTests()
    {
        _monitor.SessionLocked += (_, _) => _events.Add("locked");
        _monitor.SystemSuspending += (_, _) => _events.Add("suspending");
        _monitor.UserReturned += (_, _) => _events.Add("returned");
    }

    public void Dispose() => _monitor.Dispose();

    [Theory]
    [InlineData(SessionSwitchReason.SessionUnlock)]
    [InlineData(SessionSwitchReason.ConsoleConnect)]
    [InlineData(SessionSwitchReason.RemoteConnect)]
    public void ComingBack_RaisesOnlyUserReturned(SessionSwitchReason reason)
    {
        _monitor.HandleSessionSwitch(reason);

        // 不许连带报锁屏：那会取消用户刚开口的这次录音。
        Assert.Equal(["returned"], _events);
    }

    [Theory]
    [InlineData(SessionSwitchReason.SessionLock)]
    [InlineData(SessionSwitchReason.SessionLogoff)]
    [InlineData(SessionSwitchReason.RemoteDisconnect)]
    [InlineData(SessionSwitchReason.ConsoleDisconnect)]
    public void Leaving_RaisesOnlySessionLocked(SessionSwitchReason reason)
    {
        _monitor.HandleSessionSwitch(reason);

        Assert.Equal(["locked"], _events);
    }

    [Fact]
    public void Resuming_RaisesOnlyUserReturned()
    {
        _monitor.HandlePowerMode(PowerModes.StatusChange);
        Assert.Empty(_events);

        _monitor.HandlePowerMode(PowerModes.Suspend);
        _monitor.HandlePowerMode(PowerModes.Resume);

        Assert.Equal(["suspending", "returned"], _events);
    }

    [Fact]
    public void ASubscriberThatThrows_DoesNotEscape()
    {
        var logger = new RecordingLogger<SessionMonitor>();
        using var monitor = new SessionMonitor(logger);
        var boom = new InvalidOperationException("订阅者炸了");
        monitor.UserReturned += (_, _) => throw boom;

        monitor.HandleSessionSwitch(SessionSwitchReason.SessionUnlock);
        monitor.HandlePowerMode(PowerModes.Resume);

        Assert.Equal(2, logger.TimesRecorded(boom));
    }
}
