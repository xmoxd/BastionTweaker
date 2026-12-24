using System.Runtime.InteropServices;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Windows.Graphics;

/// <summary>
/// Reads the Nvidia driver's global settings through its own library, nvapi64.dll, without
/// changing any of them.
///
/// The library is loaded only by its full path inside the Windows system folder, never by
/// name through the search path, and only after Windows verifies its signature and the
/// signer is NVIDIA Corporation. If either check fails, or the driver refuses, nothing is
/// loaded or nothing is read, and the card is shown without its global settings.
/// </summary>
public sealed unsafe class NvidiaDriverSettings
{
    #region Constants
    public const string LibraryFileName = "nvapi64.dll";
    public const string NvidiaPublisher = "NVIDIA Corporation";
    private const string QueryInterfaceExport = "nvapi_QueryInterface";
    private const uint InitializeId = 0x0150E828;
    private const uint UnloadId = 0xD22BDD7E;
    private const uint CreateSessionId = 0x0694D52E;
    private const uint DestroySessionId = 0xDAD9CFF8;
    private const uint LoadSettingsId = 0x375DBD6B;
    private const uint GetCurrentGlobalProfileId = 0x617BFF9F;
    private const uint GetSettingId = 0x73BF8338;
    private const int Ok = 0;
    private const int SettingSize = 0x3020;
    private const uint SettingVersion = SettingSize | (1u << 16);
    private const int CurrentValueOffset = 8220;
    public const uint VerticalSyncSetting = 0x00A879CF;
    public const uint PreRenderLimitSetting = 0x007BA09E;
    public const uint LowLatencyStateSetting = 0x0005F543;
    public const uint PowerStateSetting = 0x1057EB71;
    public const uint FrameRateLimitSetting = 0x10835002;
    public const uint VariableRefreshModeSetting = 0x1194F158;
    #endregion

    #region Fields
    private readonly string systemFolder;
    private readonly Func<string, string?> verifiedPublisher;
    private readonly Func<string, nint> loadLibrary;
    #endregion

    public NvidiaDriverSettings(string systemFolder, Func<string, string?> verifiedPublisher, Func<string, nint> loadLibrary)
    {
        this.systemFolder = systemFolder;
        this.verifiedPublisher = verifiedPublisher;
        this.loadLibrary = loadLibrary;
    }

