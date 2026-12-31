using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Frees memory the way a person would expect a "boost" to, without closing anything: each
/// process <see cref="MemoryRules"/> allows is asked to give back the memory it is not using
/// right now, then available memory is read again after a short wait. What it reports is
/// that difference, measured, never an estimate.
///
/// It also lists the apps worth closing for more, and closes or ends them on request.
/// </summary>
public sealed class MemoryBooster
{
    #region Static Fields
    /// <summary>
    /// How long Windows is given to move trimmed pages to its free lists before available
    /// memory is read again.
    /// </summary>
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);
    #endregion

    #region Fields
    private readonly IMemorySystem system;
    private readonly IAppCloser appCloser;
    private readonly IGamingCatalogSource catalogSource;
    private readonly ISecurityProductSource securityProducts;
    private readonly TimeProvider timeProvider;
    #endregion

    public MemoryBooster(IMemorySystem system, IAppCloser appCloser, IGamingCatalogSource catalogSource, ISecurityProductSource securityProducts, TimeProvider timeProvider)
    {
        this.system = system;
        this.appCloser = appCloser;
        this.catalogSource = catalogSource;
        this.securityProducts = securityProducts;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public MemoryStatus ReadStatus()
    {
        return system.ReadStatus();
    }

    public async Task<MemoryFreeResult> FreeUpAsync(CancellationToken cancellationToken)
    {
        MemoryStatus before = system.ReadStatus();
        MemoryProtection protection = Protection();
        int trimmed = 0;

        foreach (ProcessMemory process in system.ListProcesses())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (MemoryRules.CanTrim(process, protection) && system.Trim(process.ProcessId, process.StartTime))
                trimmed++;
        }

        await Task.Delay(SettleTime, timeProvider, cancellationToken);
        return new MemoryFreeResult { Before = before, After = system.ReadStatus(), TrimmedCount = trimmed };
    }

    public IReadOnlyList<MemoryApp> Suggest()
    {
        return MemoryRules.Suggest(system.ListProcesses(), Protection());
    }

    /// <summary>
    /// Asks each of the app's windows to close, as its close button does, so the app can
    /// ask to save first. Returns how many processes were asked.
    /// </summary>
    public int Close(MemoryApp app)
    {
        return app.Processes.Count(process => appCloser.AskToClose(process.ProcessId));
    }

    /// <summary>
    /// Ends every process of an app that has no window. Returns how many were ended.
    /// </summary>
    public int End(MemoryApp app)
    {
        return app.Processes.Count(process => system.Terminate(process.ProcessId, process.StartTime));
    }
    #endregion

    #region Private Methods
    private MemoryProtection Protection()
    {
        return new MemoryProtection
        {
            OwnProcessId = system.CurrentProcessId,
            SessionId = system.CurrentSessionId,
            ForegroundProcessId = system.ForegroundProcessId(),
            WindowsFolder = system.WindowsFolder,
            Catalog = catalogSource.Load(),
            AntivirusFolders = securityProducts.GetProductFolders()
        };
    }
    #endregion
}
