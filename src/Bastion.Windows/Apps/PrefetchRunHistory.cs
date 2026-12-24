using Bastion.Core.Interfaces;

namespace Bastion.Windows.Apps;

/// <summary>
/// When programs last ran, from the Prefetch folder: Windows writes NAME.EXE-HASH.pf each
/// time a program starts. The folder is read again after a minute. When Prefetch is off
/// or can't be read, nothing is known.
/// </summary>
public sealed class PrefetchRunHistory : IProgramRunHistory
{
    #region Constants
    private const string PrefetchPattern = "*.pf";
    private const char HashSeparator = '-';
    #endregion

    #region Static Fields
    private static readonly TimeSpan readAgainAfter = TimeSpan.FromMinutes(1);
    #endregion

    #region Fields
    private readonly string folder;
    private readonly TimeProvider timeProvider;
    private readonly Lock gate = new Lock();
    private Dictionary<string, DateTimeOffset> runs = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);
    private DateTimeOffset readAt = DateTimeOffset.MinValue;
    #endregion

    public PrefetchRunHistory(TimeProvider timeProvider) : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Prefetch"), timeProvider)
    {
    }

    public PrefetchRunHistory(string folder, TimeProvider timeProvider)
    {
        this.folder = folder;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public DateTimeOffset? LastRunOf(IReadOnlyCollection<string> executableNames)
    {
        Dictionary<string, DateTimeOffset> known = Current();
        DateTimeOffset? latest = null;

        foreach (string name in executableNames)
        {
            if (known.TryGetValue(name, out DateTimeOffset run) && (latest == null || run > latest))
                latest = run;
        }

        return latest;
    }
    #endregion

    #region Private Methods
    private Dictionary<string, DateTimeOffset> Current()
    {
        lock (gate)
        {
            DateTimeOffset now = timeProvider.GetUtcNow();

            if (now - readAt >= readAgainAfter)
            {
                runs = Read();
                readAt = now;
            }

            return runs;
        }
    }

    private Dictionary<string, DateTimeOffset> Read()
    {
        Dictionary<string, DateTimeOffset> read = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        try
        {
            foreach (FileInfo file in new DirectoryInfo(folder).EnumerateFiles(PrefetchPattern))
            {
                string stem = Path.GetFileNameWithoutExtension(file.Name);
                int separator = stem.LastIndexOf(HashSeparator);

                if (separator <= 0)
                    continue;

                string program = stem[..separator];
                DateTimeOffset run = new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero);

                if (!read.TryGetValue(program, out DateTimeOffset earlier) || run > earlier)
                    read[program] = run;
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException)
        {
            return read;
        }

        return read;
    }
    #endregion
}
