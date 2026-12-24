using System.Runtime.InteropServices;
using Bastion.Windows.Apps;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace Bastion.App.Services;

/// <summary>
/// Loads a program's own icon, as File Explorer shows it, for the Startup rows. Icons are
/// kept per path; a program that is missing or unreadable has none, and the row shows
/// the generic app glyph instead.
/// </summary>
public sealed class ExecutableIconLoader
{
    #region Constants
    private const uint IconSize = 32;
    private const int MaxAttempts = 3;
    private const int RetryDelayMilliseconds = 300;
    #endregion

    #region Fields
    private readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>(StringComparer.OrdinalIgnoreCase);
    private readonly ProgramIconReader reader;
    #endregion

    public ExecutableIconLoader(ProgramIconReader reader)
    {
        this.reader = reader;
    }

    #region Public Methods
    /// <summary>
    /// Must be called on the UI thread, which owns the images; the shell itself is never
    /// asked from it (see <see cref="ProgramIconReader"/>). The shell refuses the first
    /// requests while its thumbnail cache is still starting, so a failed load is tried again
    /// a few times before the row keeps the generic glyph. Cancelled when the row leaves the
    /// screen or shows another item, before each step and before an image is made.
    /// </summary>
    public async Task<ImageSource?> LoadAsync(string? path, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        if (icons.TryGetValue(path, out ImageSource? cached))
            return cached;

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ImageSource? icon = await TryLoadAsync(path, cancellationToken);

            if (icon != null)
            {
                icons[path] = icon;
                return icon;
            }

            if (attempt < MaxAttempts)
                await Task.Delay(RetryDelayMilliseconds, cancellationToken);
        }

        return null;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// The shell is asked from a pool thread by the reader; only the picture is made here,
    /// on the UI thread, from bytes already in memory.
    /// </summary>
    private async Task<ImageSource?> TryLoadAsync(string path, CancellationToken cancellationToken)
    {
        byte[]? bytes = await reader.ReadAsync(path, IconSize, cancellationToken);

        if (bytes == null)
            return null;

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            using MemoryStream memory = new MemoryStream(bytes, false);
            using IRandomAccessStream stream = memory.AsRandomAccessStream();
            BitmapImage image = new BitmapImage();
            await image.SetSourceAsync(stream);
            return image;
        }
        catch (Exception exception) when (exception is COMException || exception is ArgumentException)
        {
            return null;
        }
    }
    #endregion
}
