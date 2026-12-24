using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Windows.Serialization;

/// <summary>
/// Reads and writes Bastion's data files through <see cref="DataFileReader"/>.
///
/// A file that cannot be read is never used and never written over: in the app it is
/// renamed to "name.unreadable-&lt;time&gt;" next to where it was, reported to the reset
/// log, and the caller starts that part from its defaults. Elsewhere it stops the work
/// that needed it with <see cref="InvalidDataException"/>, and the app sets it aside at
/// its next start.
/// </summary>
public static class DataFiles
{
    #region Constants
    public const string SetAsideMarker = ".unreadable-";
    private const string TimeFormat = "yyyyMMdd'T'HHmmss'Z'";
    private const string TemporaryExtension = ".tmp";
    #endregion

    #region Static Methods
    /// <summary>
    /// The file's contents; null when there is no file, when it was set aside, or when
    /// Windows would not let it be read just now (it is then left as it is).
    /// </summary>
    public static T? Read<T>(string path, DataFormat<T> format, IDataResetLog resets) where T : class
    {
        byte[] bytes;

        try
        {
            bytes = File.ReadAllBytes(path);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        DataReadResult<T> result = DataFileReader.Read(format, bytes);

        if (result.Value != null)
            return result.Value;

        Reject(path, format.Kind, result.Problem, resets);
        return null;
    }

    /// <summary>
    /// For files that are each one record and never rewritten, such as journal entries and
    /// plans: outside the app a record that cannot be read is skipped rather than refused,
    /// because nothing will write over it.
    /// </summary>
    public static T? ReadRecord<T>(string path, DataFormat<T> format, IDataResetLog resets) where T : class
    {
        try
        {
            return Read(path, format, resets);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    public static void Write<T>(string path, DataFormat<T> format, T value) where T : class
    {
        string temporaryPath = path + TemporaryExtension;
        File.WriteAllBytes(temporaryPath, DataFileReader.Write(format, value));
        File.Move(temporaryPath, path, true);
    }

    /// <summary>
    /// Sets an unreadable file aside and reports it, or refuses it where files are not set aside.
    /// </summary>
    public static void Reject(string path, DataKind kind, string? problem, IDataResetLog resets)
    {
        if (!resets.MaySetAside)
            throw new InvalidDataException($"{Path.GetFileName(path)} could not be read: {problem}");

        DateTimeOffset at = DateTimeOffset.UtcNow;
        string target = SetAsidePath(path, at);
        File.Move(path, target, false);
        resets.Report(new DataReset { Kind = kind, FilePath = path, SetAsidePath = target, Problem = problem ?? string.Empty, At = at });
    }

    /// <summary>
    /// "app.json.unreadable-20261223T101500Z", with "-2", "-3"... when that name is taken.
    /// </summary>
    public static string SetAsidePath(string path, DateTimeOffset at)
    {
        string basePath = path + SetAsideMarker + at.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);
        string candidate = basePath;

        for (int number = 2; File.Exists(candidate) || Directory.Exists(candidate); number++)
            candidate = $"{basePath}-{number}";

        return candidate;
    }
    #endregion
}
