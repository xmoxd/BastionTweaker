namespace Bastion.Core.Models;

/// <summary>
/// How far a move has come: which step, and bytes copied of the total.
/// </summary>
public sealed class MoveProgress
{
    #region Properties
    /// <summary>
    /// 1 while copying, 2 while checking each copy, 3 while removing the originals.
    /// </summary>
    public int Step { get; init; }

    public long BytesDone { get; init; }

    public long BytesTotal { get; init; }
    #endregion
}
