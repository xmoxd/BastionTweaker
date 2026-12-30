namespace Bastion.Windows.Cleaning;

/// <summary>
/// One plan item handed to the <see cref="HandleDeleter"/>, with the rules that apply to
/// it at deletion time.
/// </summary>
public sealed class DeleteTarget
{
    #region Properties
    /// <summary>
    /// Path of the file, folder or link, as the plan lists it.
    /// </summary>
    public required string Path { get; init; }

    /// <summary>
    /// The final path of the allowed root. Everything deleted must resolve strictly
    /// inside it.
    /// </summary>
    public required string ResolvedRoot { get; init; }

    /// <summary>
    /// When set, files and links created or written in the 24 hours before this moment
    /// are left alone, as are empty folders that new.
    /// </summary>
    public DateTimeOffset? AgeReference { get; init; }

    /// <summary>
    /// When true, the item is a bin or obj folder: it is deleted only while a project file
    /// sits beside it and it is still proven build output.
    /// </summary>
    public bool IsBuildOutput { get; init; }

    /// <summary>
    /// For build output, whether it must still carry restore evidence when deleted. False
    /// only for a folder a person ticked knowing Bastion could not confirm it.
    /// </summary>
    public bool RequiresBuildEvidence { get; init; } = true;

    /// <summary>
    /// When true, a file another program has open is handed to Windows to delete at the
    /// next restart, once it passes every rule a deletion would, instead of being skipped.
    /// Only temporary files are.
    /// </summary>
    public bool RemoveAtRestartWhenInUse { get; init; }
    #endregion
}
