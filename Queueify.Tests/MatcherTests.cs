using Queueify.Models;
using Queueify.Services;

namespace Queueify.Tests;

public class MatcherTests
{
    private static AlbumMatch Spotify(string title, string artist, int? year, string type = "album") =>
        new() { Service = MusicService.Spotify, Id = "s:" + title, Title = title, Artists = [artist], Year = year, AlbumType = type };

    private static AlbumMatch Tidal(string title, string artist, int? year) =>
        new() { Service = MusicService.Tidal, Id = "t:" + title, Title = title, Artists = [artist], Year = year, AlbumType = "ALBUM" };

    private static List<AlbumResult> Search(string raw, AlbumMatch[] spotify, AlbumMatch[] tidal) =>
        Matcher.Combine(spotify, tidal, raw);

    [Theory]
    [InlineData("Prince 1999", "1999", "Prince", 1982)]
    [InlineData("Taylor Swift 1989", "1989", "Taylor Swift", 2014)]
    [InlineData("Dr. Dre 2001", "2001", "Dr. Dre", 1999)]
    public void Combine_FindsAlbumsNamedAfterAYear(string raw, string title, string artist, int released)
    {
        var results = Search(raw, [Spotify(title, artist, released), Spotify("Greatest Hits", artist, released - 3)], []);

        Assert.NotEmpty(results);
        Assert.Equal(title, results[0].Title);
        Assert.True(results[0].Score >= 0.8, $"score {results[0].Score}");
    }

    [Fact]
    public void ShouldRetryWithYear_WhenTheYearMightBeTheTitle()
    {
        // "Prince 1999" first searches "Prince"; if that finds nothing convincing, search again with the number.
        var weak = Search("Prince 1999", [Spotify("Purple Rain", "Prince", 1984)], []);
        Assert.True(Matcher.ShouldRetryWithYear("Prince 1999", weak));

        var strong = Search("Prince 1999", [Spotify("1999", "Prince", 1982)], []);
        Assert.False(Matcher.ShouldRetryWithYear("Prince 1999", strong));

        Assert.False(Matcher.ShouldRetryWithYear("abbey road", []), "no year, nothing to retry");
        Assert.False(Matcher.ShouldRetryWithYear("1999", []), "the year was never removed");
    }

    [Theory]
    [InlineData("charly garcia clics modernos 1983", "charly garcia clics modernos")]
    [InlineData("1999", "1999")]
    [InlineData("  ", "")]
    public void SearchText_DropsTheYearUnlessNothingElseIsLeft(string raw, string expected)
    {
        Assert.Equal(expected, Matcher.SearchText(raw));
    }

    [Theory]
    [InlineData("charly garcia clics modernos 1983", "charly garcia clics modernos", 1983)]
    [InlineData("Bajo Belgrano Spinetta Jade (1983)", "Bajo Belgrano Spinetta Jade", 1983)]
    [InlineData("abbey road", "abbey road", null)]
    public void ExtractYear_SplitsTheYearFromTheQuery(string raw, string text, int? year)
    {
        Assert.Equal((text, year), Matcher.ExtractYear(raw));
    }

    [Fact]
    public void Combine_MergesTheSameAlbumFromBothServices_AndPrefersTheOriginal()
    {
        var results = Search("charly garcia clics modernos 1984",
            [Spotify("Clics Modernos (Remasterizado 2023)", "Charly García", 2023), Spotify("Piano Bar", "Charly García", 1984)],
            [Tidal("Clics Modernos", "Charly García", 1983)]);

        var best = results[0];
        Assert.Equal("Clics Modernos", best.Title);
        Assert.Equal(1983, best.Year);
        Assert.NotNull(best.Spotify);
        Assert.NotNull(best.Tidal);
        Assert.True(best.Score >= 0.8, $"score {best.Score}");
    }

    [Fact]
    public void Combine_ToleratesOcrTyposAllCapsAndMissingAccents()
    {
        var results = Search("Los Fabulosos Cadlllacs VASOS VACIOS",
            [Spotify("Vasos Vacíos", "Los Fabulosos Cadillacs", 1993), Spotify("Fabulosos Calavera", "Los Fabulosos Cadillacs", 1997)],
            []);

        Assert.Equal("Vasos Vacíos", results[0].Title);
        Assert.True(results[0].Score >= 0.8, $"score {results[0].Score}");
    }

    [Fact]
    public void Combine_DoesNotCareAboutWordOrder()
    {
        var results = Search("Bajo Belgrano Spinetta Jade 1983",
            [Spotify("Bajo Belgrano", "Spinetta Jade", 1983), Spotify("Alma de Diamante", "Spinetta Jade", 1980)],
            [Tidal("Bajo Belgrano (En Vivo)", "Luis Alberto Spinetta", 2010)]);

        Assert.Equal("Spinetta Jade", results[0].Artist);
        Assert.Equal("Bajo Belgrano", results[0].Title);
        Assert.Equal(1983, results[0].Year);
    }

