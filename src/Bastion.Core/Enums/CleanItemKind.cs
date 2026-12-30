namespace Bastion.Core.Enums;

/// <summary>
/// What a clean plan item is, which decides the rules applied when it is deleted.
/// </summary>
public enum CleanItemKind
{
    /// <summary>
    /// A bin or obj folder. It is deleted only while a project file still sits beside it.
    /// </summary>
    BuildOutputFolder,

    /// <summary>
    /// An entry directly inside the NuGet HTTP cache.
    /// </summary>
    CacheEntry,

    /// <summary>
    /// An entry directly inside a temporary folder: the current user's, Windows\Temp or
    /// another account's. Anything in it written or created in the last 24 hours is left
    /// alone.
    /// </summary>
    TemporaryEntry,

    /// <summary>
    /// Windows' own standard component cleanup of the component store, run by DISM. It is
    /// never the reset-base cleanup, takes several minutes, cannot be stopped once started
    /// and always runs after every other item.
    /// </summary>
    ComponentStoreCleanup,

    /// <summary>
    /// One version folder of a package in the NuGet global packages folder, such as
    /// packages\newtonsoft.json\13.0.1. A review item: it is cleaned only in Full mode, when
    /// unused and old, or when ticked by hand in Custom mode.
    /// </summary>
    PackageVersion,

    /// <summary>
    /// A bin or obj folder beside a project file that has no restore evidence, so Bastion
    /// cannot confirm it is build output. A review item that is only ever cleaned when ticked
    /// by hand in Custom mode, and only while git says nothing in it is tracked.
    /// </summary>
    UnverifiedBuildOutput,

    /// <summary>
    /// One of Windows' own Disk Cleanup handlers, Update Cleanup or Delivery Optimization
    /// Files, run by Windows. Bastion never deletes the files itself. It runs after every
    /// deletion, before the component store's cleanup.
    /// </summary>
    WindowsCleanupHandler,

    /// <summary>
    /// An entry directly inside an error report or crash dump folder, or a thumbcache_*.db
    /// file of the thumbnail cache. Windows makes these again when it needs them.
    /// </summary>
    DisposableEntry,

    /// <summary>
    /// Emptying the Recycle Bin. A review item that is only ever cleaned when ticked by hand
    /// in Custom mode.
    /// </summary>
    RecycleBinContents,

    /// <summary>
    /// One cache folder of a browser profile, such as Default\Cache. A review item that is
    /// only ever cleaned when ticked by hand in Custom mode, and only while that browser is
    /// closed.
    /// </summary>
    BrowserCacheFolder
}
