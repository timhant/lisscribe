namespace Lisscribe.Core.Hotkey;

/// <summary>
/// 修饰键按下状态表。
///
/// 为何需要它：MSDN LowLevelKeyboardProc 明载「the callback function is called before the
/// asynchronous state of the key is updated」，故钩子回调内调 GetAsyncKeyState 得到的是过期值；
/// GetKeyState 更不可用（线程局部输入状态，钩子线程无输入队列关联）。只能自行累积。
///
/// 该表必然会失同步（KEYUP 在锁屏 / UAC / secure desktop / RDP 断开时不会送达），
/// 故须有校正出口：回调之外的线程用 <see cref="KeepOnly"/>，主键到来时由 <see cref="ModifierSelfHealing"/> 在回调线程上用 <see cref="Resync"/>。
/// </summary>
public sealed class ModifierKeyTracker
{
    private ModifierKeys _current = ModifierKeys.None;
    private readonly Lock _gate = new();

    public ModifierKeys Current
    {
        get { lock (_gate) { return _current; } }
    }

    public void OnKeyDown(ModifierKeys key)
    {
        lock (_gate) { _current |= key; }
    }

    public void OnKeyUp(ModifierKeys key)
    {
        lock (_gate) { _current &= ~key; }
    }

    /// <summary>用物理状态整表覆盖。只许在钩子回调线程上用，理由见 <see cref="KeepOnly"/>。</summary>
    public void Resync(ModifierKeys physicalState)
    {
        lock (_gate) { _current = physicalState; }
    }

    /// <summary>只撤不添：物理上没按着的一律清掉，表里没有的不补。</summary>
    /// <remarks>
    /// 供回调之外的线程用。取物理状态与落账之间修饰键可能恰好松开，整表覆盖会把它重新写成按着，此后单按主键就误触发热键。
    /// 少记的修饰键无妨，主键到来时 <see cref="ModifierSelfHealing"/> 会补上。
    /// </remarks>
    public void KeepOnly(ModifierKeys physicalState)
    {
        lock (_gate) { _current &= physicalState; }
    }

    public void Reset() => Resync(ModifierKeys.None);
}
