using Queueify.Launcher;

namespace Queueify.Tests;

// What the download's starter says when it can't start the app, in the Windows language.
public class StarterMessageTests
{
    [Fact]
    public void A_damaged_download_asks_to_download_again()
    {
        Assert.Equal("This copy of Batea is damaged or incomplete. Download it again.",
            StarterMessage.For(new BundleDamagedException("hash"), spanish: false));
        Assert.Equal("Esta copia de Batea está dañada o incompleta. Descargala de nuevo.",
            StarterMessage.For(new BundleDamagedException("hash"), spanish: true));
    }

    [Fact]
    public void Anything_else_says_what_happened()
    {
        Assert.Equal("Batea couldn't start.\n\nDisk full.", StarterMessage.For(new IOException("Disk full."), spanish: false));
        Assert.Equal("Batea no pudo arrancar.\n\nDisk full.", StarterMessage.For(new IOException("Disk full."), spanish: true));
    }

    [Fact]
    public void The_loading_screen_says_what_is_happening()
    {
        Assert.Equal("Getting Batea ready…", StarterMessage.Loading(unpacking: true, spanish: false));
        Assert.Equal("Preparando Batea…", StarterMessage.Loading(unpacking: true, spanish: true));
        Assert.Equal("Starting…", StarterMessage.Loading(unpacking: false, spanish: false));
        Assert.Equal("Abriendo…", StarterMessage.Loading(unpacking: false, spanish: true));
    }

    [Fact]
    public void The_loading_screen_shows_at_once_for_a_new_version_and_only_when_slow_otherwise()
    {
        // A version already unpacked opens in well under a second: no screen that flashes and goes.
        Assert.Equal(TimeSpan.Zero, StarterMessage.LoadingDelay(unpacking: true));
        Assert.Equal(TimeSpan.FromMilliseconds(600), StarterMessage.LoadingDelay(unpacking: false));
    }

    [Fact]
    public void An_app_that_closes_before_its_window_opens_says_where_to_look()
    {
        Assert.Equal(@"Batea closed while starting (code 3). If it keeps happening, crash.log says why: it's in %LOCALAPPDATA%\Queueify, or in the Data folder next to the exe.",
            StarterMessage.ClosedWhileStarting(3, spanish: false));
        Assert.Equal(@"Batea se cerró al arrancar (código 3). Si vuelve a pasar, crash.log dice por qué: está en %LOCALAPPDATA%\Queueify, o en la carpeta Data al lado del exe.",
            StarterMessage.ClosedWhileStarting(3, spanish: true));
    }
}