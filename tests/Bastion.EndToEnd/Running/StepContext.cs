using System.Diagnostics;
using System.Text.RegularExpressions;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Reporting;
using Bastion.EndToEnd.Ui;
using Bastion.EndToEnd.Watch;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// What a step works with: Bastion's window, the run's folders, the log, the pace and the
/// app's texts, plus the checks that fail the step with a plain message.
/// </summary>
public sealed class StepContext : IDisposable
{
    #region Constants
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(500);
    private const int MaxShownTexts = 60;
    private const int MaxShownLength = 160;
    private const string LeftOut = "[left out]";
    private static readonly Regex KeyShaped = new Regex(@"\b[A-Z0-9]{4}([\s-]+[A-Z0-9]{4}){3}\b", RegexOptions.CultureInvariant);
    #endregion

    #region Fields
    private readonly RunState state;
    private readonly Caption? caption;
    private BastionApp? app;
    private string captionPrefix = string.Empty;
    private string stepTitle = string.Empty;
    private int stepNumber;
    private int stepTotal;
    #endregion

    #region Properties
    public RunPaths Paths { get; }

    public RunLog Log { get; }

    public Pace Pace { get; }

    public AppStrings Strings { get; }

    public BastionApp App
    {
        get
        {
            if (app == null || app.HasExited)
                throw new StepFailedException("Bastion is not running; the step has to start it first.");

            return app;
        }
    }

    public bool HasApp
    {
        get
        {
            return app != null && !app.HasExited;
        }
    }
    #endregion

    public StepContext(RunPaths paths, RunLog log, Pace pace, AppStrings strings, RunState state, Caption? caption)
    {
        Paths = paths;
        Log = log;
        Pace = pace;
        Strings = strings;
        this.state = state;
        this.caption = caption;
    }

    #region Public Methods
    /// <summary>
    /// Starts Bastion, closing a copy that is already open, so the step sees what the app
    /// reads from the machine now.
    /// </summary>
    public BastionApp StartApp(string arguments = "")
    {
        return StartAppFrom(Paths.AppExe, arguments);
    }

    /// <summary>
    /// Starts a copy of Bastion from another folder, such as the installed one.
    /// </summary>
    public BastionApp StartAppFrom(string exePath, string arguments = "")
    {
        CloseApp();
        app = BastionApp.Start(exePath, arguments, Pace, Log);
        return app;
    }

    /// <summary>
    /// Takes over a copy of Bastion something else started, such as the setup program.
    /// </summary>
    public BastionApp AttachApp(int processId)
    {
        CloseApp();
        app = BastionApp.Attach(processId, Pace, Log);
        return app;
    }

    public BastionApp EnsureApp()
    {
        if (HasApp)
            return app!;

        return StartApp();
    }

    /// <summary>
    /// Writes the texts Bastion's window and any open dialog show to the log, so a failed
    /// step can be explained even where the vault keeps the window out of screenshots.
    /// The vault shows one secret as text, the recovery key, before a step can remember it:
    /// any text shaped like it is left out, as is any text holding a remembered secret.
    /// </summary>
    public void LogShownTexts()
    {
        if (app == null)
            return;

        try
        {
            List<string> texts = app.Texts().ToList();
            AutomationElement? dialog = app.FindDialog();

            if (dialog != null)
                texts.AddRange(app.Texts(dialog));

            IEnumerable<string> shown = texts.Distinct(StringComparer.Ordinal).Take(MaxShownTexts).Select(text => KeyShaped.IsMatch(text) || SecretSweep.AnyIn([text]) ? LeftOut : text).Select(text => text.Length > MaxShownLength ? text[..MaxShownLength] : text);
            Log.Write($"on screen: {string.Join(" | ", shown)}");
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write($"could not read the window's texts: {exception.Message}");
        }
    }

