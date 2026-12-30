using Lisscribe.Core.Asr;

namespace Lisscribe.Core.Hotkey;

/// <summary>为什么要重装钩子。几个原因可以同时挂着，故是标志位。</summary>
[Flags]
public enum HookReinstallReasons
{
    None = 0,

    /// <summary>自己的回调跑得太久，系统可能已把钩子摘了。</summary>
    CallbackOverrun = 1,

    /// <summary>系统有键按下而回调一次没来。</summary>
    SuspectedSilentRemoval = 2,

    /// <summary>用户解锁、休眠恢复或重新接入。</summary>
    UserReturned = 4,
}

public enum HookReinstallDecision
{
    /// <summary>没有待办。</summary>
    Idle,

    /// <summary>主键正按着，待办留到下一轮。</summary>
    Defer,

    Proceed,

    /// <summary>主键「按着」得太久，多半是 KEYUP 丢了。照装，并忘掉那次按住。</summary>
    ProceedAndForgetHeldKey,
}

/// <summary>待办的重装此刻该不该做。</summary>
public static class HookReinstallPolicy
{
    /// <summary>
    /// 主键「按着」最多等这么久。取各档最长录音再加 5 秒：那时录音早已到上限收尾，还按着只能是 KEYUP 丢了。
    /// 必须有这个上限，钩子真死了就永远等不到 KEYUP，无限期等下去热键便永远死了。
    /// </summary>
    public static readonly TimeSpan MaxDeferral =
        TimeSpan.FromSeconds(AsrEngines.All.Max(AsrEngines.MaxRecordingSeconds) + 5);

    public static HookReinstallDecision Decide(
        HookReinstallReasons reasons, bool mainKeyHeld, TimeSpan heldFor)
    {
        if (reasons == HookReinstallReasons.None)
        {
            return HookReinstallDecision.Idle;
        }

        // 回调超时是钩子可能已死的直接证据，一向立即重装，不等主键松开。
        if (!mainKeyHeld || reasons.HasFlag(HookReinstallReasons.CallbackOverrun))
        {
            return HookReinstallDecision.Proceed;
        }

        return heldFor < MaxDeferral
            ? HookReinstallDecision.Defer
            : HookReinstallDecision.ProceedAndForgetHeldKey;
    }

    /// <summary>写进日志的原因，多个之间用顿号隔开。</summary>
    public static string Describe(HookReinstallReasons reasons)
    {
        var parts = new List<string>();

        if (reasons.HasFlag(HookReinstallReasons.CallbackOverrun))
        {
            parts.Add("回调超时");
        }

        if (reasons.HasFlag(HookReinstallReasons.SuspectedSilentRemoval))
        {
            parts.Add("疑似静默摘除");
        }

        if (reasons.HasFlag(HookReinstallReasons.UserReturned))
        {
            parts.Add("会话恢复");
        }

        return string.Join("、", parts);
    }
}