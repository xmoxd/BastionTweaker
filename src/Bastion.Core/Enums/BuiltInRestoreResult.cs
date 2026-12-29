namespace Bastion.Core.Enums;

public enum BuiltInRestoreResult
{
    /// <summary>
    /// Registered again from the files Windows kept.
    /// </summary>
    Restored,

    /// <summary>
    /// Its files are gone, so it has to be installed from the Microsoft Store.
    /// </summary>
    FilesGone,

    /// <summary>
    /// Windows refused to register it, or it is still missing afterwards.
    /// </summary>
    Failed
}
