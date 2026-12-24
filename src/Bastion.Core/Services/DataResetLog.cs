using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

public sealed class DataResetLog : IDataResetLog
{
    #region Fields
    private readonly Lock gate = new Lock();
    private readonly List<DataReset> resets = [];
    #endregion

    #region Properties
    public bool MaySetAside { get; }

    public IReadOnlyList<DataReset> Resets
    {
        get
        {
            lock (gate)
            {
                return [.. resets];
            }
        }
    }
    #endregion

    #region Events
    public event EventHandler? Changed;
    #endregion

    public DataResetLog(bool maySetAside)
    {
        MaySetAside = maySetAside;
    }

    #region Public Methods
    public void Report(DataReset reset)
    {
        lock (gate)
        {
            resets.Add(reset);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion
}