    #region Public Methods
    /// <summary>
    /// The full path the library may be loaded from, or null when it is missing or not
    /// signed by Nvidia. Nothing is loaded here.
    /// </summary>
    public string? FindTrustedLibrary()
    {
        if (!Path.IsPathFullyQualified(systemFolder))
            return null;

        string path = Path.Join(systemFolder, LibraryFileName);
        if (!File.Exists(path))
            return null;

        string? publisher = verifiedPublisher(path);
        return string.Equals(publisher, NvidiaPublisher, StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    /// <summary>
    /// The global settings, or null when they could not be read.
    /// </summary>
    public NvidiaGlobalSettings? Read()
    {
        string? path = FindTrustedLibrary();
        if (path == null)
            return null;

        nint library;
        try
        {
            library = loadLibrary(path);
        }
        catch (Exception exception) when (exception is DllNotFoundException or BadImageFormatException)
        {
            return null;
        }

        if (library == 0)
            return null;

        try
        {
            return ReadFrom(library);
        }
        finally
        {
            NativeLibrary.Free(library);
        }
    }
    #endregion

    #region Private Methods
    private static NvidiaGlobalSettings? ReadFrom(nint library)
    {
        if (!NativeLibrary.TryGetExport(library, QueryInterfaceExport, out nint queryInterfaceAddress))
            return null;

        delegate* unmanaged[Cdecl]<uint, nint> queryInterface = (delegate* unmanaged[Cdecl]<uint, nint>)queryInterfaceAddress;
        delegate* unmanaged[Cdecl]<int> initialize = (delegate* unmanaged[Cdecl]<int>)queryInterface(InitializeId);
        delegate* unmanaged[Cdecl]<int> unload = (delegate* unmanaged[Cdecl]<int>)queryInterface(UnloadId);
        delegate* unmanaged[Cdecl]<nint*, int> createSession = (delegate* unmanaged[Cdecl]<nint*, int>)queryInterface(CreateSessionId);
        delegate* unmanaged[Cdecl]<nint, int> destroySession = (delegate* unmanaged[Cdecl]<nint, int>)queryInterface(DestroySessionId);
        delegate* unmanaged[Cdecl]<nint, int> loadSettings = (delegate* unmanaged[Cdecl]<nint, int>)queryInterface(LoadSettingsId);
        delegate* unmanaged[Cdecl]<nint, nint*, int> globalProfile = (delegate* unmanaged[Cdecl]<nint, nint*, int>)queryInterface(GetCurrentGlobalProfileId);
        delegate* unmanaged[Cdecl]<nint, nint, uint, byte*, int> getSetting = (delegate* unmanaged[Cdecl]<nint, nint, uint, byte*, int>)queryInterface(GetSettingId);

        if (initialize == null || unload == null || createSession == null || destroySession == null || loadSettings == null || globalProfile == null || getSetting == null)
            return null;

        if (initialize() != Ok)
            return null;

        nint session = 0;
        try
        {
            if (createSession(&session) != Ok)
                return null;
            if (loadSettings(session) != Ok)
                return null;

            nint profile = 0;
            if (globalProfile(session, &profile) != Ok)
                return null;

            Dictionary<uint, uint?> raw = new Dictionary<uint, uint?>();
            byte[] buffer = new byte[SettingSize];
            foreach (uint id in new[] { VerticalSyncSetting, PreRenderLimitSetting, LowLatencyStateSetting, PowerStateSetting, FrameRateLimitSetting, VariableRefreshModeSetting })
            {
                Array.Clear(buffer);
                fixed (byte* setting = buffer)
                {
                    *(uint*)setting = SettingVersion;
                    // A setting the global profile does not set is not found: the default applies.
                    raw[id] = getSetting(session, profile, id, setting) == Ok ? *(uint*)(setting + CurrentValueOffset) : null;
                }
            }

            return Map(raw);
        }
        finally
        {
            if (session != 0)
                destroySession(session);
            unload();
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The driver's read-only defaults: Nvidia's system folder library, verified with
    /// Windows' own signature check, loaded by its full path.
    /// </summary>
    public static NvidiaDriverSettings CreateDefault(Func<string, string?> verifiedPublisher)
    {
        return new NvidiaDriverSettings(Environment.SystemDirectory, verifiedPublisher, path => NativeLibrary.Load(path));
    }

    /// <summary>
    /// Turns the driver's raw values into settings; a missing value is the driver default.
    /// </summary>
    public static NvidiaGlobalSettings Map(IReadOnlyDictionary<uint, uint?> raw)
    {
        uint? vsync = raw.GetValueOrDefault(VerticalSyncSetting);
        uint? lowLatency = raw.GetValueOrDefault(LowLatencyStateSetting);
        uint? preRender = raw.GetValueOrDefault(PreRenderLimitSetting);
        uint? power = raw.GetValueOrDefault(PowerStateSetting);
        uint? limit = raw.GetValueOrDefault(FrameRateLimitSetting);
        uint? variable = raw.GetValueOrDefault(VariableRefreshModeSetting);

        return new NvidiaGlobalSettings
        {
            VerticalSync = vsync switch
            {
                null or 0x60925292 => VerticalSyncMode.ApplicationSetting,
                0x08416747 => VerticalSyncMode.Off,
                0x47814940 => VerticalSyncMode.On,
                0x18888888 => VerticalSyncMode.Fast,
                _ => VerticalSyncMode.Other
            },
            LowLatency = lowLatency switch
            {
                1 => LowLatencyMode.On,
                2 => LowLatencyMode.Ultra,
                null when preRender == 1 => LowLatencyMode.On,
                _ => LowLatencyMode.Off
            },
            PowerManagement = power switch
            {
                null or 5 => PowerManagementMode.Normal,
                0 => PowerManagementMode.Adaptive,
                1 => PowerManagementMode.PreferMaximumPerformance,
                _ => PowerManagementMode.Other
            },
            MaxFrameRate = limit is > 0 and < 1000 ? (int)limit.Value : 0,
            GSync = variable == null ? null : variable.Value != 0
        };
    }
    #endregion
}
