using Gr1msGamma.Core.Config;
using Gr1msGamma.Core.Updates;

namespace Gr1msGamma.Tests;

public class UpdateAndHotkeyTests
{
    private const string Release = """
        {"tag_name":"v1.2.0","draft":false,"prerelease":false,"assets":[
          {"name":"Gr1msGamma-Setup.exe","size":1234,"digest":"sha256:%HASH%",
           "browser_download_url":"https://github.com/Gr1m0305/Gr1ms-Gamma/releases/download/v1.2.0/Gr1msGamma-Setup.exe"}]}
        """;

    [Fact]
    public void Latest_release_with_setup_file_is_found()
    {
        var hash = new string('a', 64);
        var release = UpdateFeed.Parse(Release.Replace("%HASH%", hash), UpdateFeed.LatestRelease)!;
        Assert.Equal(new Version(1, 2, 0), release.Version);
        Assert.Equal(1234, release.Size);
        Assert.Equal(hash, release.Sha256);
        Assert.True(UpdateFeed.IsNewer(release.Version, new Version(1, 0, 0)));
        Assert.False(UpdateFeed.IsNewer(new Version(1, 2), release.Version));
    }

    [Fact]
    public void Downloads_from_elsewhere_and_prereleases_are_refused()
    {
        var elsewhere = Release.Replace("https://github.com/Gr1m0305/Gr1ms-Gamma/", "https://example.com/");
        Assert.Null(UpdateFeed.Parse(elsewhere, UpdateFeed.LatestRelease));
        Assert.Null(UpdateFeed.Parse(Release.Replace("\"prerelease\":false", "\"prerelease\":true"), UpdateFeed.LatestRelease));
        Assert.Null(UpdateFeed.Parse("not json", UpdateFeed.LatestRelease));
    }

    [Fact]
    public void Update_note_says_what_happened()
    {
        var note = UpdateMarker.Parse(new UpdateMarker("1.0.0", "1.1.0").Format())!;
        Assert.Equal(UpdateOutcome.Updated, note.OutcomeFor("1.1.0"));
        Assert.Equal(UpdateOutcome.Failed, note.OutcomeFor("1.0.0"));
    }

    [Theory]
    [InlineData("Ctrl+Alt+G", "Ctrl+Alt+G")]
    [InlineData("alt+ctrl+shift+g", "Ctrl+Alt+Shift+G")]
    [InlineData("Ctrl+F5", "Ctrl+F5")]
    [InlineData("Ctrl+Alt+1", "Ctrl+Alt+1")]
    public void Shortcuts_parse_and_print_the_same_way(string text, string expected)
    {
        Assert.True(HotkeyGesture.TryParse(text, out var gesture));
        Assert.Equal(expected, gesture.ToString());
        Assert.True(HotkeyGesture.TryParse(gesture.ToString(), out var again));
        Assert.Equal(gesture, again);
    }

    [Theory]
    [InlineData("G")]
    [InlineData("Ctrl+")]
    [InlineData("Hyper+G")]
    [InlineData("")]
    public void Shortcuts_without_a_modifier_or_key_are_refused(string text) =>
        Assert.False(HotkeyGesture.TryParse(text, out _));
}
