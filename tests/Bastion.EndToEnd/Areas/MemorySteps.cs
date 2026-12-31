using System.Diagnostics;
using System.Globalization;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Optimize, Memory: the size it shows is the memory Windows reports, Free up memory
/// finishes and says what it freed, and Close to free more lists a real test app that holds
/// 400 MB. With a window, Close asks it to close and it ends; without one, End asks first
/// and then ends it. Only the test apps are closed or ended; the runner is never one of them.
/// </summary>
public static class MemorySteps
{
    #region Constants
    public const string Area = "Memory";
    private const double BytesPerGigabyte = 1024d * 1024d * 1024d;
    private const double TotalToleranceGigabytes = 0.6;
    private const int HeldMegabytes = 400;
    private const string WindowApp = "TailspinMemoryTest";
    private const string WindowTitle = "Tailspin memory test";
    private const string BackgroundApp = "LitwareMemoryTest";
    private const string PrimaryButton = "PrimaryButton";
    #endregion

    #region Static Fields
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan FreeWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ListWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan EndWait = TimeSpan.FromSeconds(20);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("memory-status", Area, "Memory shows the size of the memory Windows reports", CheckStatus),
            new E2EStep("memory-free", Area, "Free up memory finishes and says what it freed", FreeUp) { Limit = TimeSpan.FromMinutes(3) },
            new E2EStep("memory-close", Area, "A test app with a window is listed and Close ends it", CloseApp) { Limit = TimeSpan.FromMinutes(3) },
            new E2EStep("memory-end", Area, "A background test app is listed and End ends it after asking", EndApp) { Limit = TimeSpan.FromMinutes(3) },
        ];
    }

    private static BastionApp OpenMemory(StepContext context)
    {
        BastionApp app = context.HasApp ? context.App : context.StartApp();
        app.Navigate("NavMemory");
        // The cards are borders, which UI Automation does not show; the button is in the first.
        app.Find("MemoryFreeUp", PageWait);
        app.Settle();
        return app;
    }

    private static Task CheckStatus(StepContext context)
    {
        BastionApp app = OpenMemory(context);
        string total = app.Find("MemoryTotal", PageWait).Name;
        double shown = Number(context, total, "total memory");
        double expected = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / BytesPerGigabyte;
        context.Check(Math.Abs(shown - expected) <= TotalToleranceGigabytes, $"Memory shows '{total}', Windows reports {expected:0.0} GB.");
        string inUse = app.Find("MemoryInUse", PageWait).Name;
        context.Check(Number(context, inUse, "memory in use") <= shown, $"Memory shows {inUse} in use, more than the {total} there is.");
        context.Pass($"{inUse} in use, {total}; Windows reports {expected:0.0} GB");
        return Task.CompletedTask;
    }

    private static Task FreeUp(StepContext context)
    {
        BastionApp app = OpenMemory(context);
        string freeing = context.Text("Memory_Freeing");
        string freed = Start(context.Text("Memory_FreedAt", "\u0001", "\u0001"));
        string nothing = Start(context.Text("Memory_NothingFreed", "\u0001"));
        app.ClickId("MemoryFreeUp");
        string result = string.Empty;
        app.WaitUntil(() =>
        {
            result = app.TryFind("MemoryResult")?.Name ?? string.Empty;
            return result.Length > 0 && !string.Equals(result, freeing, StringComparison.Ordinal);
        }, FreeWait, "the result of Free up memory");
        context.Check(result.StartsWith(freed, StringComparison.Ordinal) || result.StartsWith(nothing, StringComparison.Ordinal), $"Free up memory ended with '{result}'.");
        context.Pass(result);
        return Task.CompletedTask;
    }

    /// <summary>
    /// The test app with a window shows with Close; pressing it asks the app to close, and
    /// the app's window closes and the program ends.
    /// </summary>
    private static Task CloseApp(StepContext context)
    {
        Process process = Fixtures.HoldMemory(context.Paths, WindowApp, HeldMegabytes, WindowTitle);

        try
        {
            BastionApp app = OpenMemory(context);
            AutomationElement button = WaitForButton(context, app, context.Text("Memory_CloseName", WindowApp));
            app.Click(button);
            context.Check(process.WaitForExit(EndWait), $"{WindowApp} was asked to close but is still running after {EndWait.TotalSeconds:0} s.");
            WaitUntilGone(app, context.Text("Memory_CloseName", WindowApp));
            context.Pass($"{WindowApp} was listed with Close, closed its window and ended");
        }
        finally
        {
            Fixtures.Stop(process);
            Remove(context, WindowApp);
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// The test app without a window shows with End. Cancel in the confirmation leaves it
    /// running; End in it ends the program.
    /// </summary>
    private static Task EndApp(StepContext context)
    {
        Process process = Fixtures.HoldMemory(context.Paths, BackgroundApp, HeldMegabytes);

        try
        {
            BastionApp app = OpenMemory(context);
            string name = context.Text("Memory_EndName", BackgroundApp);
            AutomationElement button = WaitForButton(context, app, name);

            app.Click(button);
            AppDialog dialog = app.WaitForDialog(PageWait);
            context.Check(dialog.Shows(context.Text("Memory_EndTitle", BackgroundApp)), $"The confirmation does not say '{context.Text("Memory_EndTitle", BackgroundApp)}'.");
            dialog.Press("CloseButton");
            app.WaitUntil(() => !app.HasDialog(), PageWait, "the confirmation to close");
            context.Check(!process.HasExited, $"{BackgroundApp} ended although End was cancelled.");

            app.Click(WaitForButton(context, app, name));
            dialog = app.WaitForDialog(PageWait);
            context.Equal(context.Text("Memory_EndConfirm"), dialog.ButtonText(PrimaryButton), "the confirmation's button");
            dialog.Press(PrimaryButton);
            context.Check(process.WaitForExit(EndWait), $"{BackgroundApp} is still running {EndWait.TotalSeconds:0} s after End.");
            WaitUntilGone(app, name);
            context.Pass($"{BackgroundApp} was listed with End; Cancel left it running and End ended it");
        }
        finally
        {
            Fixtures.Stop(process);
            Remove(context, BackgroundApp);
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// The one button with this name on the page, pressing Refresh until the
    /// test app shows. Two buttons with the same name fail the step rather than pressing
    /// one that may not be the test app's.
    /// </summary>
    private static AutomationElement WaitForButton(StepContext context, BastionApp app, string name)
    {
        Stopwatch watch = Stopwatch.StartNew();

        while (true)
        {
            AutomationElement[] found = Buttons(app, name);
            context.Check(found.Length <= 1, $"Memory shows {found.Length} apps named '{name}'; none was pressed.");

            if (found.Length == 1)
                return found[0];

            if (watch.Elapsed > ListWait)
            {
                IReadOnlyList<string> shown = app.Texts();
                throw new StepFailedException($"Close to free more did not list '{name}' within {ListWait.TotalSeconds:0} s. It shows: {string.Join(" | ", shown)}");
            }

            app.ClickId("MemoryRefresh");
            Thread.Sleep(TimeSpan.FromSeconds(2));
        }
    }

    private static void WaitUntilGone(BastionApp app, string name)
    {
        app.WaitUntil(() => Buttons(app, name).Length == 0, ListWait, $"'{name}' to leave the list");
    }

    private static AutomationElement[] Buttons(BastionApp app, string name)
    {
        return app.Window.FindAllDescendants(condition => condition.ByControlType(FlaUI.Core.Definitions.ControlType.Button).And(condition.ByName(name)));
    }

    private static void Remove(StepContext context, string appName)
    {
        string copy = Path.Join(context.Paths.Runner, $"{appName}.exe");

        try
        {
            if (File.Exists(copy))
                File.Delete(copy);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            context.Log.Write($"could not remove {copy}: {exception.Message}");
        }
    }

    /// <summary>
    /// The part of a text from the resources before its first value.
    /// </summary>
    private static string Start(string text)
    {
        int marker = text.IndexOf('\u0001', StringComparison.Ordinal);
        return marker < 0 ? text : text[..marker];
    }

    private static double Number(StepContext context, string text, string what)
    {
        string digits = new string(text.SkipWhile(character => !char.IsDigit(character)).TakeWhile(character => char.IsDigit(character) || character == '.' || character == ',').ToArray()).Replace(",", string.Empty, StringComparison.Ordinal);
        context.Check(double.TryParse(digits, NumberStyles.Float, CultureInfo.InvariantCulture, out double value), $"The {what} '{text}' has no number.");
        return value;
    }
    #endregion
}
