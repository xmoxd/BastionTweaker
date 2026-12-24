namespace Bastion.Core.Services;

/// <summary>
/// The StartupApproved values Task Manager writes to turn Run keys and Startup folder
/// items off and on. A value is twelve bytes: a state, three zero bytes, then the time
/// it was turned off as a FILETIME. An even first byte, or no value, means on; an odd
/// one means off. Turning off writes 03 and the time; turning on writes 02 and zeros.
/// </summary>
public static class StartupApproval
{
    #region Constants
    private const int ValueLength = 12;
    private const int TimeOffset = 4;
    private const byte EnabledState = 0x02;
    private const byte DisabledState = 0x03;
    #endregion

    #region Static Fields
    // Read-only fields rather than constants, so the key paths stay in this assembly
    // instead of being copied into every assembly that uses them.
    public static readonly string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    public static readonly string Run32Key = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32";
    public static readonly string StartupFolderKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
    #endregion

    #region Static Methods
    public static bool IsEnabled(byte[]? value)
    {
        return value == null || value.Length == 0 || (value[0] & 1) == 0;
    }

    public static byte[] Create(bool enabled, DateTimeOffset now)
    {
        byte[] value = new byte[ValueLength];
        value[0] = enabled ? EnabledState : DisabledState;

        if (!enabled)
            BitConverter.TryWriteBytes(value.AsSpan(TimeOffset), now.ToFileTime());

        return value;
    }
    #endregion
}
