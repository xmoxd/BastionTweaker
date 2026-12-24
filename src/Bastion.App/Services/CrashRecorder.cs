using Bastion.Presentation.Services;
using Bastion.Windows.Diagnostics;

namespace Bastion.App.Services;

/// <summary>
/// Writes crash.txt when Bastion closes on an exception, from the XAML framework or from any
/// thread, so the next start can say what happened. The text is scrubbed first: no folder in
/// someone's profile, no email address and nothing shaped like a token or key. An exception
/// in a task nobody waited for does not close the app; it goes to problems.txt.
/// </summary>
public static class CrashRecorder
{
    #region Static Fields
    private static string dataFolder = string.Empty;
    private static Action<string>? problems;
    #endregion

    #region Static Methods
    public static void Install(Microsoft.UI.Xaml.Application application, string folder)
    {
        dataFolder = folder;
        application.UnhandledException += OnXamlUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    /// <summary>
    /// Where problems that did not close the app are written, once the app's services exist.
    /// </summary>
    public static void RecordProblemsWith(Action<string> record)
    {
        problems = record;
    }

    public static string Describe(Exception exception)
    {
        return CrashTextScrubber.Scrub($"0x{exception.HResult:X8}{Environment.NewLine}{exception}");
    }

    private static void Write(string text)
    {
        if (dataFolder.Length > 0)
            CrashReportFiles.WriteCrash(dataFolder, DateTimeOffset.Now, text);
    }

    private static void OnXamlUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        Write(e.Exception == null ? CrashTextScrubber.Scrub(e.Message) : Describe(e.Exception));
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Write(e.ExceptionObject is Exception exception ? Describe(exception) : CrashTextScrubber.Scrub(e.ExceptionObject?.ToString() ?? string.Empty));
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        problems?.Invoke("A background task failed: " + Describe(e.Exception));
    }
    #endregion
}
