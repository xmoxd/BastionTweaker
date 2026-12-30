using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The Recycle Bin of the account running Bastion, on every drive.
/// </summary>
public interface IRecycleBin
{
    /// <summary>
    /// How much the Recycle Bin holds, or null when Windows cannot say.
    /// </summary>
    public RecycleBinUsage? Query();

    /// <summary>
    /// Empties the Recycle Bin without asking, without a progress window and without a
    /// sound. Throws <see cref="InvalidOperationException"/> when it fails.
    /// </summary>
    public void Empty();
}