    [Fact]
    public void Combine_GivesNoConfidentMatchForUnrelatedResults()
    {
        var results = Search("artista inexistente disco raro", [Spotify("Greatest Hits", "Someone", 2001)], []);
        Assert.True(results[0].Score < 0.55, $"score {results[0].Score}");
    }

    [Theory]
    [InlineData("Abbey Road (Remastered 2009)", "Abbey Road")]
    [InlineData("Abbey Road (Super Deluxe Edition)", "Abbey Road")]
    [InlineData("Clics Modernos (Remasterizado 2023)", "Clics Modernos")]
    [InlineData("Let It Be - Remastered", "Let It Be")]
    [InlineData("Mono", "Mono")]
    public void CleanTitle_DropsEditionSuffixes(string title, string expected)
    {
        Assert.Equal(expected, Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("Red (Taylor's Version)")]
    [InlineData("Red (Taylor’s Version)")]   // the apostrophe the catalogs use
    [InlineData("Red (Taylor's Version - Deluxe)")]
    [InlineData("Clics Modernos (Live Version)")]
    [InlineData("Clics Modernos (Versión en vivo)")]
    [InlineData("Clics Modernos (Acoustic Version)")]
    [InlineData("Clics Modernos (Live) [Live Deluxe Edition]")]
    [InlineData("Clics Modernos - Live Version")]
    public void Another_recording_keeps_its_name(string title)
    {
        Assert.Equal(title, Matcher.CleanTitle(title));
        Assert.NotEqual(Matcher.Normalize(title.Split(" (")[0].Split(" - ")[0]), Matcher.Normalize(title));
    }

    [Theory]
    [InlineData("Red (Taylor's Version) [Deluxe Edition]", "Red (Taylor's Version)")]
    [InlineData("Live at Leeds (Deluxe Edition)", "Live at Leeds")]
    [InlineData("Live at Leeds - Live - Remastered", "Live at Leeds - Live")]
    [InlineData("Abbey Road (2009 Remastered Version)", "Abbey Road")]
    [InlineData("Abbey Road (Deluxe Version)", "Abbey Road")]
    [InlineData("Abbey Road (Standard Version)", "Abbey Road")]
    [InlineData("Abbey Road (International Version)", "Abbey Road")]
    [InlineData("Artaud (Versión Remasterizada)", "Artaud")]
    public void Only_the_edition_is_dropped(string title, string expected)
    {
        Assert.Equal(expected, Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("Taylor Swift 1989 Taylor's Version", "1989 (Taylor's Version)", 2023)]
    [InlineData("Taylor Swift 1989 (Taylor's Version)", "1989 (Taylor's Version)", 2023)]
    [InlineData("Taylor Swift 1989", "1989", 2014)]
    public void A_rerecording_and_the_original_are_two_albums(string raw, string title, int year)
    {
        var results = Search(raw,
            [Spotify("1989 (Taylor's Version)", "Taylor Swift", 2023), Spotify("1989", "Taylor Swift", 2014)],
            [Tidal("1989", "Taylor Swift", 2014), Tidal("1989 (Taylor’s Version)", "Taylor Swift", 2023)]);

        Assert.Equal(2, results.Count);
        Assert.Equal(title, results[0].Title.Replace('’', '\''));
        Assert.All(results, r => Assert.Equal(r.Spotify!.Year, r.Tidal!.Year));
        Assert.Equal(year, results[0].Year);
        Assert.True(results[0].Score >= Matcher.ConfidentScore, $"score {results[0].Score}");
    }

    [Fact]
    public void A_rerecording_on_one_service_is_not_paired_with_the_original_on_the_other()
    {
        var results = Search("Taylor Swift Red (Taylor's Version)",
            [Spotify("Red", "Taylor Swift", 2012), Spotify("Red (Taylor's Version)", "Taylor Swift", 2021)],
            [Tidal("Red", "Taylor Swift", 2012)]);

        Assert.Equal("Red (Taylor's Version)", results[0].Title);
        Assert.Equal(2021, results[0].Year);
        Assert.Null(results[0].Tidal);
    }

    [Theory]
    [InlineData("Charly García", "charly garcia")]
    [InlineData("The Beatles", "beatles")]
    [InlineData("Simon & Garfunkel", "simon and garfunkel")]
    public void Normalize_IgnoresAccentsCaseAndArticles(string input, string expected)
    {
        Assert.Equal(expected, Matcher.Normalize(input));
    }
}
