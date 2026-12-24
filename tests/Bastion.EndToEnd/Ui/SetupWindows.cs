using System.Runtime.InteropServices;
using Bastion.EndToEnd.Reporting;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Watch;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// The setup program's and the uninstaller's windows, driven the way a person uses them:
/// the wizard (Inno Setup's TWizardForm, in its standard Windows look), its message boxes,
/// and the uninstaller's questions. Buttons are found by the words on them, without the
/// underlined letter's marker.
/// </summary>
public sealed class SetupWindows : IDisposable
{
    #region Constants
    private const string WizardClass = "TWizardForm";
    private const string MessageClass = "#32770";
    private const string CheckListClass = "TNewCheckListBox";
    private const int CheckedState = 0x10;
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan PageSettle = TimeSpan.FromMilliseconds(700);
    #endregion

    #region Fields
    private readonly UIA3Automation automation = new UIA3Automation();
    private readonly Pace pace;
    private readonly RunLog log;
    #endregion

    public SetupWindows(Pace pace, RunLog log)
    {
        this.pace = pace;
        this.log = log;
    }

    #region Public Methods
    public Window Wizard(TimeSpan timeout)
    {
        return WaitForWindow(window => string.Equals(ClassName(window), WizardClass, StringComparison.Ordinal), timeout, "the setup wizard");
    }

    public Window? TryWizard()
    {
        return TopWindows().FirstOrDefault(window => string.Equals(ClassName(window), WizardClass, StringComparison.Ordinal));
    }

    /// <summary>
    /// A message box (a standard Windows dialog) whose texts match, such as setup's refusal
    /// or the uninstaller's questions.
    /// </summary>
    public Window Message(Func<string, bool> match, TimeSpan timeout, string what)
    {
        DateTime deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            Window? found = TryMessage(match);

            if (found != null)
            {
                Thread.Sleep(PageSettle);
                return found;
            }

            Thread.Sleep(Poll);
        }

