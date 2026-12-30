namespace Bastion.Core.Constants;

/// <summary>
/// Keys of the English explanations shown for storage findings. The text lives in the
/// app resources (Strings/en-US/Resources.resw) under the same names, and a test checks
/// that every key here has an entry there.
/// </summary>
public static class StorageExplanationKeys
{
    #region Constants
    public const string NuGetGlobalPackages = "Storage_NuGet_GlobalPackages";
    public const string NuGetHttpCache = "Storage_NuGet_HttpCache";
    public const string NuGetTemp = "Storage_NuGet_Temp";
    public const string NuGetPluginsCache = "Storage_NuGet_PluginsCache";
    public const string NuGetOther = "Storage_NuGet_Other";
    public const string BuildOutput = "Storage_Build_Output";
    public const string BuildOutputUnverified = "Storage_Build_OutputUnverified";
    public const string BuildOutputTracked = "Storage_Build_OutputTracked";
    public const string BuildOutputUnchecked = "Storage_Build_OutputUnchecked";
    public const string BuildOutputGitTimedOut = "Storage_Build_OutputGitTimedOut";
    public const string AndroidDevice = "Storage_Android_Device";
    public const string AndroidSystemImage = "Storage_Android_SystemImage";
    public const string DotNetSdk = "Storage_Kit_DotNetSdk";
    public const string DotNetPack = "Storage_Kit_DotNetPack";
    public const string WindowsKit = "Storage_Kit_WindowsKit";
    public const string UserTemp = "Storage_Temp_User";
    public const string WindowsTemp = "Storage_Temp_Windows";
    public const string OtherUserTemp = "Storage_Temp_OtherUser";
    public const string ComponentStore = "Storage_ComponentStore_Reclaimable";
    public const string PageFile = "Storage_System_PageFile";
    public const string HibernationFile = "Storage_System_HibernationFile";
    public const string VirtualDisk = "Storage_VirtualMachine_Disk";
    public const string VirtualCheckpoint = "Storage_VirtualMachine_Checkpoint";
    public const string GameInstall = "Storage_Game_Install";
    public const string ProtectedInstaller = "Storage_Protected_Installer";
    public const string ProtectedPackageCache = "Storage_Protected_PackageCache";
    public const string ProtectedComponentStore = "Storage_Protected_ComponentStore";
    public const string ProtectedOverlap = "Storage_Protected_Overlap";
    public const string WindowsUpdateLeftovers = "Storage_Update_Leftovers";
    public const string DeliveryOptimization = "Storage_Update_DeliveryOptimization";
    public const string ErrorReports = "Storage_ErrorReports_Reports";
    public const string CrashDumps = "Storage_ErrorReports_CrashDumps";
    public const string ThumbnailCache = "Storage_ThumbnailCache";
    public const string RecycleBin = "Storage_RecycleBin";
    public const string BrowserCache = "Storage_Browser_Cache";
    public const string BrowserCacheBrowserOpen = "Storage_Browser_CacheBrowserOpen";
    #endregion
}
