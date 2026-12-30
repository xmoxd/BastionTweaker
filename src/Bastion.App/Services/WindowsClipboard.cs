using System.Runtime.InteropServices;
using Bastion.Presentation.Interfaces;
using Bastion.Vault.Interfaces;
using Bastion.Windows.Secrets;
using Microsoft.UI.Dispatching;
using Windows.ApplicationModel.DataTransfer;

namespace Bastion.App.Services;

/// <summary>
/// The Windows clipboard for copied secrets. A copy is kept out of clipboard history and
/// the cloud clipboard. The clipboard belongs to the UI thread, so a clear that comes from
/// the timer is passed to it.
/// </summary>
public sealed class WindowsClipboard : IClipboardAccess, ITextClipboard
{
    #region Fields
    private DispatcherQueue? dispatcher;
    #endregion

    #region Public Methods
    /// <summary>
    /// Remembers the UI thread. Called once the window exists.
    /// </summary>
    public void Attach(DispatcherQueue uiQueue)
    {
        dispatcher = uiQueue;
    }

    public void SetSecret(string text)
    {
        DataPackage package = new DataPackage();
        package.SetText(text);
        ClipboardContentOptions options = new ClipboardContentOptions
        {
            IsAllowedInHistory = false,
            IsRoamable = false
        };
        Clipboard.SetContentWithOptions(package, options);
    }

    /// <summary>
    /// Ordinary text, such as crash details for a report: kept in clipboard history like
    /// anything else a person copies.
    /// </summary>
    public void SetText(string text)
    {
        DataPackage package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    public async Task<string?> GetTextAsync()
    {
        try
        {
            DataPackageView content = Clipboard.GetContent();

            if (!content.Contains(StandardDataFormats.Text))
                return null;

            return await content.GetTextAsync();
        }
        catch (COMException)
        {
            // Another program holds the clipboard.
            return null;
        }
    }

    public uint SequenceNumber()
    {
        return ClipboardSequence.Current();
    }

    public void Clear()
    {
        if (dispatcher == null || dispatcher.HasThreadAccess)
        {
            Clipboard.Clear();
            return;
        }

        uint expected = ClipboardSequence.Current();
        dispatcher.TryEnqueue(() =>
        {
            // Something else may have been copied while this waited for the UI thread.
            if (ClipboardSequence.Current() == expected)
                Clipboard.Clear();
        });
    }
    #endregion
}
