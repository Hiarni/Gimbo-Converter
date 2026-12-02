using FilmKonverter.Core.Util;

namespace FilmKonverter.Core.Tests;

public class WingetTests
{
    [Theory]
    [InlineData(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\Hiarni.GimboConverter_Microsoft.Winget.Source_8wekyb3d8bbwe\Gimbo Converter.exe", true)]
    [InlineData(@"C:\Program Files\WinGet\Packages\Hiarni.GimboConverter_Microsoft.Winget.Source_8wekyb3d8bbwe\Gimbo Converter.exe", true)]
    [InlineData(@"c:\users\a\appdata\local\microsoft\winget\packages\hiarni.gimboconverter_microsoft.winget.source_8wekyb3d8bbwe\gimbo converter.exe", true)]
    [InlineData(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\Hiarni.GimboConverterBeta_Microsoft.Winget.Source_8wekyb3d8bbwe\Gimbo Converter.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Packages\Gyan.FFmpeg_Microsoft.Winget.Source_8wekyb3d8bbwe\Gimbo Converter.exe", false)]
    [InlineData(@"C:\Users\a\AppData\Local\Microsoft\WinGet\Links\gimbo-converter.exe", false)]
    [InlineData(@"D:\Tools\Gimbo\Gimbo Converter.exe", false)]
    [InlineData(@"D:\Tools\Hiarni.GimboConverter_x\Gimbo Converter.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ErkenntWingetInstallation(string? path, bool expected) =>
        Assert.Equal(expected, WingetPackage.IsWingetInstall(path));

    [Fact]
    public void NeuesteVersionAusDemVerzeichnis()
    {
        const string json = """
            [
              {"name":"2.8.0","type":"dir"},
              {"name":"2.10.0","type":"dir"},
              {"name":"2.9.1","type":"dir"},
              {"name":".validation","type":"file"},
              {"name":"latest","type":"dir"},
              {"name":"3.0.0","type":"file"}
            ]
            """;
        Assert.Equal(new Version(2, 10, 0), WingetPackage.NewestFromContents(json));
    }

    [Fact]
    public void LeeresVerzeichnisOhneVersion()
    {
        Assert.Null(WingetPackage.NewestFromContents("[]"));
        Assert.Null(WingetPackage.NewestFromContents("""{"message":"Not Found"}"""));
    }

    [Theory]
    [InlineData(0, WingetUpgradeResult.Updated)]
    [InlineData(unchecked((int)0x8A15002B), WingetUpgradeResult.NotYetAvailable)]
    [InlineData(unchecked((int)0x8A150014), WingetUpgradeResult.NotYetAvailable)]
    [InlineData(unchecked((int)0x8A150010), WingetUpgradeResult.NotYetAvailable)]
    [InlineData(9009, WingetUpgradeResult.WingetMissing)]
    [InlineData(1, WingetUpgradeResult.Failed)]
    [InlineData(-1, WingetUpgradeResult.Failed)]
    public void DeutetExitCodes(int code, WingetUpgradeResult expected) =>
        Assert.Equal(expected, WingetPackage.Interpret(code));

    [Fact]
    public void HinweisTexteNennenErgebnis()
    {
        Assert.Contains("2.8.0", WingetPackage.ResultText(0, "2.8.0"));
        Assert.Contains("0x8A150001", WingetPackage.ResultText(unchecked((int)0x8A150001), "2.7.0"));
        Assert.NotEqual(WingetPackage.ResultText(0, "2.8.0"), WingetPackage.ResultText(WingetPackage.UpdateNotApplicable, "2.8.0"));
    }

    [Fact]
    public void SkriptWartetAktualisiertUndStartetNeu()
    {
        var s = WingetPackage.UpgradeScript();
        Assert.Contains("%GIMBO_PID%", s);
        Assert.Contains("winget upgrade --id Hiarni.GimboConverter --exact", s);
        Assert.Contains("start \"\" \"%GIMBO_EXE%\" --restart --nach-winget-update %code% %GIMBO_ARGS%", s);
        Assert.Contains("ping -n 2 127.0.0.1", s);
        // Erst warten, dann aktualisieren, dann starten.
        Assert.True(s.IndexOf(":wait", StringComparison.Ordinal) < s.IndexOf("winget upgrade --id", StringComparison.Ordinal));
        Assert.True(s.IndexOf("winget upgrade --id", StringComparison.Ordinal) < s.IndexOf("start \"\"", StringComparison.Ordinal));
        Assert.DoesNotContain("\n", s.Replace("\r\n", ""));
    }

    [Fact]
    public void EchterPfadOhneVerknuepfungBleibt()
    {
        var file = Path.Combine(Path.GetTempPath(), $"gimbo-winget-test-{Guid.NewGuid():N}.exe");
        File.WriteAllText(file, "");
        try
        {
            Assert.Equal(file, WingetPackage.RealPath(file));
            Assert.Equal(file + "x", WingetPackage.RealPath(file + "x"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}

public class WingetAbfrageTests
{
    [Fact]
    public async Task PaketNochNichtImVerzeichnis()
    {
        using var http = new HttpClient(new FakeHandler([]));
        Assert.Null(await WingetPackage.CheckAsync(http));
    }

    [Fact]
    public async Task VersionAusDemVerzeichnis()
    {
        var body = System.Text.Encoding.UTF8.GetBytes("""[{"name":"2.8.0","type":"dir"}]""");
        using var http = new HttpClient(new FakeHandler(new() { [WingetPackage.ManifestsUrl.ToString()] = body }));
        Assert.Equal(new Version(2, 8, 0), await WingetPackage.CheckAsync(http));
    }
}
