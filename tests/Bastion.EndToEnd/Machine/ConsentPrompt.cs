using System.Diagnostics;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Raises a real administrator prompt, which dims the screen and moves Windows to the secure
/// desktop, and takes it away again without answering it. The runner itself runs elevated and
/// would never be asked, so the request comes from a one-off task that runs with the user's
/// standard rights in the signed-in session. The prompt is ended by stopping the program that
/// shows it, consent.exe; nothing is ever approved.
/// </summary>
public static class ConsentPrompt
{
    #region Constants
    private const string TaskName = @"\BastionE2E\Consent";
    private const string ConsentProcess = "consent";
    #endregion

    #region Static Methods
    /// <summary>
    /// Asks for elevation from standard rights. Returns at once; the prompt follows within a
    /// few seconds when Windows is set to ask.
    /// </summary>
    public static void Raise(string workFolder)
    {
        Directory.CreateDirectory(workFolder);
        string script = Path.Join(workFolder, "consent.ps1");
        File.WriteAllText(script, "try { Start-Process -FilePath \"$env:SystemRoot\\System32\\cmd.exe\" -ArgumentList '/c','exit' -Verb RunAs -Wait } catch { }\r\n");
        string command = $"\"{Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe")}\" -NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{script}\"";
        string schtasks = Path.Join(Environment.SystemDirectory, "schtasks.exe");
        Shell.Run(schtasks, "/Create", "/TN", TaskName, "/TR", command, "/SC", "ONCE", "/ST", "00:00", "/RL", "LIMITED", "/IT", "/F");
        Shell.Run(schtasks, "/Run", "/TN", TaskName);
    }

    public static bool IsShown()
    {
        return Process.GetProcessesByName(ConsentProcess).Length > 0;
    }

    /// <summary>
    /// Ends the prompt without an answer and removes the task. True when no prompt is left.
    /// </summary>
    public static bool Dismiss()
    {
        foreach (Process prompt in Process.GetProcessesByName(ConsentProcess))
        {
            using (prompt)
            {
                try
                {
                    prompt.Kill();
                }
                catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // Refused or already gone; the caller asks the host when one is left.
                }
            }
        }

        Shell.Run(Path.Join(Environment.SystemDirectory, "schtasks.exe"), "/Delete", "/TN", TaskName, "/F");
        return !IsShown();
    }
    #endregion
}
