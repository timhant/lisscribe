using Lisscribe.Core.Abstractions;

namespace Lisscribe.App.Composition;

/// <summary>把会话事件接到键盘钩子的状态修复动作上。漏接没有任何报错，症状只是热键某天起不灵了。</summary>
/// <remarks>
/// 必须在 <c>SessionController.Start</c> 之后 <see cref="Connect"/>，事件按订阅先后派发：状态机先取消录音，
/// 这里再忘掉主键。反过来看门狗会以为用户说完了，把半句话送去识别并上屏到解锁后的窗口。
/// 各动作跑在会话监听自己的线程上，故都须是不等人的。
/// </remarks>
/// <param name="forgetHeldMainKey">
/// 忘掉主键还按着。只接会话中断，绝不接前台窗口变化：弹个通知就会截断正在说的话。
/// </param>
/// <param name="forgetModifiers">清空修饰键表。</param>
/// <param name="resyncModifiers">按物理状态撤掉粘住的修饰键。</param>
/// <param name="recoverAfterUserReturned">请求重装钩子。</param>
public sealed class HookRecoveryWiring(
    ISessionMonitor monitor,
    Action forgetHeldMainKey,
    Action forgetModifiers,
    Action resyncModifiers,
    Action recoverAfterUserReturned) : IDisposable
{
    private bool _connected;

    /// <summary>重复调用只接一次。</summary>
    public void Connect()
    {
        if (_connected)
        {
            return;
        }

        _connected = true;

        monitor.SessionLocked += OnInterrupted;
        monitor.SystemSuspending += OnInterrupted;
        monitor.ForegroundWindowChanged += OnForegroundWindowChanged;
        monitor.UserReturned += OnUserReturned;
    }

    public void Dispose()
    {
        monitor.SessionLocked -= OnInterrupted;
        monitor.SystemSuspending -= OnInterrupted;
        monitor.ForegroundWindowChanged -= OnForegroundWindowChanged;
        monitor.UserReturned -= OnUserReturned;
    }

    private void OnInterrupted(object? sender, EventArgs e)
    {
        forgetHeldMainKey();
        forgetModifiers();
    }

    private void OnForegroundWindowChanged(object? sender, EventArgs e) => resyncModifiers();

    private void OnUserReturned(object? sender, EventArgs e) => recoverAfterUserReturned();
}
