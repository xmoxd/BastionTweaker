using Bastion.Core.Models;

namespace Bastion.Catalog.Serialization;

/// <summary>
/// The gaming catalog file as stored.
/// </summary>
internal sealed class GamingDocument
{
    #region Properties
    public int SchemaVersion { get; init; }

    public List<string> NeverTouch { get; init; } = [];

    public List<string> AntiCheat { get; init; } = [];

    public List<string> Antivirus { get; init; } = [];

    public List<string> Launchers { get; init; } = [];

    public List<string> StoppableServices { get; init; } = [];

    public List<ProgramSuggestion> Suggestions { get; init; } = [];
    #endregion
}
