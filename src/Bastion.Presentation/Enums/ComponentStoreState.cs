namespace Bastion.Presentation.Enums;

/// <summary>
/// The component store item on the Clean page, one Figma state each.
/// </summary>
public enum ComponentStoreState
{
    /// <summary>
    /// Never measured: a Measure button, and the check box is unavailable.
    /// </summary>
    NotMeasured,

    /// <summary>
    /// DISM is measuring: a progress ring, the time it takes and a Stop button.
    /// </summary>
    Measuring,

    /// <summary>
    /// The last measurement's size and date, with a Measure again link.
    /// </summary>
    Measured
}
