using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Microsoft.Win32;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Power;

namespace Bastion.Windows.Tweaks;

/// <summary>
/// The hibernation file type, read from the Power key (HiberFileType 1 is reduced, 2 is
/// full) and changed with powercfg /h /type, the way Windows documents it.
/// </summary>
public sealed unsafe class WindowsPowerSettings : IPowerSettings
{
    #region Constants
    private const string PowerKeyPath = @"SYSTEM\CurrentControlSet\Control\Power";
    private const int ReducedFileType = 1;
    private const int FullFileType = 2;
    private const string Reduced = "reduced";
    private const string Full = "full";
    #endregion

    #region Static Fields
    private static readonly TimeSpan powercfgTimeout = TimeSpan.FromSeconds(30);
    #endregion

    #region Fields
    private readonly IProcessRunner processRunner;
    private readonly ISystemFileSettings systemFiles;
    #endregion

    public WindowsPowerSettings(IProcessRunner processRunner, ISystemFileSettings systemFiles)
    {
        this.processRunner = processRunner;
        this.systemFiles = systemFiles;
    }

    #region Public Methods
    public bool IsHibernationEnabled()
    {
        return systemFiles.GetHibernationSettings().HibernationEnabled;
    }

    /// <summary>
    /// SystemPowerCapabilities from the power manager: S4 support and a hibernation file.
    /// A machine that cannot answer is treated as unable, so the tweak is not offered.
    /// </summary>
    public bool IsHibernationAvailable()
    {
        SYSTEM_POWER_CAPABILITIES capabilities = default;
        NTSTATUS status = PInvoke.CallNtPowerInformation(POWER_INFORMATION_LEVEL.SystemPowerCapabilities, null, 0, &capabilities, (uint)sizeof(SYSTEM_POWER_CAPABILITIES));

        return status.SeverityCode == NTSTATUS.Severity.Success && capabilities.SystemS4 && capabilities.HiberFilePresent;
    }

    public string? ReadHibernationFileType()
    {
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using RegistryKey? key = baseKey.OpenSubKey(PowerKeyPath);

        return key?.GetValue("HiberFileType") switch
        {
            ReducedFileType => Reduced,
            FullFileType => Full,
            _ => Full
        };
    }

    public void SetHibernationFileType(string type)
    {
        if (!string.Equals(type, Reduced, StringComparison.Ordinal) && !string.Equals(type, Full, StringComparison.Ordinal))
            throw new ArgumentException($"'{type}' is not a hibernation file type.", nameof(type));

        string powercfg = Path.Join(Environment.SystemDirectory, "powercfg.exe");
        ProcessResult result = processRunner.RunAsync(powercfg, ["/h", "/type", type], new Dictionary<string, string>(), null, powercfgTimeout, CancellationToken.None).GetAwaiter().GetResult();

        if (result.ExitCode != 0)
            throw new InvalidOperationException($"powercfg could not set the hibernation file type: {result.ErrorOutput.Trim()}");
    }
    #endregion
}
