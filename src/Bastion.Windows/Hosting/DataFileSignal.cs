namespace Bastion.Windows.Hosting;

/// <summary>
/// Raises <see cref="Changed"/> when one file in a folder is written, replaced or deleted.
/// Event-driven: Windows reports the change, nothing is polled.
/// </summary>
public sealed class DataFileSignal : IDisposable
{
    #region Fields
    private readonly FileSystemWatcher watcher;
    private readonly string fileName;
    #endregion

    #region Events
    public event EventHandler? Changed;
    #endregion

    public DataFileSignal(string folder, string fileName)
    {
        this.fileName = fileName;
        Directory.CreateDirectory(folder);
        watcher = new FileSystemWatcher(folder)
        {
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
            IncludeSubdirectories = false
        };
        watcher.Changed += OnFileEvent;
        watcher.Created += OnFileEvent;
        watcher.Deleted += OnFileEvent;
        watcher.Renamed += OnRenamed;
        watcher.Error += OnError;
        watcher.EnableRaisingEvents = true;
    }

    #region Public Methods
    public void Dispose()
    {
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
    }
    #endregion

    #region Private Methods
    private bool IsWatchedFile(string? name)
    {
        return string.Equals(name, fileName, StringComparison.OrdinalIgnoreCase);
    }
    #endregion

    #region Event Handlers
    private void OnFileEvent(object sender, FileSystemEventArgs e)
    {
        if (IsWatchedFile(e.Name))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnRenamed(object sender, RenamedEventArgs e)
    {
        if (IsWatchedFile(e.Name) || IsWatchedFile(e.OldName))
            Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnError(object sender, ErrorEventArgs e)
    {
        // The buffer overflowed, so changes may have been missed: let the reader look again.
        Changed?.Invoke(this, EventArgs.Empty);
    }
    #endregion
}
