using System.Runtime.InteropServices;
using StorageFile = global::Windows.Storage.StorageFile;
using StorageItemThumbnail = global::Windows.Storage.FileProperties.StorageItemThumbnail;
using ThumbnailMode = global::Windows.Storage.FileProperties.ThumbnailMode;
using ThumbnailOptions = global::Windows.Storage.FileProperties.ThumbnailOptions;

namespace Bastion.Windows.Apps;

/// <summary>
/// Reads a program's icon, as File Explorer shows it, into memory. The shell answers from
/// another process, and a window's thread that waits for it keeps handling messages: WinUI
/// treats a message that arrives in the middle of its own work as fatal and ends the app.
/// So the shell is only ever asked from a pool thread, never from the caller's thread, and
/// the caller gets plain bytes it can turn into a picture without asking anyone else.
/// </summary>
public sealed class ProgramIconReader
{
    #region Fields
    private readonly Func<string, uint, CancellationToken, Task<byte[]?>> read;
    #endregion

    public ProgramIconReader() : this(ReadFromShellAsync)
    {
    }

    /// <summary>
    /// For tests: reads with the given function, still away from the caller's thread.
    /// </summary>
    public ProgramIconReader(Func<string, uint, CancellationToken, Task<byte[]?>> read)
    {
        this.read = read;
    }

    #region Public Methods
    /// <summary>
    /// The icon's image data at the given size, or null when the program is missing, the
    /// shell has no icon for it yet, or it cannot be read.
    /// </summary>
    public Task<byte[]?> ReadAsync(string path, uint size, CancellationToken cancellationToken)
    {
        return Task.Run(() => read(path, size, cancellationToken), cancellationToken);
    }
    #endregion

    #region Static Methods
    private static async Task<byte[]?> ReadFromShellAsync(string path, uint size, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        try
        {
            StorageFile file = await StorageFile.GetFileFromPathAsync(path);
            cancellationToken.ThrowIfCancellationRequested();
            using StorageItemThumbnail? thumbnail = await file.GetThumbnailAsync(ThumbnailMode.SingleItem, size, ThumbnailOptions.UseCurrentScale);

            if (thumbnail == null || thumbnail.Size == 0)
                return null;

            cancellationToken.ThrowIfCancellationRequested();
            using Stream source = thumbnail.AsStreamForRead();
            using MemoryStream copy = new MemoryStream();
            await source.CopyToAsync(copy, cancellationToken);
            return copy.Length == 0 ? null : copy.ToArray();
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException || exception is IOException || exception is COMException || exception is ArgumentException)
        {
            return null;
        }
    }
    #endregion
}
