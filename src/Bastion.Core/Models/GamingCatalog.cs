namespace Bastion.Core.Models;

/// <summary>
/// The data game sessions follow: programs a session never touches, the services it may
/// stop, and suggestions for busy programs. Program entries are file names.
/// </summary>
public sealed class GamingCatalog
{
    #region Properties
    /// <summary>
    /// Windows and shell programs a session never touches, such as the desktop window
    /// manager and the audio engine.
    /// </summary>
    public IReadOnlyList<string> NeverTouch { get; init; } = [];

    /// <summary>
    /// Anti-cheat programs; never touched.
    /// </summary>
    public IReadOnlyList<string> AntiCheat { get; init; } = [];

    /// <summary>
    /// Antivirus programs; never touched. Products registered with Windows Security are
    /// added to these at run time.
    /// </summary>
    public IReadOnlyList<string> Antivirus { get; init; } = [];

    /// <summary>
    /// Game launchers; never touched, since games rely on them while they run.
    /// </summary>
    public IReadOnlyList<string> Launchers { get; init; } = [];

    /// <summary>
    /// Services set to start when needed that a session may stop, by service name.
    /// </summary>
    public IReadOnlyList<string> StoppableServices { get; init; } = [];

    public IReadOnlyList<ProgramSuggestion> Suggestions { get; init; } = [];
    #endregion
}
