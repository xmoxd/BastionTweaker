namespace Bastion.Core.Models;

/// <summary>
/// The account signed in to the desktop: its security identifier, its name and its own
/// Startup folder. It can differ from the account Bastion runs as, when another
/// administrator approved the elevation prompt.
/// </summary>
public sealed record DesktopAccount(string Sid, string Name, string StartupFolder);
