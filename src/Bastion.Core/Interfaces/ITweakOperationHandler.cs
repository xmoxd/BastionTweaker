using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads and writes one kind of tweak operation. There is one handler per
/// <see cref="TweakOperationKind"/> and no other tweak logic.
/// </summary>
public interface ITweakOperationHandler
{
    public TweakOperationKind Kind { get; }

    /// <summary>
    /// False when the operation cannot apply on this PC, such as the hibernation file type
    /// while hibernation is off.
    /// </summary>
    public bool IsApplicable(TweakOperation operation);

    /// <summary>
    /// The current value; null when a registry value or task does not exist.
    /// </summary>
    public TweakValue? Read(TweakOperation operation);

    /// <summary>
    /// Writes the value. Null removes a registry value.
    /// </summary>
    public void Write(TweakOperation operation, TweakValue? value);
}
