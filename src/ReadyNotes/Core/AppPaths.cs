namespace ReadyNotes.Core;

/// <summary>Where the app keeps its things: one folder, with all the notes in one file.</summary>
public static class AppPaths
{
    public const string AppName = "Ready Notes";

    public static string Data { get; private set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    /// <summary>A copy started with a data folder of its own (--data-dir), for testing: it leaves Windows' settings alone.</summary>
    public static bool IsTestCopy { get; private set; }

    public static bool IsInstalled => File.Exists(Path.Combine(AppContext.BaseDirectory, "unins000.exe"));

    public static string Database => Path.Combine(Data, "notes.db");
    public static string SafetyCopies => Path.Combine(Data, "safety copies");

    public static string DefaultBackupFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Ready Notes Backups");

    public static void Use(string folder)
    {
        Data = Path.GetFullPath(folder);
        IsTestCopy = true;
    }
}
