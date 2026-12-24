using System.Globalization;
using System.Text;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Windows.Diagnostics;

/// <summary>
/// crash.txt in Bastion's data folder, written when the app closes on an exception, and the
/// crashes folder beside it: earlier crashes under dated names, and problems.txt for parts
/// that failed without closing the app. Only administrators can read or change the folder,
/// and every text written here has been scrubbed of personal folders and secrets first.
/// </summary>
public sealed class CrashReportFiles : ICrashReports
{
    #region Constants
    public const string CrashFileName = "crash.txt";
    private const string FolderName = "crashes";
    private const string ProblemsFileName = "problems.txt";
    private const string KeptPattern = "crash-*.txt";
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";
    private const int KeptCrashes = 10;
    private const int MaximumCrashCharacters = 200_000;
    private const long MaximumProblemBytes = 256 * 1024;
    #endregion

    #region Static Fields
    private static readonly Lock problemLock = new Lock();
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly TimeProvider timeProvider;
    #endregion

    public CrashReportFiles(IAppDataFolder appData, TimeProvider timeProvider)
    {
        this.appData = appData;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public CrashReport? TakeLast()
    {
        try
        {
            string folder = appData.GetFolder(FolderName);
            string path = Path.Join(Path.GetDirectoryName(folder), CrashFileName);

            if (!File.Exists(path))
                return null;

            string text = File.ReadAllText(path);
            DateTimeOffset at = new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero);
            int lineEnd = text.IndexOf('\n', StringComparison.Ordinal);

            if (lineEnd > 0 && DateTimeOffset.TryParse(text.AsSpan(0, lineEnd).Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset written))
            {
                at = written;
                text = text[(lineEnd + 1)..];
            }

            File.Move(path, KeptPath(folder, at), false);
            Prune(folder);
            return new CrashReport(at, text.Length > MaximumCrashCharacters ? text[..MaximumCrashCharacters] : text.TrimEnd());
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void RecordProblem(string text)
    {
        try
        {
            string path = Path.Join(appData.GetFolder(FolderName), ProblemsFileName);
            string line = $"{timeProvider.GetUtcNow():O} {text.ReplaceLineEndings(" | ")}{Environment.NewLine}";

            lock (problemLock)
            {
                File.AppendAllText(path, line, Encoding.UTF8);

                // The oldest half goes once the file is large; the newest problems matter most.
                if (new FileInfo(path).Length > MaximumProblemBytes)
                {
                    string[] lines = File.ReadAllLines(path);
                    File.WriteAllLines(path, lines.Skip(lines.Length / 2), Encoding.UTF8);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A problem that cannot be written down is still shown in the app.
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Writes crash.txt as the app closes: the time first, then the scrubbed details. Called
    /// from the crash handler, where the app's services may no longer work, so it takes the
    /// data folder itself and never throws.
    /// </summary>
    public static void WriteCrash(string dataFolder, DateTimeOffset at, string scrubbedText)
    {
        try
        {
            File.WriteAllText(Path.Join(dataFolder, CrashFileName), $"{at:O}{Environment.NewLine}{scrubbedText}", Encoding.UTF8);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string KeptPath(string folder, DateTimeOffset at)
    {
        string basePath = Path.Join(folder, "crash-" + at.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture));
        string candidate = basePath + ".txt";

        for (int number = 2; File.Exists(candidate); number++)
            candidate = $"{basePath}-{number}.txt";

        return candidate;
    }

    private static void Prune(string folder)
    {
        foreach (FileInfo old in new DirectoryInfo(folder).EnumerateFiles(KeptPattern).OrderByDescending(file => file.LastWriteTimeUtc).Skip(KeptCrashes))
            old.Delete();
    }
    #endregion
}
