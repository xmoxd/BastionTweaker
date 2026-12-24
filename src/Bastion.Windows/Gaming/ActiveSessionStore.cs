using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Persistence;
using Bastion.Windows.Serialization;
using Bastion.Windows.UserFiles;

namespace Bastion.Windows.Gaming;

/// <summary>
/// Keeps the running game session's record in the "game-session" folder of Bastion's data
/// folder, which only administrators and SYSTEM can change, encrypted for the Windows user
/// with Windows data protection. Each write replaces the file in one step, so a crash leaves
/// either the old record or the new one.
/// </summary>
public sealed class ActiveSessionStore : IActiveSessionStore
{
    #region Constants
    public const string FolderName = "game-session";
    public const string FileName = "active.bin";
    #endregion

    #region Static Fields
    private static readonly byte[] purpose = Encoding.UTF8.GetBytes("Bastion game session record v1");
    #endregion

    #region Fields
    private readonly IAppDataFolder appData;
    private readonly IDataResetLog resets;
    private readonly Lock gate = new Lock();
    #endregion

    public ActiveSessionStore(IAppDataFolder appData, IDataResetLog resets)
    {
        this.appData = appData;
        this.resets = resets;
    }

    #region Public Methods
    public ActiveSession? Read()
    {
        lock (gate)
        {
            string path = GetPath();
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

            byte[]? contents = UserDataProtection.Unprotect(bytes, purpose);
            DataReadResult<ActiveSession>? result = contents == null ? null : DataFileReader.Read(WindowsDataFormats.GameSession, contents);

            if (result?.Value != null)
                return result.Value;

            try
            {
                DataFiles.Reject(path, DataKind.GameSession, result?.Problem ?? "The record could not be decrypted for this Windows account.", resets);
            }
            catch (InvalidDataException)
            {
                // The background watcher cannot repair from it either; the app sets it aside.
            }

            return null;
        }
    }

    public void Write(ActiveSession session)
    {
        lock (gate)
        {
            byte[] contents = DataFileReader.Write(WindowsDataFormats.GameSession, session);
            string path = GetPath();
            string temporaryPath = path + ".tmp";
            File.WriteAllBytes(temporaryPath, UserDataProtection.Protect(contents, purpose));
            File.Move(temporaryPath, path, true);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            File.Delete(GetPath());
        }
    }
    #endregion

    #region Private Methods
    private string GetPath()
    {
        return Path.Join(appData.GetFolder(FolderName), FileName);
    }
    #endregion
}
