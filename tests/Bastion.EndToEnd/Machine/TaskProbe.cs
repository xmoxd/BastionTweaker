namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Creates, reads and removes scheduled tasks with schtasks.exe.
/// </summary>
public static class TaskProbe
{
    #region Constants
    private const string Tool = "schtasks.exe";
    #endregion

    #region Static Methods
    public static bool Exists(string taskPath)
    {
        return Shell.Run(Tool, "/Query", "/TN", taskPath).ExitCode == 0;
    }

    /// <summary>
    /// Ready, Running or Disabled, as schtasks reports it.
    /// </summary>
    public static string Status(string taskPath)
    {
        string output = Shell.Require(Tool, "/Query", "/TN", taskPath, "/FO", "CSV", "/NH");
        string line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).First();
        string[] fields = line.Split("\",\"", StringSplitOptions.None);
        return fields[^1].Trim('"');
    }

    public static bool IsEnabled(string taskPath)
    {
        return !string.Equals(Status(taskPath), "Disabled", StringComparison.OrdinalIgnoreCase);
    }

    public static string Xml(string taskPath)
    {
        return Shell.Require(Tool, "/Query", "/TN", taskPath, "/XML");
    }

    public static void CreateFromXml(string taskPath, string xmlPath)
    {
        Shell.Require(Tool, "/Create", "/TN", taskPath, "/XML", xmlPath, "/F");
    }

    public static void Run(string taskPath)
    {
        Shell.Require(Tool, "/Run", "/TN", taskPath);
    }

    public static void Remove(string taskPath)
    {
        if (Exists(taskPath))
            Shell.Run(Tool, "/Delete", "/TN", taskPath, "/F");
    }
    #endregion
}