    /// <summary>
    /// Closes Bastion. A window that will not close properly is ended; nothing here may
    /// stop the run.
    /// </summary>
    public void CloseApp()
    {
        if (app == null)
            return;

        BastionApp closing = app;
        app = null;

        try
        {
            ((IDisposable)closing).Dispose();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Log.Write($"closing Bastion failed: {exception.GetType().Name}: {exception.Message}");
        }
    }

    public void BeginStep(string prefix, string title, int number, int total)
    {
        captionPrefix = prefix;
        stepTitle = title;
        stepNumber = number;
        stepTotal = total;
        caption?.Show(prefix);
    }

    /// <summary>
    /// Asks the host for something only it can do while the runner keeps running, such as
    /// typing the password on the lock screen, and waits until the condition holds.
    /// </summary>
    public void AskHost(string request, Func<bool> done, TimeSpan timeout)
    {
        Log.Write($"asking the host to {request}");
        RunStatus.Write(Paths, "waiting", request, stepTitle, stepNumber, stepTotal, state);

        try
        {
            Eventually(done, timeout, $"the host to {request}");
        }
        finally
        {
            RunStatus.Write(Paths, "running", null, stepTitle, stepNumber, stepTotal, state);
        }
    }

    /// <summary>
    /// Logs what the step is doing and shows it in the caption.
    /// </summary>
    public void Note(string message)
    {
        Log.Write(message);
        caption?.Show($"{captionPrefix} · {message}");
    }

    public void Check(bool condition, string failure)
    {
        if (!condition)
            throw new StepFailedException(failure);
    }

    /// <summary>
    /// Fails the step unless the two are equal. The values are written to the log and the
    /// failure message only when neither holds a secret the run remembers.
    /// </summary>
    public void Equal<T>(T expected, T actual, string what)
    {
        bool isSecret = SecretSweep.AnyIn([expected?.ToString() ?? string.Empty, actual?.ToString() ?? string.Empty]);

        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new StepFailedException(isSecret ? $"{what}: the value differs from the one expected." : $"{what}: expected {expected}, found {actual}.");

        Log.Write(isSecret ? $"ok  {what}" : $"ok  {what}: {actual}");
    }

    public void Pass(string what)
    {
        Log.Write($"ok  {what}");
    }

    /// <summary>
    /// Reports a difference in how Windows behaves instead of failing the step.
    /// </summary>
    public void Finding(string message)
    {
        throw new FindingException(message);
    }

    /// <summary>
    /// Reports that this machine cannot show what the step checks.
    /// </summary>
    public void Skip(string reason)
    {
        throw new StepSkippedException(reason);
    }

    /// <summary>
    /// Waits until the condition holds, checking twice a second, and fails the step with
    /// what it waited for when it does not within the limit.
    /// </summary>
    public void Eventually(Func<bool> condition, TimeSpan timeout, string what)
    {
        Stopwatch watch = Stopwatch.StartNew();

        while (!condition())
        {
            if (watch.Elapsed > timeout)
                throw new StepFailedException($"Waited {timeout.TotalSeconds:0} s for {what}.");

            Thread.Sleep(PollInterval);
        }

        Log.Write($"ok  {what} ({watch.Elapsed.TotalSeconds:0.0} s)");
    }

    public string Text(string key, params object[] values)
    {
        return Strings.Get(key, values);
    }

    public void Set(string key, string value)
    {
        state.Data[key] = value;
    }

    public string Get(string key)
    {
        if (!state.Data.TryGetValue(key, out string? value))
            throw new StepFailedException($"An earlier step did not leave '{key}'; it probably failed.");

        return value;
    }

    public string? TryGet(string key)
    {
        return state.Data.TryGetValue(key, out string? value) ? value : null;
    }

    /// <summary>
    /// True when the step with this id ran earlier in this run and passed or ended with a
    /// finding, so what it changed is on the machine.
    /// </summary>
    public bool Ran(string stepId)
    {
        return state.Results.Any(result => string.Equals(result.Id, stepId, StringComparison.Ordinal) && result.Outcome is Enums.StepOutcome.Passed or Enums.StepOutcome.Finding);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CloseApp();
    }
    #endregion
}
