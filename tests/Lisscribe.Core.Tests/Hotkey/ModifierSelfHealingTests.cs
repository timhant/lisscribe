using Lisscribe.Core.Hotkey;
using Xunit;

namespace Lisscribe.Core.Tests.Hotkey;

/// <summary>主键到来时的修饰键自愈。热键取用户真在用的 Alt+/。</summary>
public sealed class ModifierSelfHealingTests
{
    private readonly ModifierKeyTracker _tracker = new();

    private readonly HotkeyMatcher _matcher = new(new HotkeyCombination(ModifierKeys.Alt, "/"));

    private readonly ModifierSelfHealing _healing;

    private ModifierKeys _physical;

    private int _reads;

    public ModifierSelfHealingTests() => _healing = new ModifierSelfHealing(_tracker, () =>
    {
        _reads++;

        return _physical;
    });

    [Fact]
    public void AStuckWin_IsHealedByTheMainKeyItself()
    {
        // Win+L 锁屏把 Win 的 KEYUP 丢了，此后 Alt+/ 从来对不上。
        _tracker.OnKeyDown(ModifierKeys.Win);
        _tracker.OnKeyDown(ModifierKeys.Alt);
        _physical = ModifierKeys.Alt;

        var action = _healing.Evaluate(_matcher, "/", isKeyDown: true, out var correction);

        Assert.Equal(KeyAction.SuppressAndPress, action);
        Assert.Equal(new ModifierCorrection(ModifierKeys.Win | ModifierKeys.Alt, ModifierKeys.Alt), correction);
        Assert.Equal(ModifierKeys.Alt, _tracker.Current);
    }

    [Fact]
    public void AMissedAlt_IsHealedToo()
    {
        _physical = ModifierKeys.Alt;

        Assert.Equal(
            KeyAction.SuppressAndPress,
            _healing.Evaluate(_matcher, "/", isKeyDown: true, out var correction));

        Assert.Equal(new ModifierCorrection(ModifierKeys.None, ModifierKeys.Alt), correction);
    }

    [Fact]
    public void AShiftThatIsReallyDown_StillDoesNotMatch()
    {
        _tracker.OnKeyDown(ModifierKeys.Shift);
        _tracker.OnKeyDown(ModifierKeys.Alt);
        _physical = ModifierKeys.Shift | ModifierKeys.Alt;

        Assert.Equal(
            KeyAction.PassThrough,
            _healing.Evaluate(_matcher, "/", isKeyDown: true, out var correction));

        // 问过一次，而表本来就对，故没有校正可报。
        Assert.Equal(1, _reads);
        Assert.Null(correction);
    }

    [Fact]
    public void WhenItStillDoesNotMatchAfterTheCorrection_TheKeyPassesThrough()
    {
        _tracker.OnKeyDown(ModifierKeys.Win);
        _physical = ModifierKeys.None;

        Assert.Equal(
            KeyAction.PassThrough,
            _healing.Evaluate(_matcher, "/", isKeyDown: true, out var correction));

        Assert.Equal(new ModifierCorrection(ModifierKeys.Win, ModifierKeys.None), correction);
    }

    [Fact]
    public void ThePhysicalState_IsReadOnlyForAFreshMainKeyPressThatDoesNotMatch()
    {
        // 阳性对照：对不上时确实会读，否则下面几个 0 次什么也不说明。
        _healing.Evaluate(_matcher, "/", isKeyDown: true, out _);
        Assert.Equal(1, _reads);
        _healing.Evaluate(_matcher, "/", isKeyDown: false, out _);

        // 别的键不关热键的事。
        _healing.Evaluate(_matcher, "A", isKeyDown: true, out _);

        // 匹配时一个系统调用也不加。
        _tracker.OnKeyDown(ModifierKeys.Alt);
        Assert.Equal(KeyAction.SuppressAndPress, _healing.Evaluate(_matcher, "/", isKeyDown: true, out _));

        // 录音途中先松开了 Alt，主键的重复投递不值得逐次去问。
        _tracker.OnKeyUp(ModifierKeys.Alt);
        Assert.Equal(KeyAction.Suppress, _healing.Evaluate(_matcher, "/", isKeyDown: true, out _));
        Assert.Equal(KeyAction.SuppressAndRelease, _healing.Evaluate(_matcher, "/", isKeyDown: false, out _));

        // 暂停中主键一律放行。
        _matcher.PassThrough = true;
        _healing.Evaluate(_matcher, "/", isKeyDown: true, out _);

        Assert.Equal(1, _reads);
    }

    [Fact]
    public void KeepOnly_ClearsWhatIsNotDown_AndNeverAddsAnything()
    {
        _tracker.OnKeyDown(ModifierKeys.Win);
        _tracker.OnKeyDown(ModifierKeys.Alt);

        _tracker.KeepOnly(ModifierKeys.Alt | ModifierKeys.Shift);

        // Shift 不补：补错一个，单按主键就会误触发热键，而少记的由主键到来时补上。
        Assert.Equal(ModifierKeys.Alt, _tracker.Current);
    }
}
