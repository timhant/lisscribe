using Lisscribe.Core.Abstractions;
using Lisscribe.Core.Config;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Lisscribe.Platform.Tests;

/// <summary>
/// 选路器。纯逻辑，不碰输入队列也不碰剪贴板，故不进
/// <see cref="InjectedInputCollection"/>，可与别的测试并行。
///
/// 之所以能这样测：本类的两路依赖声明成 <see cref="ITextInjector"/> 而不是计划写的
/// 两个具体类。计划那个签名让选路无法在不真的注入的前提下验证——而选路恰恰是这三个类里
/// 唯一一段纯逻辑，把它绑死在真注入上是白扔掉的覆盖。
/// </summary>
public sealed class CompositeTextInjectorTests
{
    private static OutputSection Output(string mode) =>
        new(mode, RestoreClipboard: true, TrimTrailingPunctuation: true, TrimPunctuationMaxChars: 8);

    private static CompositeTextInjector NewComposite(
        string mode, ITextInjector sendInput, ITextInjector clipboard,
        IWindowProbe? probe = null, ILogger<CompositeTextInjector>? logger = null) =>
        new(Output(mode), sendInput, clipboard, probe ?? new ProcessNameProbe(() => "notepad"),
            logger ?? new RecordingLogger<CompositeTextInjector>());

    [Theory]
    [InlineData("Orca")]
    [InlineData("ORCA.EXE")]
    public async Task InSendInputMode_AListedTerminal_IsPastedInto(string processName)
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var logger = new RecordingLogger<CompositeTextInjector>();
        var composite = NewComposite(
            "SendInput", sendInput, clipboard, new ProcessNameProbe(() => processName), logger);

        await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        // 真目标原样传下去：要的是粘贴，不是只复制。
        Assert.Equal([("文本", 0x1234)], clipboard.Calls);
        Assert.Empty(sendInput.Calls);

        Assert.Equal(1, logger.CountOf(LogLevel.Information));
        Assert.Contains(processName, logger.Describe());

