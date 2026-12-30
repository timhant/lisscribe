using System.ComponentModel;
using Lisscribe.App.ViewModels;
using Microsoft.Extensions.Logging;

namespace Lisscribe.App;

/// <summary><see cref="OverlayHost"/> 眼里的一扇悬浮条窗口。抽成接口，自愈的先后才能离了真桌面测。</summary>
public interface IOverlaySurface
{
    nint Handle { get; }

    void Show();

    void Hide();

    /// <summary>重新置顶并 Hide / Show 一次，逼它重画。</summary>
    void Redraw();

    /// <summary>取一次屏幕样。此刻没在显示时返回 null。</summary>
    OverlaySample? Sample();

    /// <summary>退役：不再跟随 ViewModel，并藏起来。句柄仍然有效，直到 <see cref="Close"/>。</summary>
    void Retire();

    void Close();
}

/// <summary>
/// 持有悬浮条窗口，并核对它是不是真画到了屏幕上：没有就先重画，仍没有就换一扇新窗口。
/// </summary>
/// <remarks>
/// 存在的理由：窗口可见、置顶、坐标都对，而屏幕上什么也没有，这种故障只有取像素才看得出来。
/// 每次显示至多重画一次、重建一次。连着重建几次都不见效就停手只记日志，直到某次核对通过。
/// 除 <see cref="Handle"/> 与 <see cref="Dispose"/> 外都只在 UI 线程上跑。
/// </remarks>
public sealed class OverlayHost : IDisposable
{
    /// <summary>显示或自愈之后等这么久再核对，留给合成器把画面送上屏。</summary>
    public static readonly TimeSpan CheckDelay = TimeSpan.FromMilliseconds(300);

    /// <summary>一次不符隔这么久再取一次。状态刚换色时屏幕会差一两帧，照它动手就是平白闪一下。</summary>
    public static readonly TimeSpan ConfirmDelay = TimeSpan.FromMilliseconds(100);

    /// <summary>换下的旧窗口至少再留这么久。剪贴板可能正拿它当 owner，而一次剪贴板操作不到两秒。</summary>
    public static readonly TimeSpan RetiredCloseDelay = TimeSpan.FromSeconds(10);

    /// <summary>连续重建这么多次都没换来一次核对通过，就停手。</summary>
    public const int MaxFailedRebuilds = 3;

    private readonly OverlayViewModel _viewModel;

    private readonly Func<IOverlaySurface> _create;

    private readonly Action<TimeSpan, Action> _schedule;

    private readonly Func<string> _describeForeground;

    private readonly ILogger _logger;

    /// <summary>剪贴板注入器在别的线程上经 <see cref="Handle"/> 读它，故 volatile。</summary>
    private volatile IOverlaySurface _surface;

    /// <summary>收尾线程置位，UI 线程读。</summary>
    private volatile bool _disposed;

    /// <summary>第几次显示。排队中的检查带着自己那次的编号，对不上即作废。</summary>
    private int _display;

    private Stage _stage;

    /// <summary>最近一次核对通过以来重建过几次。</summary>
    private int _rebuildsSinceSeen;

    /// <param name="create">建一扇新窗口，它自己跟着 <paramref name="viewModel"/> 显隐。</param>
    /// <param name="schedule">过一段时间在 UI 线程上跑一次。生产是 <c>DispatcherTimer.RunOnce</c>。</param>
    /// <param name="describeForeground">此刻前台窗口的描述，写进日志，供判断是不是被它压住了。</param>
    public OverlayHost(
        OverlayViewModel viewModel,
        Func<IOverlaySurface> create,
        Action<TimeSpan, Action> schedule,
        Func<string> describeForeground,
        ILogger<OverlayHost> logger)
    {
        _viewModel = viewModel;
        _create = create;
        _schedule = schedule;
        _describeForeground = describeForeground;
        _logger = logger;

        _surface = create();

        viewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>这次显示自愈到了哪一步。</summary>
    private enum Stage
    {
        Untouched,
        Redrawn,
        Rebuilt,
    }

    /// <summary>当前那扇窗口的句柄。重建后会变，故每次用时现取。</summary>
    public nint Handle => _surface.Handle;

    /// <summary>启动时先亮一下再藏起来，把建窗与设样式提前到用户按热键之前。不算一次显示，不核对。</summary>
    public void Prime()
    {
        _surface.Show();
        _surface.Hide();
    }

    /// <summary>此后不再核对、不再自愈。可在任何线程上调，不碰窗口。</summary>
    public void Dispose()
    {
        _disposed = true;

        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(OverlayViewModel.IsVisible))
        {
            return;
        }

        // 显与隐都换号：藏起之后，上一次显示欠下的检查一律作废。
        _display++;
        _stage = Stage.Untouched;

        if (_viewModel.IsVisible)
        {
            ScheduleCheck(CheckDelay, isConfirmation: false);
        }
    }

