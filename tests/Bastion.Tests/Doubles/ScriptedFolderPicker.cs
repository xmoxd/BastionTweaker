using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Returns the folders and files queued by the test, one per pick; null stands for a closed picker.
/// </summary>
public sealed class ScriptedFolderPicker : IFolderPicker
{
    #region Properties
    public Queue<string?> Folders { get; } = [];

    public Queue<string?> Files { get; } = [];

    public Queue<string?> SaveFiles { get; } = [];

    public Queue<string?> Programs { get; } = [];

    public List<(string Name, string Extension)> SaveRequests { get; } = [];
    #endregion

    #region Public Methods
    public Task<string?> PickFolderAsync()
    {
        return Task.FromResult(Folders.Count > 0 ? Folders.Dequeue() : null);
    }

    public Task<string?> PickFileAsync()
    {
        return Task.FromResult(Files.Count > 0 ? Files.Dequeue() : null);
    }

    public Task<string?> PickProgramAsync()
    {
        return Task.FromResult(Programs.Count > 0 ? Programs.Dequeue() : null);
    }

    public Task<string?> PickSaveFileAsync(string suggestedName, string extension)
    {
        SaveRequests.Add((suggestedName, extension));
        return Task.FromResult(SaveFiles.Count > 0 ? SaveFiles.Dequeue() : null);
    }
    #endregion
}