        // 识别出的文字不许进日志。
        Assert.DoesNotContain("文本", logger.Describe());
    }

    [Fact]
    public async Task InSendInputMode_WhenTheProcessNameIsUnknown_StaysWithSendInput()
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);

        await NewComposite("SendInput", sendInput, clipboard, new ProcessNameProbe(() => null))
            .InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234)], sendInput.Calls);
        Assert.Empty(clipboard.Calls);
    }

    [Fact]
    public async Task InSendInputMode_WhenAskingForTheProcessNameThrows_StaysWithSendInput()
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var asked = 0;
        var probe = new ProcessNameProbe(() =>
        {
            asked++;

            throw new InvalidOperationException("进程刚退出");
        });

        await NewComposite("SendInput", sendInput, clipboard, probe)
            .InjectAsync("文本", 0x1234, CancellationToken.None);

        // 真问过才算验到了「抛也不碍事」。
        Assert.Equal(1, asked);
        Assert.Equal([("文本", 0x1234)], sendInput.Calls);
        Assert.Empty(clipboard.Calls);
    }

    [Fact]
    public async Task InClipboardMode_AListedTerminal_ChangesNothing()
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var logger = new RecordingLogger<CompositeTextInjector>();

        await NewComposite("Clipboard", sendInput, clipboard, new ProcessNameProbe(() => "Orca"), logger)
            .InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234)], clipboard.Calls);
        Assert.Equal(0, logger.CountOf(LogLevel.Information));
    }

    [Fact]
    public async Task WhenFocusLeavesAListedTerminal_TheTextIsCopiedOnce()
    {
        // 改走剪贴板之后仍撞上焦点竞态：粘贴那次一个字没写，兜底只复制一次，原因码照旧。
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(target => target == nint.Zero ? InjectResult.Ok : InjectResult.FocusChanged);

        var result = await NewComposite("SendInput", sendInput, clipboard, new ProcessNameProbe(() => "Orca"))
            .InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234), ("文本", nint.Zero)], clipboard.Calls);
        Assert.Empty(sendInput.Calls);
        Assert.Equal(InjectResult.FocusChanged, result);
    }

    [Fact]
    public async Task InSendInputMode_WithARealTarget_GoesToSendInput()
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234)], sendInput.Calls);
        Assert.Empty(clipboard.Calls);
    }

    [Fact]
    public async Task InClipboardMode_WithARealTarget_GoesToClipboard()
    {
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("Clipboard", sendInput, clipboard);

        await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234)], clipboard.Calls);
        Assert.Empty(sendInput.Calls);
    }

    [Fact]
    public async Task WithZeroTarget_GoesToClipboardEvenInSendInputMode()
    {
        // targetWindow == 0 是状态机的约定信号：「焦点已切换 / 目标不可注入 / 结果过期，
        // 只复制给用户」。此时无论配置如何都必须走剪贴板，否则那三种情形一律无声丢字。
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        await composite.InjectAsync("文本", nint.Zero, CancellationToken.None);

        Assert.Equal([("文本", nint.Zero)], clipboard.Calls);
        Assert.Empty(sendInput.Calls);
    }

    [Fact]
    public async Task ForAnUnknownMode_FallsBackToSendInput()
    {
        // ConfigValidator 只放行 "SendInput" / "Clipboard"，但选路器不该指望上游一定拦住。
        // 回落到哪一侧要有个明确答案，否则日后加第三种模式时是静默走剪贴板还是静默走注入
        // 全凭读代码的人猜。这里把答案钉成 SendInput（默认配置就是它）。
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("八字还没一撇", sendInput, clipboard);

        await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234)], sendInput.Calls);
        Assert.Empty(clipboard.Calls);
    }

    [Fact]
    public async Task ReturnsWhateverTheChosenInjectorReturned()
    {
        // 把下层的结果吞掉、一律返回 Ok，是本层最容易复发的毛病：上屏没成功而会话记成成功。
        //
        // 这里刻意只用 Failed 与 Ok 两个**不触发兜底**的码：FocusChanged /
        // IntegrityLevelTooLow 现在会被本层接管并改投剪贴板，拿它们验「原样返回」
        // 就是在验另一件事了（那件事由 WhenSendInputReportsFocusChanged_… 等四条负责）。
        var sendInput = new RecordingInjector(InjectResult.Failed);
        var clipboard = new RecordingInjector(InjectResult.Ok);

        Assert.Equal(
            InjectResult.Failed,
            await NewComposite("SendInput", sendInput, clipboard)
                .InjectAsync("文本", 0x1234, CancellationToken.None));

        Assert.Equal(
            InjectResult.Ok,
            await NewComposite("Clipboard", sendInput, clipboard)
                .InjectAsync("文本", 0x1234, CancellationToken.None));
    }

    [Fact]
    public async Task WhenSendInputReportsFocusChanged_TheTextGoesToTheClipboardInstead()
    {
        // **契约闭合。** InjectResult.FocusChanged 的枚举注释写着「文本已转入剪贴板」，
        // 而单个注入器返回它时都在写剪贴板之前就返回了，一个字也没放进去。
        // 不在这一层兜住，SessionController 会对非 Ok 一律 EnterFailedIfStillMine，
        // 用户看到「上屏失败：FocusChanged」而识别结果彻底丢。
        var sendInput = new RecordingInjector(InjectResult.FocusChanged);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        var result = await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        // 兜底必须走 targetWindow = 0（只复制不粘贴）：注入本来就发不出去，再试一次没有意义。
        Assert.Equal([("文本", nint.Zero)], clipboard.Calls);

        // 兜底成功后原因码原样返回——此时那句「文本已转入剪贴板」才是真的。
        Assert.Equal(InjectResult.FocusChanged, result);
    }

    [Fact]
    public async Task WhenSendInputReportsIntegrityLevelTooLow_TheTextGoesToTheClipboardInstead()
    {
        var sendInput = new RecordingInjector(InjectResult.IntegrityLevelTooLow);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        var result = await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", nint.Zero)], clipboard.Calls);
        Assert.Equal(InjectResult.IntegrityLevelTooLow, result);
    }

    [Fact]
    public async Task WhenTheClipboardRouteAlsoReportsFocusChanged_ItStillFallsBackToCopyOnly()
    {
        // 配成 Clipboard 模式时同样会撞上焦点竞态与 UIPI，兜底责任一模一样。
        // 注意兜底走的仍是剪贴板那一路，只是换成 targetWindow = 0。
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.FocusChanged);
        var composite = NewComposite("Clipboard", sendInput, clipboard);

        var result = await composite.InjectAsync("文本", 0x1234, CancellationToken.None);

        Assert.Equal([("文本", 0x1234), ("文本", nint.Zero)], clipboard.Calls);
        Assert.Empty(sendInput.Calls);

        // 兜底那一次返回的还是 FocusChanged（RecordingInjector 每次都返回同一个值），
        // 即兜底也没成 —— 此时不许再报一个听起来像「已保住」的码。
        Assert.Equal(InjectResult.Failed, result);
    }

    [Fact]
    public async Task WhenTheFallbackAlsoFails_TheResultBecomesFailed()
    {
        // 「文本确实哪儿都没到」必须报 Failed，不许把 FocusChanged 原样传上去——
        // 那个码的含义是「没上屏，但文本在剪贴板里」，此时后半句是假的。
        var sendInput = new RecordingInjector(InjectResult.FocusChanged);
        var clipboard = new RecordingInjector(InjectResult.Failed);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        Assert.Equal(
            InjectResult.Failed,
            await composite.InjectAsync("文本", 0x1234, CancellationToken.None));
    }

    [Fact]
    public async Task WhenTheChosenRouteJustFails_ThereIsNoClipboardFallback()
    {
        // 兜底只针对「注入没发生」那两个码。Failed 是「发了但没成」，此时文本可能已经
        // 上了一半屏，再往剪贴板抄一份既救不回来，也会平白顶掉用户的剪贴板。
        var sendInput = new RecordingInjector(InjectResult.Failed);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        var composite = NewComposite("SendInput", sendInput, clipboard);

        Assert.Equal(
            InjectResult.Failed,
            await composite.InjectAsync("文本", 0x1234, CancellationToken.None));

        Assert.Empty(clipboard.Calls);
    }

    [Fact]
    public async Task PassesTheCancellationTokenThrough()
    {
        // 传错（例如图省事传 CancellationToken.None）时，取消就传不到两个实现开头那道
        // 取消预检 —— 而那道预检正是「已取消则一个字符也不发、剪贴板也不动」的唯一入口。
        //
        // （别拿剪贴板路径里那段 150ms 的 await 当判据：它**刻意不响应取消**，传对传错都跑满。）
        var sendInput = new RecordingInjector(InjectResult.Ok);
        var clipboard = new RecordingInjector(InjectResult.Ok);
        using var source = new CancellationTokenSource();

        await NewComposite("SendInput", sendInput, clipboard)
            .InjectAsync("文本", 0x1234, source.Token);

        Assert.Equal(source.Token, sendInput.LastToken);
    }
}

/// <summary>记下被调用的实参。选路器唯一的职责就是「谁被调、拿什么参数被调」。</summary>
internal sealed class RecordingInjector(Func<nint, InjectResult> resultFor) : ITextInjector
{
    public RecordingInjector(InjectResult result)
        : this(_ => result)
    {
    }

    public List<(string Text, nint TargetWindow)> Calls { get; } = [];

    public CancellationToken LastToken { get; private set; }

    public Task<InjectResult> InjectAsync(
        string text, nint targetWindow, CancellationToken cancellationToken)
    {
        Calls.Add((text, targetWindow));
        LastToken = cancellationToken;
        return Task.FromResult(resultFor(targetWindow));
    }
}

/// <summary>只答「目标是哪个进程」。选路器不该问别的，问了就抛。</summary>
internal sealed class ProcessNameProbe(Func<string?> processName) : IWindowProbe
{
    public string? GetProcessName(nint window) => processName();

    public nint GetForegroundWindow() => throw new NotSupportedException();

    public bool CanInjectInto(nint window) => throw new NotSupportedException();

    public string Describe(nint window) => throw new NotSupportedException();

    public bool IsInMenuMode(nint window) => throw new NotSupportedException();
}
