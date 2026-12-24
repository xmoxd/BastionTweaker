namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Asks the user to choose a folder or a file.
/// </summary>
public interface IFolderPicker
{
    /// <summary>
    /// Returns the chosen folder's full path, or null when the picker was closed.
    /// </summary>
    public Task<string?> PickFolderAsync();

    /// <summary>
    /// Returns the chosen file's full path, or null when the picker was closed.
    /// </summary>
    public Task<string?> PickFileAsync();

    /// <summary>
    /// Asks where to save a new file and returns its full path, or null when the picker was
    /// closed. The extension includes its dot, such as ".txt".
    /// </summary>
    public Task<string?> PickSaveFileAsync(string suggestedName, string extension);

    /// <summary>
    /// Asks for one program (.exe) and returns its full path, or null when cancelled.
    /// </summary>
    public Task<string?> PickProgramAsync();
}
