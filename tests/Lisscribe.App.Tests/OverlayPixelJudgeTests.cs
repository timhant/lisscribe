using Avalonia.Media;
using Xunit;

namespace Lisscribe.App.Tests;

public sealed class OverlayPixelJudgeTests
{
    private static readonly Color Green = Colors.LimeGreen;

    [Fact]
    public void TheRightColour_IsSeen() =>
        Assert.Equal(OverlayVerdict.Seen, OverlayPixelJudge.Judge(new(Green, Green, 0)));

    [Fact]
    public void AlmostTheRightColour_IsStillSeen()
    {
        // 色彩管理会让读回来的值差上几档，差几档不等于没画出来，而误判的代价是闪一下。
        var shifted = Color.FromRgb((byte)(Green.R + 20), (byte)(Green.G - 20), (byte)(Green.B + 20));

        Assert.Equal(OverlayVerdict.Seen, OverlayPixelJudge.Judge(new(Green, shifted, 0)));
    }

    [Theory]
    [InlineData("#FFFFFFFF")]
    [InlineData("#FF000000")]
    [InlineData("#FF1E1E1E")]

    // 别的状态色也不算：那是上一帧没换掉。
    [InlineData("#FFFFD700")]
    public void AnythingElse_IsMissing(string actual) =>
        Assert.Equal(OverlayVerdict.Missing, OverlayPixelJudge.Judge(new(Green, Color.Parse(actual), 0)));

    [Fact]
    public void ACloakedWindow_IsMissing_WhateverThePixelSays()
    {
        Assert.Equal(OverlayVerdict.Missing, OverlayPixelJudge.Judge(new(Green, Green, 2)));
        Assert.Equal(OverlayVerdict.Missing, OverlayPixelJudge.Judge(new(Green, null, 2)));
    }

    [Fact]
    public void WithoutAPixel_ThereIsNoVerdict()
    {
        Assert.Equal(OverlayVerdict.Unknown, OverlayPixelJudge.Judge(new(Green, null, 0)));

        // cloaked 问不出来时，单看颜色仍下得了结论。
        Assert.Equal(OverlayVerdict.Seen, OverlayPixelJudge.Judge(new(Green, Green, null)));
    }

    [Fact]
    public void FromColorRef_PutsRedInTheLowByte() =>
        Assert.Equal(Color.FromRgb(0x11, 0x22, 0x33), OverlayPixelJudge.FromColorRef(0x00332211));
}
