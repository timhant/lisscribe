using System.Runtime.InteropServices;
using Lisscribe.Platform.Native;

namespace Lisscribe.Platform;

/// <summary>
/// <see cref="KeyboardHook"/> 用到的全部系统调用。抽成接口只为测试：真钩子一装就看见用户的每次按键，日常那一跑不能碰。
/// 缝落在系统边界上，泵线程、重装、判定与派发跑的都是真代码。
/// </summary>
internal interface IKeyboardHookApi
{
    /// <summary>失败返回 0，<paramref name="error"/> 是 Win32 错误码。</summary>
    nint Install(User32.HookProc callback, out int error);

    /// <summary>句柄已被系统摘除时返回 false。</summary>
    bool Uninstall(nint handle);

    nint CallNext(int nCode, nint wParam, nint lParam);

    short GetAsyncKeyState(ushort virtualKey);

    /// <summary>返回实际发出的事件数，<paramref name="error"/> 是 Win32 错误码。</summary>
    uint SendInput(INPUT[] inputs, out int error);
}

internal sealed class KeyboardHookApi : IKeyboardHookApi
{
    public static readonly KeyboardHookApi Instance = new();

    public nint Install(User32.HookProc callback, out int error)
    {
        // hMod 传 0 可行，流传甚广的 ERROR_HOOK_NEEDS_HMOD(1428) 不复现。
        var handle = User32.SetWindowsHookEx(User32.WH_KEYBOARD_LL, callback, nint.Zero, 0);

        error = handle == nint.Zero ? Marshal.GetLastWin32Error() : 0;

        return handle;
    }

    public bool Uninstall(nint handle) => User32.UnhookWindowsHookEx(handle);

    public nint CallNext(int nCode, nint wParam, nint lParam) =>
        User32.CallNextHookEx(nint.Zero, nCode, wParam, lParam);

    public short GetAsyncKeyState(ushort virtualKey) => User32.GetAsyncKeyState(virtualKey);

    public uint SendInput(INPUT[] inputs, out int error)
    {
        var sent = User32.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<INPUT>());

        error = Marshal.GetLastWin32Error();

        return sent;
    }
}