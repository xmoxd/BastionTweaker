namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One row of the two-column facts grid in the item view. Each row is as tall as its taller
/// fact, so a long subject or a secret with "Show" is never cut off.
/// </summary>
public sealed class VaultFactRowViewModel
{
    #region Properties
    public VaultFieldViewModel Left { get; }

    public VaultFieldViewModel? Right { get; }

    public bool HasRight
    {
        get
        {
            return Right != null;
        }
    }
    #endregion

    public VaultFactRowViewModel(VaultFieldViewModel left, VaultFieldViewModel? right)
    {
        Left = left;
        Right = right;
    }

    #region Static Methods
    /// <summary>
    /// Pairs the facts in reading order: first and second on the first row, and so on.
    /// </summary>
    public static List<VaultFactRowViewModel> Pair(IReadOnlyList<VaultFieldViewModel> facts)
    {
        List<VaultFactRowViewModel> rows = [];

        for (int index = 0; index < facts.Count; index += 2)
            rows.Add(new VaultFactRowViewModel(facts[index], index + 1 < facts.Count ? facts[index + 1] : null));

        return rows;
    }
    #endregion
}
