namespace Queueify.Launcher;

/// <summary>What the starter says: its loading screen, and when it can't start the app. It has no string tables of its own.</summary>
public static class StarterMessage
{
    public static string For(Exception error, bool spanish) => error is BundleDamagedException
        ? (spanish ? "Esta copia de Batea está dañada o incompleta. Descargala de nuevo."
                   : "This copy of Batea is damaged or incomplete. Download it again.")
        : (spanish ? "Batea no pudo arrancar." : "Batea couldn't start.") + "\n\n" + error.Message;

    /// <summary>The line under the name on the loading screen.</summary>
    public static string Loading(bool unpacking, bool spanish) => unpacking
        ? (spanish ? "Preparando Batea…" : "Getting Batea ready…")
        : (spanish ? "Abriendo…" : "Starting…");

    /// <summary>
    /// How long to wait before showing the loading screen: at once when a new version unpacks (a few
    /// seconds), and only when it's slow otherwise (an unpacked version opens in under a second).
    /// </summary>
    public static TimeSpan LoadingDelay(bool unpacking) => unpacking ? TimeSpan.Zero : TimeSpan.FromMilliseconds(600);

    /// <summary>The app ended before showing its window: what to tell the user instead of nothing.</summary>
    public static string ClosedWhileStarting(int exitCode, bool spanish) => spanish
        ? $"Batea se cerró al arrancar (código {exitCode}). Si vuelve a pasar, crash.log dice por qué: está en %LOCALAPPDATA%\\Queueify, o en la carpeta Data al lado del exe."
        : $"Batea closed while starting (code {exitCode}). If it keeps happening, crash.log says why: it's in %LOCALAPPDATA%\\Queueify, or in the Data folder next to the exe.";
}