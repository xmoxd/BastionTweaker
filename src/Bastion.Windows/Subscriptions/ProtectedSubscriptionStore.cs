using Bastion.Core.Enums;
using System.Text;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Persistence;
using Bastion.Core.Services;
using Bastion.Windows.UserFiles;

namespace Bastion.Windows.Subscriptions;

/// <summary>
/// %LOCALAPPDATA%\Bastion\Subscriptions in the desktop user's own profile:
/// subscriptions.dat, reminders.dat and reminders-shown.dat, each protected with Windows
/// data protection for that person and written atomically. Every file operation, CSV
/// import and export included, runs with that person's rights and refuses links. What is
/// read back is untrusted input and goes through the strict readers in Bastion.Core.
/// </summary>
public sealed class ProtectedSubscriptionStore : ISubscriptionStore
{
    #region Constants
    private const string BookFileName = "subscriptions.dat";
    private const string RemindersFileName = "reminders.dat";
    private const string ShownFileName = "reminders-shown.dat";
    private const int ShownLimit = 2_000;
    private const int ShownIdLength = 100;
    #endregion

    #region Static Fields
    private static readonly byte[] bookPurpose = Encoding.UTF8.GetBytes("Bastion subscriptions");
    private static readonly byte[] remindersPurpose = Encoding.UTF8.GetBytes("Bastion reminders");
    private static readonly byte[] shownPurpose = Encoding.UTF8.GetBytes("Bastion reminders shown");
    #endregion

    #region Fields
    private readonly IDesktopUserRights rights;
    private readonly IDataResetLog resets;
    private readonly Lazy<string> folder;
    #endregion

    public ProtectedSubscriptionStore(IDesktopUserRights rights, IDataResetLog resets)
    {
        this.rights = rights;
        this.resets = resets;
        folder = new Lazy<string>(() => Path.Join(rights.KnownFolder(KnownFolders.LocalAppData), "Bastion", "Subscriptions"));
    }

    public ProtectedSubscriptionStore(IDesktopUserRights rights, IDataResetLog resets, string folder)
    {
        this.rights = rights;
        this.resets = resets;
        this.folder = new Lazy<string>(() => Path.GetFullPath(folder));
    }

    #region Properties
    public string Folder
    {
        get
        {
            return folder.Value;
        }
    }
    #endregion

    #region Public Methods
    public SubscriptionBook? Load(out string? problem)
    {
        byte[]? bytes = ReadProtected(BookFileName, bookPurpose, SubscriptionBookCodec.MaximumBytes, out bool present, out bool locked);

        if (!present)
        {
            problem = null;
            return new SubscriptionBook();
        }

        if (locked)
        {
            problem = "The subscriptions file is in use. Try again in a moment.";
            return null;
        }

        SubscriptionBook? book = null;

        if (bytes == null)
        {
            problem = "The subscriptions file could not be read for your Windows account. It may have been copied from another account or changed.";
        }
        else
        {
            book = SubscriptionBookCodec.Parse(bytes, out problem);
        }

        if (book != null || problem == null)
            return book;

        // In the app the file is kept under another name and the page starts empty; the
        // reminders task, which only reads it, leaves it for the app.
        if (PersonalDataFiles.SetAside(rights, Folder, BookFileName, DataKind.Subscriptions, problem, resets))
        {
            problem = null;
            return new SubscriptionBook();
        }

        return null;
    }

    public void Save(SubscriptionBook book)
    {
        WriteProtected(BookFileName, bookPurpose, SubscriptionBookCodec.Serialize(book));
    }

    public void SaveReminders(IReadOnlyList<ScheduledReminder> reminders)
    {
        WriteProtected(RemindersFileName, remindersPurpose, ReminderListCodec.Serialize(reminders));
    }

    public IReadOnlyList<ScheduledReminder> LoadReminders()
    {
        byte[]? bytes = ReadProtected(RemindersFileName, remindersPurpose, ReminderListCodec.MaximumBytes, out bool present, out bool locked);

        if (!present || locked)
            return [];

        List<ScheduledReminder>? reminders = bytes == null ? null : ReminderListCodec.TryParse(bytes);

        if (reminders != null)
            return reminders;

        PersonalDataFiles.SetAside(rights, Folder, RemindersFileName, DataKind.Reminders, "The reminder list could not be read.", resets);
        return [];
    }

    public IReadOnlySet<string> LoadShownReminders()
    {
        byte[]? bytes = ReadProtected(ShownFileName, shownPurpose, ReminderListCodec.MaximumBytes, out bool present, out bool locked);

        if (!present || locked)
            return new HashSet<string>(StringComparer.Ordinal);

        List<string>? ids = bytes == null ? null : DataFileReader.Read(PersonalDataFormats.ShownReminders, bytes).Value;

        if (ids == null)
        {
            PersonalDataFiles.SetAside(rights, Folder, ShownFileName, DataKind.ShownReminders, "The list of reminders already shown could not be read.", resets);
            return new HashSet<string>(StringComparer.Ordinal);
        }

        return new HashSet<string>(ids.Take(ShownLimit).Where(id => id.Length <= ShownIdLength), StringComparer.Ordinal);
    }

    public void SaveShownReminders(IReadOnlyCollection<string> ids)
    {
        List<string> kept = [.. ids.Where(id => id.Length <= ShownIdLength && !id.Contains('\n', StringComparison.Ordinal)).TakeLast(ShownLimit)];
        WriteProtected(ShownFileName, shownPurpose, DataFileReader.Write(PersonalDataFormats.ShownReminders, kept));
    }

    public string ReadTextFile(string path, int maximumCharacters)
    {
        return rights.Run(() =>
        {
            string full = Path.GetFullPath(path);
            string root = SafeUserFiles.ResolveFolder(Path.GetDirectoryName(full)!);
            byte[] bytes = SafeUserFiles.ReadAll(full, root, maximumCharacters * 4);
            return Encoding.UTF8.GetString(bytes);
        });
    }

    public void WriteTextFile(string path, string text)
    {
        using PendingUserFile file = rights.Run(() => PendingUserFile.Create(rights, path));
        byte[] bytes = Encoding.UTF8.GetBytes(text);
        file.Stream.Write(bytes);
        file.Commit();
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The decrypted contents. <paramref name="present"/> is false when there is no file;
    /// <paramref name="locked"/> is true when Windows would not let it be read just now,
    /// and then the file is left as it is.
    /// </summary>
    private byte[]? ReadProtected(string name, byte[] purpose, int limit, out bool present, out bool locked)
    {
        (byte[]? bytes, bool exists, bool busy) = rights.Run(() =>
        {
            if (!Directory.Exists(Folder))
                return ((byte[]?)null, false, false);

            string root = SafeUserFiles.EnsureFolder(Folder);
            string path = Path.Join(root, name);

            if (!SafeUserFiles.IsFile(path, root))
                return (null, false, false);

            try
            {
                return (UserDataProtection.Unprotect(SafeUserFiles.ReadAll(path, root, limit + 4096), purpose), true, false);
            }
            catch (IOException)
            {
                return (null, true, true);
            }
        });

        present = exists;
        locked = busy;
        return bytes;
    }

    private void WriteProtected(string name, byte[] purpose, byte[] contents)
    {
        rights.Run(() =>
        {
            string root = SafeUserFiles.EnsureFolder(Folder);
            SafeUserFiles.WriteAll(Path.Join(root, name), root, UserDataProtection.Protect(contents, purpose));
        });
    }
    #endregion
}
