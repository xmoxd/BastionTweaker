namespace Bastion.Core.Models;

/// <summary>
/// The user's own and the all-users Startup folders.
/// </summary>
public sealed record StartupFolderPaths(string CurrentUser, string AllUsers);
