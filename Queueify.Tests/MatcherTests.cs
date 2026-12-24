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
    [InlineData("Clics Modernos (Live Version)")]
    [InlineData("Clics Modernos (Versión en vivo)")]
    [InlineData("Clics Modernos (Acoustic Version)")]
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
    [InlineData("Red (Taylor's Version - Deluxe)", "Red (Taylor's Version)")]
    [InlineData("Clics Modernos (Live) [Live Deluxe Edition]", "Clics Modernos (Live)")]
    [InlineData("Demasiado Ego (En Vivo - Edición Remasterizada 2016)", "Demasiado Ego (En Vivo)")]
    [InlineData("Alive! (Live / Remastered 2014)", "Alive! (Live)")]
    [InlineData("Artaud (En Vivo en Obras, Remasterizado)", "Artaud (En Vivo en Obras)")]
    [InlineData("Artaud (Live 25th Anniversary Deluxe Edition)", "Artaud (Live)")]
    [InlineData("Artaud (Remastered Live Version)", "Artaud (Live)")]
    [InlineData("Artaud (Taylor's Version Remastered)", "Artaud (Taylor's Version)")]
    [InlineData("Artaud (Live at Wembley / Remastered 2014)", "Artaud (Live at Wembley)")]
    [InlineData("Artaud - En Vivo - Remasterizado 2016", "Artaud - En Vivo")]
    [InlineData("Artaud - Remastered (Live)", "Artaud (Live)")]
    [InlineData("Artaud (Sesiones Acústicas - Edición Deluxe)", "Artaud (Sesiones Acústicas)")]
    [InlineData("Artaud (Acoustics - Deluxe)", "Artaud (Acoustics)")]
    [InlineData("Artaud (En Concierto - Edición Deluxe)", "Artaud (En Concierto)")]
    [InlineData("Artaud (Deluxe Edition Instrumentals)", "Artaud (Instrumentals)")]
    [InlineData("Artaud (Re Recorded Deluxe Edition)", "Artaud (Re Recorded)")]
    [InlineData("Artaud (Acoustic + Bonus Tracks)", "Artaud (Acoustic)")]
    public void A_mixed_suffix_keeps_only_the_recording(string title, string expected)
    {
        Assert.Equal(expected, Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("Artaud (Deluxe Edition with Demos)")]
    [InlineData("Artaud (Remastered + Live Tracks)")]
    [InlineData("Artaud (Edición Deluxe con Demos)")]
    [InlineData("Artaud (Live Bonus Tracks)")]
    [InlineData("Artaud (Deluxe Edition - Bonus Demos)")]
    [InlineData("Artaud (Edited Version)")]
    [InlineData("Artaud (Versión Explícita)")]
    [InlineData("Artaud (Versión Álbum)")]
    [InlineData("Artaud (2011 Version)")]
    [InlineData("Artaud (US Version)")]
    public void Extras_and_repackaging_are_the_same_album(string title)
    {
        Assert.Equal("Artaud", Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("Amnesiac (The Expedition)")]
    public void Words_and_brackets_are_not_cut_apart(string title)
    {
        Assert.Equal(title, Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("Lady Soul (Remastered (2009))", "Lady Soul")]
    [InlineData("Lady Soul [Remastered (2011)]", "Lady Soul")]
    [InlineData("Lady Soul (Deluxe Edition [Remastered])", "Lady Soul")]
    [InlineData("Lady Soul (Reedición)", "Lady Soul")]
    [InlineData("Lady Soul (Reedición 2009)", "Lady Soul")]
    [InlineData("Lady Soul - Reedición", "Lady Soul")]
    [InlineData("Lady Soul (Superdeluxe)", "Lady Soul")]
    [InlineData("Lady Soul (En Vivo (Remastered))", "Lady Soul (En Vivo)")]
    [InlineData("Lady Soul (Live at Wembley (Remastered))", "Lady Soul (Live at Wembley)")]
    public void Nested_and_reissue_suffixes_are_editions(string title, string expected)
    {
        Assert.Equal(expected, Matcher.CleanTitle(title));
    }

    [Theory]
    [InlineData("babasonicos en vivo", "Love", "Babasónicos")]
    [InlineData("soda stereo en vivo", "Line", "Soda Stereo")]
    [InlineData("los pericos en vivo", "Lime", "Los Pericos")]
    [InlineData("hole en vivo", "Live Through This", "Hole")]
    [InlineData("wings en vivo", "Live and Let Die", "Wings")]
    public void Asking_for_a_live_album_does_not_find_a_studio_one(string raw, string title, string artist)
    {
        var results = Search(raw, [Spotify(title, artist, 2000)], []);
        Assert.True(results[0].Score < Matcher.ConfidentScore, $"score {results[0].Score}");
    }

    [Fact]
    public void A_single_version_stays_apart()
    {
        Assert.Equal("Artaud (Single Version)", Matcher.CleanTitle("Artaud (Single Version)"));
    }

    [Theory]
    [InlineData("X (Live)", "X (Live / Remastered 2014)")]
    [InlineData("X (Live)", "X (En Vivo)")]
    [InlineData("X (En Directo)", "X - En Concierto")]
    [InlineData("X (Live Version)", "X (Versión en vivo)")]
    public void Live_in_any_wording_is_one_album(string onSpotify, string onTidal)
    {
        var result = Assert.Single(Search("artist x", [Spotify(onSpotify, "Artist", 2014)], [Tidal(onTidal, "Artist", 2014)]));
        Assert.Equal(result.TitleKey, Matcher.Key(onTidal));
    }

    [Theory]
    [InlineData("demasiado ego")]
    [InlineData("demasiado ego en vivo")]
    [InlineData("demasiado ego live")]
    [InlineData("demasiado ego en vivoo")]   // an OCR typo in the words that have a synonym
    public void A_live_album_is_still_found(string raw)
    {
        var results = Search(raw, [Spotify("Demasiado Ego (En Vivo - Edición Remasterizada 2016)", "Charly García", 2016)], []);
        Assert.True(results[0].Score >= Matcher.ConfidentScore, $"score {results[0].Score}");
    }

    [Fact]
    public void Overlong_text_is_clipped_before_matching()
    {
        var hostile = new string('a', 4000);
        var clipped = new string('a', 2500);

        Assert.Equal(clipped, Matcher.CleanTitle(hostile));
        Assert.Equal(clipped, Matcher.Normalize(hostile));
        Assert.Equal(clipped, Matcher.Key(hostile));
    }

    [Fact]
    public void Clipping_does_not_cut_a_character_in_half()
    {
        // The emoji is two chars, one on each side of the limit; half of one makes string.Normalize throw.
        var title = new string('a', 2499) + "\U0001F600";

        Assert.Equal(new string('a', 2499), Matcher.CleanTitle(title));
        Assert.Equal(new string('a', 2499), Matcher.Normalize(title));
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
