using System.Management;
using System.Runtime.InteropServices;
using Bastion.Core.Interfaces;

namespace Bastion.Windows.Apps;

/// <summary>
/// Makes a System Restore point through WMI's SystemRestore class, marked as an app
/// removal. Windows makes at most one restore point a day unless told otherwise, and none
/// when System Protection is off; both are reported as a failure.
/// </summary>
public sealed class SystemRestorePoints : IRestorePointCreator
{
    #region Constants
    private const string Scope = @"\\.\root\default";
    private const string ClassName = "SystemRestore";
    private const string MethodName = "CreateRestorePoint";
    private const int ApplicationUninstall = 1;
    private const int BeginSystemChange = 100;
    private const uint Success = 0;
    #endregion

    #region Interface Implementations
    public Task CreateAsync(string description, CancellationToken cancellationToken)
    {
        return Task.Run(() => Create(description), cancellationToken);
    }
    #endregion

    #region Static Methods
    private static void Create(string description)
    {
        try
        {
            using ManagementClass restore = new ManagementClass(new ManagementScope(Scope), new ManagementPath(ClassName), null);
            object? result = restore.InvokeMethod(MethodName, [description, ApplicationUninstall, BeginSystemChange]);

            if (result is not uint code || code != Success)
                throw new InvalidOperationException($"System Restore answered {result}.");
        }
        catch (Exception exception) when (exception is ManagementException or COMException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(exception.Message, exception);
        }
    }
    #endregion
}
