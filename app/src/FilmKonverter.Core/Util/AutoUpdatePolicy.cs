namespace FilmKonverter.Core.Util;

/// <summary>Wann Updates von selbst eingespielt werden dürfen (Einstellung „Updates automatisch installieren“).</summary>
public static class AutoUpdatePolicy
{
    /// <summary>Nur wenn eingeschaltet, kein Update schon läuft und nichts bearbeitet wird. Ein Lauf im Dauerbetrieb zählt in der
    /// Wartezeit zwischen zwei Durchläufen als ruhend: Er wird dann beendet und nach dem Neustart fortgesetzt.</summary>
    public static bool MayInstall(bool enabled, bool updateBusy, bool otherWork, bool runBusy, bool betweenPasses) =>
        enabled && !updateBusy && !otherWork && (!runBusy || betweenPasses);
}
