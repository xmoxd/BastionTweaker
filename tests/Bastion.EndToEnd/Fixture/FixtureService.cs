using System.ServiceProcess;

namespace Bastion.EndToEnd.Fixture;

/// <summary>
/// A test service that does nothing but run, optionally holding a file open, so Bastion's
/// Services and Locked files pages work on a real service.
/// </summary>
public sealed class FixtureService : ServiceBase
{
    #region Fields
    private readonly string? holdPath;
    private FileStream? held;
    #endregion

    public FixtureService(string name, string? holdPath)
    {
        ServiceName = name;
        CanStop = true;
        this.holdPath = holdPath;
    }

    #region Override Methods
    protected override void OnStart(string[] args)
    {
        if (holdPath != null)
            held = new FileStream(holdPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    protected override void OnStop()
    {
        held?.Dispose();
        held = null;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            held?.Dispose();

        base.Dispose(disposing);
    }
    #endregion
}
