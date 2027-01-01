using Lisscribe.Core.Config;
using Xunit;

namespace Lisscribe.Core.Tests.Config;

public sealed class ConfigValidatorTests
{
    private static LisscribeConfig Default => LisscribeConfig.CreateDefault();

    [Fact]
    public void Validate_WhenConfigIsDefault_Passes()
    {
        var result = ConfigValidator.Validate(Default);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Fact]
    public void Validate_WhenEngineIsQwen3_NowPasses()
    {
        // 高精度档已落地（T1 首项）。这条从前断言的是「T0 拒绝 Qwen3Asr」，
        // 随实现一起翻面——把它删掉的话，日后谁把校验改回只认一档就没人拦得住。
        var config = Default with
        {
            Asr = Default.Asr with
            {
                Engine = "Qwen3Asr",
                ModelDir = "./models/qwen3-asr",
            },
        };

        var result = ConfigValidator.Validate(config);

        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
    }

    [Theory]
    [InlineData("sensevoice")]   // 大小写不算数：配置里写什么就得是什么。
    [InlineData("Whisper")]
    [InlineData("")]
    public void Validate_WhenEngineIsUnknown_Rejects_AndListsWhatIsOnOffer(string engine)
    {
        var config = Default with { Asr = Default.Asr with { Engine = engine } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);

        // 只说「不支持」没用，用户下一步就要问「那支持什么」。两个名字都得报出来。
        Assert.Contains(result.Errors, e => e.Contains("SenseVoice") && e.Contains("Qwen3Asr"));
    }

    [Fact]
    public void Validate_WhenProviderIsCuda_StillRejects()
    {
        var config = Default with { Asr = Default.Asr with { Provider = "cuda" } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("cuda"));
    }

    [Theory]
    [InlineData(49)]
    [InlineData(3001)]
    public void Validate_WhenHoldThresholdOutOfRange_Rejects(int ms)
    {
        var config = Default with { Hotkey = Default.Hotkey with { HoldThresholdMs = ms } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        // 这句会原样显示在配置窗里，须用窗上的字段名，不许冒出配置文件里的键名。
        Assert.Equal([$"长按判定阈值须在 50 到 3000 毫秒之间，当前为 {ms}"], result.Errors);
    }

    [Fact]
    public void Validate_WhenOutputModeUnknown_Rejects()
    {
        var config = Default with { Output = Default.Output with { Mode = "Telepathy" } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
    }

    [Fact]
    public void Validate_WhenTrimMaxCharsNegative_Rejects()
    {
        var config = Default with { Output = Default.Output with { TrimPunctuationMaxChars = -1 } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Equal(["末尾标点最多清理的字符数不能小于 0，当前为 -1"], result.Errors);
    }

    [Fact]
    public void Validate_ErrorsOnlyReachableByEditingTheFile_NameBothTheFieldAndItsKey()
    {
        // 这几项在配置窗里选不出非法值，只会来自手改 config.json，故中文名与键名都要给。
        var config = Default with
        {
            Asr = Default.Asr with { Engine = "Whisper", Provider = "cuda" },
            Output = Default.Output with { Mode = "Telepathy" },
        };

        Assert.Collection(
            ConfigValidator.Validate(config).Errors,
            e => Assert.StartsWith("识别引擎（asr.engine）", e),
            e => Assert.StartsWith("推理后端（asr.provider）", e),
            e => Assert.StartsWith("上屏方式（output.mode）", e));
    }

    [Fact]
    public void Validate_WhenVersionIsNewerThanSupported_Rejects()
    {
        var config = Default with { Version = LisscribeConfig.CurrentVersion + 1 };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("version"));
    }

    [Fact]
    public void Validate_NormalizesModifierCasingAndOrder()
    {
        var config = Default with { Hotkey = Default.Hotkey with { Modifiers = ["alt", "CTRL"] } };

        var result = ConfigValidator.Validate(config);

        Assert.True(result.IsValid);
        Assert.Equal(["Ctrl", "Alt"], result.Normalized.Hotkey.Modifiers);
    }

    [Fact]
    public void Validate_WhenUnknownModifierAlone_Rejects()
    {
        var config = Default with { Hotkey = Default.Hotkey with { Modifiers = ["Meta"] } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("Meta"));
    }

    [Fact]
    public void Validate_WhenUnknownModifierMixedWithValid_Rejects()
    {
        var config = Default with { Hotkey = Default.Hotkey with { Modifiers = ["Ctrl", "Meta"] } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("Meta"));
    }

    [Fact]
    public void Validate_WhenModifiersNullArray_Rejects()
    {
        var config = Default with { Hotkey = Default.Hotkey with { Modifiers = null! } };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("modifiers"));
    }

    [Fact]
    public void Validate_WhenHotkeyNull_Rejects()
    {
        var config = Default with { Hotkey = null! };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("hotkey"));
    }

    [Fact]
    public void Validate_WhenAsrNull_Rejects()
    {
        var config = Default with { Asr = null! };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("asr"));
    }

    [Fact]
    public void Validate_WhenOutputNull_Rejects()
    {
        var config = Default with { Output = null! };

        var result = ConfigValidator.Validate(config);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Contains("output"));
    }

    [Fact]
    public void Validate_WhenTranscriptionSectionMissing_IsValidAndFillsEmptyOutputDir()
    {
        var result = ConfigValidator.Validate(Default with { Transcription = null });

        Assert.True(result.IsValid);
        Assert.Equal("", result.Normalized.Transcription!.OutputDir);
    }

    [Fact]
    public void Validate_WhenOutputDirNull_NormalizesToEmpty()
    {
        var result = ConfigValidator.Validate(
            Default with { Transcription = new TranscriptionSection(null!) });

        Assert.True(result.IsValid);
        Assert.Equal("", result.Normalized.Transcription!.OutputDir);
    }

    [Fact]
    public void Validate_KeepsAnOutputDirThatIsSet_AndDoesNotCheckItExists()
    {
        const string dir = @"Z:\不存在 的目录";

        var result = ConfigValidator.Validate(
            Default with { Transcription = new TranscriptionSection(dir) });

        Assert.True(result.IsValid);
        Assert.Equal(dir, result.Normalized.Transcription!.OutputDir);
    }
}
