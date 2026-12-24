namespace Bastion.Core.Interfaces;

/// <summary>
/// The PC's memory and how long it has been without keyboard or mouse input.
/// </summary>
public interface IMachineMemory
{
    public long TotalBytes { get; }

    public long InUseBytes { get; }

    public TimeSpan SinceLastInput { get; }
}
