namespace Bastion.Core.Services;

/// <summary>
/// Finds the program in a startup command line, the way Windows reads one: a quoted path
/// is taken whole; otherwise the shortest prefix ending in .exe, .com, .bat or .cmd, so
/// an unquoted path with spaces still resolves. Environment variables are expanded.
/// </summary>
public static class StartupCommandLine
{
    #region Static Fields
    private static readonly string[] programExtensions = [".exe", ".com", ".bat", ".cmd"];
    #endregion

    #region Static Methods
    public static string? GetExecutablePath(string command)
    {
        string expanded = Environment.ExpandEnvironmentVariables(command).Trim();

        if (expanded.Length == 0)
            return null;

        if (expanded[0] == '"')
        {
            int closing = expanded.IndexOf('"', 1);
            string quoted = closing > 0 ? expanded[1..closing] : expanded[1..];
            return quoted.Length > 0 ? quoted : null;
        }

        int best = -1;

        foreach (string extension in programExtensions)
        {
            int index = expanded.IndexOf(extension, StringComparison.OrdinalIgnoreCase);

            while (index >= 0)
            {
                int end = index + extension.Length;

                if (end == expanded.Length || char.IsWhiteSpace(expanded[end]))
                {
                    if (best < 0 || end < best)
                        best = end;

                    break;
                }

                index = expanded.IndexOf(extension, end, StringComparison.OrdinalIgnoreCase);
            }
        }

        if (best > 0)
            return expanded[..best];

        int space = expanded.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 ? expanded[..space] : expanded;
    }

    /// <summary>
    /// Everything after the program in the command line, with environment variables
    /// expanded; empty when there is nothing after it.
    /// </summary>
    public static string GetArguments(string command)
    {
        string expanded = Environment.ExpandEnvironmentVariables(command).Trim();
        string? path = GetExecutablePath(command);

        if (path == null)
            return string.Empty;

        int start = expanded[0] == '"' ? path.Length + 2 : path.Length;
        return start >= expanded.Length ? string.Empty : expanded[start..].Trim();
    }
    #endregion
}