        throw new StepFailedException($"{what} did not appear within {timeout.TotalSeconds:0} s. Windows open: {string.Join(" | ", TopWindows().Select(Describe))}");
    }

    public Window? TryMessage(Func<string, bool> match)
    {
        return MessageWindows().FirstOrDefault(window => Texts(window).Any(match));
    }

    public Window WaitForWindow(Func<Window, bool> match, TimeSpan timeout, string what)
    {
        DateTime deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            Window? found = TopWindows().FirstOrDefault(match);

            if (found != null)
            {
                Thread.Sleep(PageSettle);
                return found;
            }

            Thread.Sleep(Poll);
        }

        throw new StepFailedException($"{what} did not appear within {timeout.TotalSeconds:0} s. Windows open: {string.Join(" | ", TopWindows().Select(Describe))}");
    }

    /// <summary>
    /// Every top-level window, as "title [class]", for recording what Windows showed.
    /// </summary>
    public IReadOnlyList<string> Shown()
    {
        return TopWindows().Select(Describe).ToList();
    }

    public IReadOnlyList<Window> TopWindows()
    {
        try
        {
            return automation.GetDesktop().FindAllChildren().Select(element => element.AsWindow()).ToList();
        }
        catch (COMException)
        {
            return [];
        }
    }

    /// <summary>
    /// Message boxes, both on their own and those Windows lists inside the window that owns
    /// them: Inno Setup 7's "Exit Setup?" question sits inside the wizard.
    /// </summary>
    public IReadOnlyList<Window> MessageWindows()
    {
        List<Window> found = [];

        foreach (Window top in TopWindows())
        {
            if (string.Equals(ClassName(top), MessageClass, StringComparison.Ordinal))
                found.Add(top);

            try
            {
                found.AddRange(top.FindAllChildren(condition => condition.ByClassName(MessageClass)).Select(element => element.AsWindow()));
            }
            catch (COMException)
            {
                // A window that closed while it was read has no dialogs left.
            }
        }

        return found;
    }

    /// <summary>
    /// Ends any setup program or uninstaller still running, with its windows.
    /// </summary>
    public static void EndLeftovers(RunLog log)
    {
        foreach (System.Diagnostics.Process process in System.Diagnostics.Process.GetProcesses())
        {
            using (process)
            {
                string name = process.ProcessName;
                bool setup = name.StartsWith("BastionTweaker-", StringComparison.OrdinalIgnoreCase) && name.Contains("-setup-", StringComparison.OrdinalIgnoreCase);
                bool uninstaller = name.StartsWith("unins0", StringComparison.OrdinalIgnoreCase) || name.StartsWith("_iu", StringComparison.OrdinalIgnoreCase);

                if (!setup && !uninstaller)
                    continue;

                try
                {
                    log.Write($"setup: end the leftover {name} ({process.Id})");
                    process.Kill(true);
                    process.WaitForExit(10000);
                }
                catch (Exception exception) when (exception is InvalidOperationException || exception is System.ComponentModel.Win32Exception)
                {
                    // It ended on its own meanwhile, or it cannot be ended; the step reports what follows.
                }
            }
        }
    }

    /// <summary>
    /// Clicks the button with these words on it, such as "Next", "Install" or "Yes".
    /// </summary>
    public void Press(AutomationElement window, string words)
    {
        AutomationElement button = WaitForButton(window, words);
        log.Write($"setup: press {words}");
        pace.Action();

        if (button.Patterns.Invoke.IsSupported)
            button.Patterns.Invoke.Pattern.Invoke();
        else
            button.Click();

        Thread.Sleep(PageSettle);
    }

    public bool HasButton(AutomationElement window, string words)
    {
        return FindButton(window, words) != null;
    }

    /// <summary>
    /// The licence page: chooses "I accept the agreement".
    /// </summary>
    public void AcceptLicence(Window wizard)
    {
        AutomationElement accept = Wait(() => wizard.FindAllDescendants(condition => condition.ByControlType(ControlType.RadioButton)).FirstOrDefault(radio => Words(radio).StartsWith("I accept", StringComparison.OrdinalIgnoreCase)), "I accept the agreement");
        log.Write("setup: choose I accept the agreement");
        pace.Action();

        if (accept.Patterns.SelectionItem.IsSupported)
            accept.Patterns.SelectionItem.Pattern.Select();
        else
            accept.Click();

        Thread.Sleep(PageSettle);
    }

    /// <summary>
    /// Ticks or clears an option on the Options page with the keyboard, as a person can:
    /// focus the list, move to the option, and press Space when it is not as wanted. The
    /// option's state is read from the list where Windows reports it; otherwise the given
    /// default is assumed and the outcome is checked by the step from what setup did.
    /// </summary>
    public void SetOption(Window wizard, int index, string description, bool on, bool byDefault)
    {
        AutomationElement list = Wait(() => wizard.FindFirstDescendant(condition => condition.ByClassName(CheckListClass)), "the list of options");
        bool? reported = IsChecked(list, description);
        bool current = reported ?? byDefault;
        log.Write($"setup: option '{description}' is {(current ? "on" : "off")}{(reported == null ? " (assumed: the list does not report it)" : string.Empty)}, wanted {(on ? "on" : "off")}");

        if (current != on)
        {
            pace.Action();

            // The option itself is ticked where the list allows it, so a window that keeps
            // the keyboard, such as Bastion running during a repair, cannot take the key.
            if (!Toggle(list, description))
            {
                wizard.SetForeground();
                list.Focus();
                Keyboard.Press(VirtualKeyShort.HOME);

                for (int step = 0; step < index; step++)
                    Keyboard.Press(VirtualKeyShort.DOWN);

                Keyboard.Press(VirtualKeyShort.SPACE);
            }

            Thread.Sleep(Poll);
        }

        bool? after = IsChecked(list, description);

        if (after != null && after.Value != on)
            throw new StepFailedException($"The option '{description}' is still {(after.Value ? "on" : "off")}.");
    }

    /// <summary>
    /// Ticks or clears the option through the list's own accessibility, without the
    /// keyboard; false when the list offers no way to.
    /// </summary>
    private static bool Toggle(AutomationElement list, string description)
    {
        try
        {
            AutomationElement? item = list.FindAllDescendants().FirstOrDefault(element => string.Equals(Words(element), description, StringComparison.OrdinalIgnoreCase));

            if (item == null)
                return false;

            try
            {
                if (item.Patterns.Toggle.IsSupported)
                {
                    item.Patterns.Toggle.Pattern.Toggle();
                    return true;
                }

                if (item.Patterns.LegacyIAccessible.IsSupported && !string.IsNullOrEmpty(item.Patterns.LegacyIAccessible.Pattern.DefaultAction.Value))
                {
                    item.Patterns.LegacyIAccessible.Pattern.DoDefaultAction();
                    return true;
                }
            }
            catch (InvalidOperationException)
            {
                // Inno's list reports a toggle it then refuses; a click on the option works.
            }

            // A click brings the wizard to the front and ticks the option, as a person's would.
            item.Click();
            return true;
        }
        catch (COMException)
        {
            return false;
        }
    }

    /// <summary>
    /// The option's tick as the list reports it, or null when it reports none.
    /// </summary>
    public static bool? IsChecked(AutomationElement list, string description)
    {
        try
        {
            AutomationElement? item = list.FindAllDescendants().FirstOrDefault(element => string.Equals(Words(element), description, StringComparison.OrdinalIgnoreCase));

            if (item == null)
                return null;

            if (item.Patterns.Toggle.IsSupported)
                return item.Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On;

            if (item.Patterns.LegacyIAccessible.IsSupported)
                return (item.Patterns.LegacyIAccessible.Pattern.State.Value & (AccessibilityState)CheckedState) != 0;

            return null;
        }
        catch (COMException)
        {
            return null;
        }
    }

    public static IReadOnlyList<string> Texts(AutomationElement window)
    {
        try
        {
            List<string> texts = [window.Properties.Name.ValueOrDefault ?? string.Empty];
            texts.AddRange(window.FindAllDescendants().Select(element => element.Properties.Name.ValueOrDefault ?? string.Empty));
            return texts.Select(text => text.Trim()).Where(text => text.Length > 0).Distinct(StringComparer.Ordinal).ToList();
        }
        catch (COMException)
        {
            return [];
        }
    }

    public static string Describe(Window window)
    {
        return $"{window.Properties.Name.ValueOrDefault ?? string.Empty} [{ClassName(window)}]";
    }
    #endregion

    #region Private Methods
    private AutomationElement WaitForButton(AutomationElement window, string words)
    {
        return Wait(() => FindButton(window, words), $"the {words} button");
    }

    private static AutomationElement? FindButton(AutomationElement window, string words)
    {
        try
        {
            return window.FindAllDescendants(condition => condition.ByControlType(ControlType.Button)).FirstOrDefault(button => Words(button).StartsWith(words, StringComparison.OrdinalIgnoreCase) && button.IsEnabled && !button.IsOffscreen);
        }
        catch (COMException)
        {
            return null;
        }
    }

    private static AutomationElement Wait(Func<AutomationElement?> find, string what)
    {
        DateTime deadline = DateTime.UtcNow + TimeSpan.FromSeconds(30);

        while (DateTime.UtcNow < deadline)
        {
            AutomationElement? found = find();

            if (found != null)
                return found;

            Thread.Sleep(Poll);
        }

        throw new StepFailedException($"{what} did not appear in the setup window.");
    }

    private static string Words(AutomationElement element)
    {
        return (element.Properties.Name.ValueOrDefault ?? string.Empty).Replace("&", string.Empty, StringComparison.Ordinal).Trim();
    }

    private static string ClassName(AutomationElement element)
    {
        try
        {
            return element.Properties.ClassName.ValueOrDefault ?? string.Empty;
        }
        catch (COMException)
        {
            return string.Empty;
        }
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        automation.Dispose();
    }
    #endregion
}
