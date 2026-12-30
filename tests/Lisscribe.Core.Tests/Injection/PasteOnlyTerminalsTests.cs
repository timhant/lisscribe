using Lisscribe.Core.Injection;
using Xunit;

namespace Lisscribe.Core.Tests.Injection;

public sealed class PasteOnlyTerminalsTests
{
    [Theory]
    [InlineData("Orca")]
    [InlineData("WindowsTerminal")]
    [InlineData("Code")]
    [InlineData("Cursor")]
    [InlineData("Windsurf")]
    [InlineData("Hyper")]
    [InlineData("Tabby")]
    [InlineData("orca")]
    [InlineData("WINDOWSTERMINAL")]
    [InlineData("Orca.exe")]
    [InlineData("code.EXE")]
    public void Listed(string processName) => Assert.True(PasteOnlyTerminals.Contains(processName));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".exe")]
    [InlineData("notepad")]
    [InlineData("conhost")]
    [InlineData("mintty")]
    [InlineData("OrcaHelper")]
    [InlineData("codex")]
    public void NotListed(string? processName) => Assert.False(PasteOnlyTerminals.Contains(processName));
}
