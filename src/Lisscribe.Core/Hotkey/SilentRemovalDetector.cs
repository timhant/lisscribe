namespace Lisscribe.Core.Hotkey;

/// <summary>判断钩子是不是被系统悄悄摘了：系统确有键按下，而回调计数一次没增。</summary>
/// <remarks>
/// 基线取自扫描之前、比较取自扫描之后，故扫描途中到来的按键不会误报。
/// 疑过一次之后闭嘴，直到再见到回调：重装过仍没有回调，每轮再拆装一次也不会更好。
/// 单线程使用，由调用方保证各轮不重叠。
/// </remarks>
public sealed class SilentRemovalDetector
{
    /// <summary>上一轮扫描之前的回调计数，null 即还没有基线。</summary>
    private long? _baseline;

    /// <summary>已经疑过一次，等着再见到回调。</summary>
    private bool _silenced;

    /// <param name="readCallbackCount">读钩子回调至今跑过的次数。</param>
    /// <param name="scanPressedKeys">自上次扫描以来有没有键按下过。必须每轮都扫完全部键位，否则旧账会留到下一轮。</param>
    /// <returns>疑似被摘除时返回 true。首轮只取基线，扫到的是装钩子之前的旧账。</returns>
    public bool Observe(Func<long> readCallbackCount, Func<bool> scanPressedKeys)
    {
        var before = readCallbackCount();
        var pressed = scanPressedKeys();
        var after = readCallbackCount();

        var previous = _baseline;
        _baseline = before;

        if (previous is null)
        {
            return false;
        }

        if (after != previous)
        {
            _silenced = false;

            return false;
        }

        if (!pressed || _silenced)
        {
            return false;
        }

        _silenced = true;

        return true;
    }
}
