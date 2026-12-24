namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Opens a file the way a person does by double-clicking it, with their standard rights in
/// the signed-in session, rather than with the runner's administrator rights: a one-off
/// scheduled task that runs at the limited level starts it through the shell. Windows then
/// shows what it shows a person, such as SmartScreen and the administrator prompt.
/// </summary>
public static class StandardRights
{
    #region Constants
    private const string TaskName = @"\BastionE2E\Open";
    #endregion

    #region Static Methods
    public static void Open(string workFolder, string path)
    {
        Directory.CreateDirectory(workFolder);
        string script = Path.Join(workFolder, "open.ps1");
        File.WriteAllText(script, $"try {{ Start-Process -FilePath '{path.Replace("'", "''", StringComparison.Ordinal)}' }} catch {{ }}\r\n");
        // Windows Terminal shows a console window even when it is asked to hide; a headless
        // console host shows none, so the only windows are those of the program opened.
        string command = $"\"{Path.Join(Environment.SystemDirectory, "conhost.exe")}\" --headless \"{Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")}\" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"";
        string schtasks = Path.Join(Environment.SystemDirectory, "schtasks.exe");
        Shell.Run(schtasks, "/Create", "/TN", TaskName, "/TR", command, "/SC", "ONCE", "/ST", "00:00", "/RL", "LIMITED", "/IT", "/F");
        Shell.Run(schtasks, "/Run", "/TN", TaskName);
        Thread.Sleep(TimeSpan.FromSeconds(2));
        Shell.Run(schtasks, "/Delete", "/TN", TaskName, "/F");
    }
    #endregion
}
