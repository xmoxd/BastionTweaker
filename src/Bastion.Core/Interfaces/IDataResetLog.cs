using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The data files this run of Bastion could not read and set aside. Only the app sets
/// files aside and tells the user; the background program and the agent refuse a file
/// they cannot read instead, so nothing writes over it before the app has kept it.
/// </summary>
public interface IDataResetLog
{
    /// <summary>
    /// True in the app: an unreadable file is renamed and its part starts from defaults.
    /// False elsewhere: an unreadable file stops only the work that needed it.
    /// </summary>
    public bool MaySetAside { get; }

    public IReadOnlyList<DataReset> Resets { get; }

    /// <summary>
    /// Raised on the thread that set the file aside.
    /// </summary>
    public event EventHandler? Changed;

    public void Report(DataReset reset);
}
