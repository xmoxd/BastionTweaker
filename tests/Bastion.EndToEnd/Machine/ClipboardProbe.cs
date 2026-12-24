using Microsoft.Win32;
using Windows.ApplicationModel.DataTransfer;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// The clipboard as another program sees it: its text, whether Windows was told to keep
/// the copy out of clipboard history and the cloud clipboard, and the history itself.
/// Windows Forms' clipboard needs a single-threaded apartment, so each call runs on one.
/// </summary>
public static class ClipboardProbe
{
    #region Constants
    private const string HistoryKey = @"Software\Microsoft\Clipboard";
    private const string HistoryValue = "EnableClipboardHistory";
    private const string NoHistoryFormat = "CanIncludeInClipboardHistory";
    private const string NoCloudFormat = "CanUploadToCloudClipboard";
    private const string NoMonitorFormat = "ExcludeClipboardContentFromMonitorProcessing";
    #endregion

    #region Static Methods
    public static string? Text()
    {
        return OnSta(() => System.Windows.Forms.Clipboard.ContainsText() ? System.Windows.Forms.Clipboard.GetText() : null);
    }

    public static void SetText(string text)
    {
        OnSta(() =>
        {
            // Windows Forms refuses empty text: an empty clipboard is a cleared one.
            if (text.Length == 0)
                System.Windows.Forms.Clipboard.Clear();
            else
                System.Windows.Forms.Clipboard.SetText(text);

            return true;
        });
    }

    /// <summary>
    /// True when the clipboard carries the formats that keep it out of clipboard history
    /// and the cloud clipboard (or the older one that hides it from clipboard monitors).
    /// </summary>
    public static bool IsKeptPrivate()
    {
        return OnSta(() =>
        {
            uint history = PersonalNativeMethods.RegisterClipboardFormatW(NoHistoryFormat);
            uint cloud = PersonalNativeMethods.RegisterClipboardFormatW(NoCloudFormat);
            uint monitor = PersonalNativeMethods.RegisterClipboardFormatW(NoMonitorFormat);
            return (PersonalNativeMethods.IsClipboardFormatAvailable(history) && PersonalNativeMethods.IsClipboardFormatAvailable(cloud)) || PersonalNativeMethods.IsClipboardFormatAvailable(monitor);
        });
    }

    /// <summary>
    /// Turns clipboard history on for the signed-in user, as a person would in Settings, so
    /// a copy that is not kept out of it would land there.
    /// </summary>
    public static void EnableHistory()
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(HistoryKey);
        key.SetValue(HistoryValue, 1, RegistryValueKind.DWord);
    }

    /// <summary>
    /// The texts in clipboard history, or null when Windows does not let this program read
    /// it (history off, or the call refused for a program that is not in the foreground).
    /// </summary>
    public static IReadOnlyList<string>? History()
    {
        try
        {
            if (!Clipboard.IsHistoryEnabled())
                return null;

            ClipboardHistoryItemsResult result = Clipboard.GetHistoryItemsAsync().AsTask().GetAwaiter().GetResult();

            if (result.Status != ClipboardHistoryItemsResultStatus.Success)
                return null;

            List<string> texts = [];

            foreach (ClipboardHistoryItem item in result.Items)
            {
                if (item.Content.Contains(StandardDataFormats.Text))
                    texts.Add(item.Content.GetTextAsync().AsTask().GetAwaiter().GetResult());
            }

            return texts;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static T OnSta<T>(Func<T> work)
    {
        T result = default!;
        Exception? failure = null;
        Thread thread = new Thread(() =>
        {
            try
            {
                result = work();
            }
            catch (Exception exception)
            {
                // Anything thrown here would end the whole runner, since nothing on this
                // thread can catch it: hand it to the step instead.
                failure = exception;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
            throw new IOException($"The clipboard could not be read: {failure.Message}", failure);

        if (failure != null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(failure);

        return result;
    }
    #endregion
}
