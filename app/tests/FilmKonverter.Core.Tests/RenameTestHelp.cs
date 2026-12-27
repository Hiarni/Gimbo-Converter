using FilmKonverter.Core.Rename;

namespace FilmKonverter.Core.Tests;

internal static class RenameTestHelp
{
    /// <summary>Ein Quellordner, wahlweise mit Zielordner als Bibliothek.</summary>
    public static List<RenameItem> Analyze(string root, RenameOptions opt, string? outputRoot = null) =>
        RenamePlanner.Analyze([root], outputRoot is null ? opt : new RenameOptions
        {
            Kind = opt.Kind, Template = opt.Template, UseNfo = opt.UseNfo, IncludeTarget = opt.IncludeTarget, SeriesFilter = opt.SeriesFilter,
            Extensions = opt.Extensions, LocalJournalDir = opt.LocalJournalDir, Libraries = [.. opt.Libraries, new RenameLibrary(root, outputRoot)],
        });
}
