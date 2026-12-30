using Lisscribe.Core.Hotkey;
using Xunit;

namespace Lisscribe.Core.Tests.Hotkey;

public sealed class HookReinstallPolicyTests
{
    private static readonly TimeSpan Short = TimeSpan.FromSeconds(2);

    [Theory]
    [InlineData(HookReinstallReasons.None, false, 0, HookReinstallDecision.Idle)]
    [InlineData(HookReinstallReasons.SuspectedSilentRemoval, false, 0, HookReinstallDecision.Proceed)]
    [InlineData(HookReinstallReasons.UserReturned, false, 0, HookReinstallDecision.Proceed)]

    // 主键按着就让它录完。
    [InlineData(HookReinstallReasons.SuspectedSilentRemoval, true, 2, HookReinstallDecision.Defer)]
    [InlineData(HookReinstallReasons.UserReturned, true, 64, HookReinstallDecision.Defer)]

    // 最长录音 60 秒早已收尾，还「按着」只能是 KEYUP 丢了。无限期等下去热键就永远死了。
    [InlineData(HookReinstallReasons.SuspectedSilentRemoval, true, 65, HookReinstallDecision.ProceedAndForgetHeldKey)]
    [InlineData(HookReinstallReasons.UserReturned, true, 600, HookReinstallDecision.ProceedAndForgetHeldKey)]

    // 回调超时那条路一向立即重装，主键按着也不等。
    [InlineData(HookReinstallReasons.CallbackOverrun, true, 2, HookReinstallDecision.Proceed)]
    [InlineData(HookReinstallReasons.CallbackOverrun | HookReinstallReasons.UserReturned, true, 2, HookReinstallDecision.Proceed)]
    public void Decide(HookReinstallReasons reasons, bool held, int heldSeconds, HookReinstallDecision expected) =>
        Assert.Equal(expected, HookReinstallPolicy.Decide(reasons, held, TimeSpan.FromSeconds(heldSeconds)));

    [Fact]
    public void TheDeferralLimit_OutlastsTheLongestRecording()
    {
        Assert.Equal(TimeSpan.FromSeconds(65), HookReinstallPolicy.MaxDeferral);
        Assert.True(Short < HookReinstallPolicy.MaxDeferral);
    }

    [Theory]
    [InlineData(HookReinstallReasons.CallbackOverrun, "回调超时")]
    [InlineData(HookReinstallReasons.SuspectedSilentRemoval, "疑似静默摘除")]
    [InlineData(HookReinstallReasons.UserReturned, "会话恢复")]
    [InlineData(HookReinstallReasons.SuspectedSilentRemoval | HookReinstallReasons.UserReturned, "疑似静默摘除、会话恢复")]
    public void Describe(HookReinstallReasons reasons, string expected) =>
        Assert.Equal(expected, HookReinstallPolicy.Describe(reasons));
}
