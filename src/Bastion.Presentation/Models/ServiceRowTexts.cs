namespace Bastion.Presentation.Models;

/// <summary>
/// The words every service row shows, looked up once per page.
/// </summary>
public sealed record ServiceRowTexts(string Running, string Stopped, string Changing, string Start, string Stop, IReadOnlyList<string> StartTypes);
