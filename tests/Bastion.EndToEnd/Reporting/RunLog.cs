using System.Globalization;

namespace Bastion.EndToEnd.Reporting;

/// <summary>
/// The runner's log: one timestamped line per action and check, appended as it happens,
/// so a cut-off run still shows how far it got. It never holds a password.
/// </summary>
public sealed class RunLog
{
    #region Fields
    private readonly string path;
    private readonly Lock gate = new Lock();
    #endregion

    public RunLog(string path)
    {
        this.path = path;
    }

    #region Public Methods
    public void Write(string message)
    {
        string line = $"{DateTime.Now.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)}  {Redaction.Apply(message)}{Environment.NewLine}";

        lock (gate)
        {
            File.AppendAllText(path, line);
        }
    }
    #endregion
}
