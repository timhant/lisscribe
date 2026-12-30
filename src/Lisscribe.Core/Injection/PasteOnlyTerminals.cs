namespace Lisscribe.Core.Injection;

/// <summary>逐字发送会丢字、须改走剪贴板粘贴的终端类程序。</summary>
/// <remarks>
/// 现象：往 Orca（Electron + xterm.js）里的 TUI 逐字发送，系统报成功而一个字也没进去，同一窗口粘贴则正常。
/// 推断（读 xterm.js 代码所得，未做按键实测）：TUI 开启 win32-input-mode 或 kitty 键盘协议后，终端按 keydown 自行编码，
/// 而 KEYEVENTF_UNICODE 的合成键没有正常键码，字符便丢了。发送方无从察觉，故按进程名绕开。
/// </remarks>
public static class PasteOnlyTerminals
{
    private const string ExecutableSuffix = ".exe";

    /// <summary>
    /// 收录标准：内嵌终端，且 Ctrl+V 默认即粘贴。conhost 与 mintty 不收，它们的 Ctrl+V 未必是粘贴。
    /// </summary>
    private static readonly HashSet<string> ProcessNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Orca",
        "WindowsTerminal",
        "Code",
        "Cursor",
        "Windsurf",
        "Hyper",
        "Tabby",
    };

    /// <summary>忽略大小写与 .exe 后缀。取不到进程名（null）按未命中处理。</summary>
    public static bool Contains(string? processName)
    {
        if (processName is null)
        {
            return false;
        }

        var name = processName.EndsWith(ExecutableSuffix, StringComparison.OrdinalIgnoreCase)
            ? processName[..^ExecutableSuffix.Length]
            : processName;

        return ProcessNames.Contains(name);
    }
}
