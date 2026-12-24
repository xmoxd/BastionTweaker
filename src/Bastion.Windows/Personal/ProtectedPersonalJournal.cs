using Bastion.Core.Enums;
using System.Text;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.UserFiles;

namespace Bastion.Windows.Personal;

/// <summary>
/// %LOCALAPPDATA%\Bastion\History\personal.dat in the desktop user's own profile: the
/// vault and subscription actions History shows, by title only, protected with Windows
/// data protection for that person. Item titles are personal, so they are kept out of
/// Bastion's machine-wide data folder. Every file operation runs with that person's
/// rights, refuses links and is atomic; what is read back is untrusted input.
/// </summary>
public sealed class ProtectedPersonalJournal : IPersonalJournal
{
    #region Constants
    private const string FileName = "personal.dat";
    #endregion

    #region Static Fields
    private static readonly byte[] purpose = Encoding.UTF8.GetBytes("Bastion personal history");
    #endregion

    #region Fields
    private readonly IDesktopUserRights rights;
    private readonly IDataResetLog resets;
    private readonly Lazy<string> folder;
    private readonly Lock gate = new Lock();
    #endregion

    public ProtectedPersonalJournal(IDesktopUserRights rights, IDataResetLog resets)
    {
        this.rights = rights;
        this.resets = resets;
        folder = new Lazy<string>(() => Path.Join(rights.KnownFolder(KnownFolders.LocalAppData), "Bastion", "History"));
    }

    public ProtectedPersonalJournal(IDesktopUserRights rights, IDataResetLog resets, string folder)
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
    public void Write(PersonalChange change)
    {
        PersonalChange clean = change with { Subject = PersonalJournalCodec.CleanSubject(change.Subject) };

        lock (gate)
        {
            List<PersonalChange> changes = [.. ReadAll(), clean];
            byte[] contents = PersonalJournalCodec.Serialize(changes);

            rights.Run(() =>
            {
                string root = SafeUserFiles.EnsureFolder(Folder);
                SafeUserFiles.WriteAll(Path.Join(root, FileName), root, UserDataProtection.Protect(contents, purpose));
            });
        }
    }

    public IReadOnlyList<PersonalChange> ReadAll()
    {
        (bool present, byte[]? bytes) = rights.Run(() =>
        {
            if (!Directory.Exists(Folder))
                return (false, (byte[]?)null);

            string root = SafeUserFiles.EnsureFolder(Folder);
            string path = Path.Join(root, FileName);

            if (!SafeUserFiles.IsFile(path, root))
                return (false, null);

            try
            {
                return (true, UserDataProtection.Unprotect(SafeUserFiles.ReadAll(path, root, PersonalJournalCodec.MaximumBytes + 4096), purpose));
            }
            catch (IOException)
            {
                // Not readable just now; left as it is.
                return (false, null);
            }
        });

        if (!present)
            return [];

        List<PersonalChange>? changes = bytes == null ? null : PersonalJournalCodec.TryParse(bytes);

        if (changes != null)
            return changes;

        PersonalDataFiles.SetAside(rights, Folder, FileName, DataKind.PersonalHistory, "The personal history could not be read.", resets);
        return [];
    }
    #endregion
}
