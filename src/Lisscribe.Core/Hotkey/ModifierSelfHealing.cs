namespace Lisscribe.Core.Hotkey;

/// <summary>一次修饰键表校正的前后值，供日志留痕。</summary>
public readonly record struct ModifierCorrection(ModifierKeys Before, ModifierKeys After);

/// <summary>主键到来而修饰键对不上时，按物理状态校正修饰键表再判一次。</summary>
/// <remarks>
/// 修饰键的 KEYUP 会丢（Win+L 锁屏、UAC、远程断开），丢了便永久粘在表里，热键从此静默不匹配。
/// 此刻读得准：MSDN 说回调先于「当前这个键」的异步状态更新，而当前键是主键，先前各修饰键事件都已落账。
/// 只在不匹配时读，匹配时一个系统调用也不加。须在钩子回调线程上调。
/// </remarks>
public sealed class ModifierSelfHealing(ModifierKeyTracker tracker, Func<ModifierKeys> readPhysicalState)
{
    /// <summary><paramref name="correction"/> 仅在表真被改动时非 null。</summary>
    public KeyAction Evaluate(
        HotkeyMatcher matcher, string keyName, bool isKeyDown, out ModifierCorrection? correction)
    {
        correction = null;

        var before = tracker.Current;

        if (matcher.IsRejectedOnlyByModifiers(keyName, isKeyDown, before))
        {
            var physical = readPhysicalState();

            if (physical != before)
            {
                tracker.Resync(physical);
                correction = new ModifierCorrection(before, physical);
            }
        }

        return matcher.Evaluate(keyName, isKeyDown, tracker.Current);
    }
}