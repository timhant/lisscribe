using System.Buffers.Binary;
using Xunit;

namespace Lisscribe.App.Tests;

/// <summary>图标文件本身与两扇窗口的引用。读源文件而不建窗口，故不占桌面。</summary>
public sealed class AppIconTests
{
    /// <summary>托盘在各缩放档取 16 到 32，任务栏与 Alt+Tab 取 32 到 64，资源管理器大图标取到 256。</summary>
    private static readonly int[] RequiredSizes = [16, 20, 24, 32, 40, 48, 64, 128, 256];

    private static readonly string AppDirectory = Path.Combine(FindRepoRoot(), "src", "Lisscribe.App");

    [Fact]
    public void TheIconFile_CarriesEverySizeWindowsAsksFor_InFullColour()
    {
        // 缺了哪一档，Windows 就拿相邻的缩放，症状是图标发糊而没有任何报错。
        var icon = File.ReadAllBytes(Path.Combine(AppDirectory, "Assets", "lisscribe.ico"));
        var count = BinaryPrimitives.ReadUInt16LittleEndian(icon.AsSpan(4));
        var sizes = new List<int>();

        for (var i = 0; i < count; i++)
        {
            var entry = icon.AsSpan(6 + i * 16, 16);
            var length = BinaryPrimitives.ReadInt32LittleEndian(entry[8..]);
            var offset = BinaryPrimitives.ReadInt32LittleEndian(entry[12..]);

            // 目录里宽高只有一个字节，256 记作 0。
            sizes.Add(entry[0] == 0 ? 256 : entry[0]);

            Assert.Equal(entry[0], entry[1]);
            Assert.Equal(32, BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]));
            Assert.True(length > 0 && offset + length <= icon.Length, $"第 {i} 张图越出了文件");
        }

        Assert.Equal(RequiredSizes, sizes.Order());
    }

    [Theory]
    [InlineData("SettingsWindow.axaml")]
    [InlineData("RestartConfirmWindow.axaml")]
    public void EveryTitledWindow_UsesTheAppIcon(string file)
    {
        // 窗口不会自己去用 exe 的图标，不写就是一个空白的默认图标。
        var xaml = File.ReadAllText(Path.Combine(AppDirectory, "Views", file));

        Assert.Contains("Icon=\"/Assets/lisscribe.ico\"", xaml);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "lisscribe.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("找不到仓库根目录");
    }
}