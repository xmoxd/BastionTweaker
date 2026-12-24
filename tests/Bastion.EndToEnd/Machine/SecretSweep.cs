using System.Text;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The secrets the vault steps typed, kept in memory only, and a search for them in every
/// file Bastion wrote, its History and logs, and the run's own results. A secret is looked
/// for as UTF-8 and as UTF-16, and a hit is reported as "secret N found in file", never
/// with the value.
///
/// Files a step chose on purpose to hold a secret (a saved recovery key, a plain export,
/// the seeded test files) live in the work folder, which is not searched.
/// </summary>
public static class SecretSweep
{
    #region Constants
    private const int ChunkSize = 8 * 1024 * 1024;
    #endregion

    #region Static Fields
    private static readonly List<string> secrets = [];
    private static readonly object gate = new object();
    #endregion

    #region Static Methods
    /// <summary>
    /// Remembers a secret for later sweeps and returns it, so a step can write
    /// <c>string token = SecretSweep.Remember(...)</c>.
    /// </summary>
    public static string Remember(string secret)
    {
        lock (gate)
        {
            if (!secrets.Contains(secret, StringComparer.Ordinal))
                secrets.Add(secret);
        }

        return secret;
    }

    public static int Count()
    {
        lock (gate)
        {
            return secrets.Count;
        }
    }

    /// <summary>
    /// True when the text holds one of the remembered secrets, so a step can check what the
    /// window shows without writing it anywhere.
    /// </summary>
    public static bool AnyIn(IEnumerable<string> texts)
    {
        List<string> copy = Copy();
        return texts.Any(text => copy.Any(secret => text.Contains(secret, StringComparison.Ordinal)));
    }

    /// <summary>
    /// The numbers of the remembered secrets one file holds, for a file the step itself
    /// chose to check, such as an encrypted export.
    /// </summary>
    public static IReadOnlyList<int> FoundIn(string file)
    {
        return Search(file, Needles(Copy()));
    }

    /// <summary>
    /// Searches the folders and fails the step on the first hits, naming the secret's number
    /// and the file.
    /// </summary>
    public static void Check(StepContext context)
    {
        List<string> copy = Copy();

        if (copy.Count == 0)
            return;

        List<(byte[] Bytes, int Number)> needles = Needles(copy);
        List<string> hits = [];
        int files = 0;

        foreach (string folder in Folders(context))
        {
            if (!Directory.Exists(folder))
                continue;

            foreach (string file in Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }))
            {
                IReadOnlyList<int>? found = SafeSearch(file, needles);

                if (found == null)
                    continue;

                files++;
                hits.AddRange(found.Select(number => $"secret {number} found in {file}"));
            }
        }

        context.Check(hits.Count == 0, string.Join("; ", hits.Distinct(StringComparer.Ordinal)));
        context.Pass($"none of {copy.Count} secrets is in the {files} files Bastion and the runner wrote");
    }

    private static List<string> Copy()
    {
        lock (gate)
        {
            return [.. secrets];
        }
    }

    private static List<(byte[] Bytes, int Number)> Needles(List<string> copy)
    {
        List<(byte[] Bytes, int Number)> needles = [];

        for (int index = 0; index < copy.Count; index++)
        {
            needles.Add((Encoding.UTF8.GetBytes(copy[index]), index + 1));
            needles.Add((Encoding.Unicode.GetBytes(copy[index]), index + 1));
        }

        return needles;
    }

    private static IReadOnlyList<int>? SafeSearch(string file, List<(byte[] Bytes, int Number)> needles)
    {
        try
        {
            return Search(file, needles);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Reads the file in chunks that overlap by the longest needle, so a large attachment is
    /// searched without holding it whole.
    /// </summary>
    private static IReadOnlyList<int> Search(string file, List<(byte[] Bytes, int Number)> needles)
    {
        HashSet<int> found = [];

        if (needles.Count == 0)
            return [];

        int overlap = needles.Max(needle => needle.Bytes.Length);
        byte[] buffer = new byte[ChunkSize + overlap];
        int kept = 0;

        using FileStream stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        while (true)
        {
            int read = stream.Read(buffer, kept, ChunkSize);

            if (read == 0)
                break;

            int length = kept + read;
            ReadOnlySpan<byte> span = buffer.AsSpan(0, length);

            foreach ((byte[] needle, int number) in needles)
            {
                if (span.IndexOf(needle) >= 0)
                    found.Add(number);
            }

            kept = Math.Min(overlap, length);
            Buffer.BlockCopy(buffer, length - kept, buffer, 0, kept);
        }

        return [.. found.Order()];
    }

    private static IEnumerable<string> Folders(StepContext context)
    {
        yield return PersonalFolders.Root();
        yield return BastionInstall.DataFolder();
        yield return context.Paths.Results;
        yield return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CrashDumps");
        yield return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Windows", "WER");
    }
    #endregion
}