    private void ScheduleCheck(TimeSpan delay, bool isConfirmation)
    {
        var display = _display;

        _schedule(delay, () =>
        {
            if (_disposed || display != _display)
            {
                return;
            }

            try
            {
                Check(isConfirmation);
            }
            catch (Exception ex)
            {
                // 计时器回调里逃逸的异常会带走整个 UI 线程，而悬浮条只是个指示器。
                _logger.LogError(ex, "核对悬浮条是否画到屏幕上时出错");
            }
        });
    }

    private void Check(bool isConfirmation)
    {
        if (_surface.Sample() is not { } sample)
        {
            return;
        }

        switch (OverlayPixelJudge.Judge(sample))
        {
            case OverlayVerdict.Seen:
                OnSeen();
                break;

            case OverlayVerdict.Missing when !isConfirmation:
                ScheduleCheck(ConfirmDelay, isConfirmation: true);
                break;

            case OverlayVerdict.Missing:
                OnMissing(sample);
                break;

            default:
                _logger.LogInformation("取不到悬浮条所在处的屏幕颜色，这次不核对");
                break;
        }
    }

    private void OnSeen()
    {
        _rebuildsSinceSeen = 0;

        if (_stage == Stage.Redrawn)
        {
            _logger.LogInformation("悬浮条一级自愈成功：重新置顶并重画后，屏幕上看得见了");
        }
        else if (_stage == Stage.Rebuilt)
        {
            _logger.LogInformation("悬浮条二级重建成功：换了新窗口后，屏幕上看得见了");
        }
    }

    private void OnMissing(OverlaySample sample)
    {
        if (_stage == Stage.Rebuilt)
        {
            LogMissing("悬浮条重画与重建之后仍不可见", sample);

            return;
        }

        if (_rebuildsSinceSeen >= MaxFailedRebuilds)
        {
            LogMissing($"悬浮条仍不可见，已连续重建 {_rebuildsSinceSeen} 次无效，不再动手", sample);

            return;
        }

        if (_stage == Stage.Untouched)
        {
            LogMissing("悬浮条没画到屏幕上，重新置顶并重画一次", sample);

            _stage = Stage.Redrawn;
            _surface.Redraw();
        }
        else
        {
            LogMissing("悬浮条重画后屏幕上还是没有，换一扇新窗口", sample);

            _stage = Stage.Rebuilt;
            _rebuildsSinceSeen++;

            if (!TryRebuild())
            {
                return;
            }
        }

        ScheduleCheck(CheckDelay, isConfirmation: false);
    }

    private void LogMissing(string what, OverlaySample sample) => _logger.LogWarning(
        "{What}。应有颜色 {Expected}，实际颜色 {Actual}，cloaked {Cloaked}，前台窗口 {Foreground}",
        what, sample.Expected, sample.Actual, sample.Cloaked, _describeForeground());

    /// <summary>先把新窗口亮起来再换下旧的，新的起不来就照旧用旧的。</summary>
    private bool TryRebuild()
    {
        IOverlaySurface? next = null;

        try
        {
            next = _create();
            next.Show();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "重建悬浮条窗口失败，继续用旧的");

            next?.Retire();
            next?.Close();

            return false;
        }

        var retired = _surface;
        _surface = next;

        retired.Retire();
        ScheduleClose(retired);

        return true;
    }

    /// <summary>延后关旧窗口，且只在悬浮条静止时关：那时没有识别结果正在往剪贴板里写。</summary>
    private void ScheduleClose(IOverlaySurface retired) => _schedule(RetiredCloseDelay, () =>
    {
        if (_disposed)
        {
            return;
        }

        if (_viewModel.IsVisible)
        {
            ScheduleClose(retired);

            return;
        }

        try
        {
            retired.Close();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "关闭换下的悬浮条窗口失败");
        }
    });
}
