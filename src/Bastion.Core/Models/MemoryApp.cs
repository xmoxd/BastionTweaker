namespace Bastion.Core.Models;

/// <summary>
/// The processes of one program, counted together: a browser with thirty processes is one
/// app using the memory of all thirty.
/// </summary>
public sealed class MemoryApp
{
    #region Properties
    public required string Name { get; init; }

    public required string Path { get; init; }

    public required IReadOnlyList<ProcessMemory> Processes { get; init; }

    public long Bytes
    {
        get
        {
            return Processes.Sum(process => process.PrivateBytes);
        }
    }

    public bool HasWindow
    {
        get
        {
            return Processes.Any(process => process.HasWindow);
        }
    }
    #endregion
}
