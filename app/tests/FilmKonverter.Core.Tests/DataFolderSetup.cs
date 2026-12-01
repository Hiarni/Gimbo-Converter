using System.Runtime.CompilerServices;
using FilmKonverter.Core.Library;

namespace FilmKonverter.Core.Tests;

internal static class DataFolderSetup
{
    // Der Lauf-Ordner aller Tests: wird am Prozessende gelöscht (TestTemp).
    public static string Base => TestTemp.Root;

    [ModuleInitializer]
    internal static void Init()
    {
        DataStore.Configure(Path.Combine(Base, "Daten"), Path.Combine(Base, "Test"), share: true);
    }
}
