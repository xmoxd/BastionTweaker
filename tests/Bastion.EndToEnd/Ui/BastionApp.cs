using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Reporting;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Watch;
using FlaUI.Core;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Conditions;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.UIA3;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// Bastion's window, driven the way a person would: the mouse moves to a control and
/// clicks it, text is typed on the keyboard. Controls are found by their automation id,
/// and rows by the name of the item they show. Every wait has a time limit and fails the
/// step with what it was waiting for.
///
/// The runner is already elevated, so Bastion starts without asking for administrator
/// rights; a unit test makes sure the app's manifest still asks for them.
/// </summary>
public sealed class BastionApp : IDisposable
{
    #region Constants
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan HideGrace = TimeSpan.FromSeconds(3);
    private const string CloseRequestName = @"Global\BastionTweaker-Close";
    private const string DialogClass = "ContentDialog";
    private const string PrimaryButtonId = "PrimaryButton";
    private const int MaxWheelTurns = 40;
    private const int QuietTurns = 2;
    private static readonly TimeSpan ScrollSearchDelay = TimeSpan.FromSeconds(3);
    private const double WheelStep = 2;
    private static readonly TimeSpan CoverLimit = TimeSpan.FromSeconds(20);
    private const string RemindMeLater = "Remind me later";
    private const string RestartNow = "Restart now";
    private const string Acknowledge = "OK";
    private const string PickATime = "Pick a time";
    private const string SettingsWindowName = "Settings";
    private const string SettingsWindowClass = "ApplicationFrameWindow";
    private const string PickerHostProcess = "PickerHost";
    private static readonly TimeSpan DesktopLimit = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan SettingsLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan GroupSettle = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan ChooseSettle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan MenuSettle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan FlyoutSettle = TimeSpan.FromSeconds(3);
    private const int ReadAttempts = 5;
    #endregion

    #region Static Fields
    /// <summary>
    /// Pages that are tabs now, with the navigation item they are under. Health opens from
    /// the Details button on Home.
    /// </summary>
    private static readonly Dictionary<string, string> tabItems = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["TabCleanUp"] = "NavClean",
        ["TabLargeFiles"] = "NavClean",
        ["NavUnlock"] = "NavClean",
        ["TabInstalledApps"] = "NavApps",
        ["TabBuiltInApps"] = "NavApps",
        ["NavStartup"] = "NavApps",
        ["NavTweaks"] = "NavOptimize",
        ["NavServices"] = "NavOptimize",
        ["NavGaming"] = "NavOptimize",
        ["NavMemory"] = "NavOptimize"
    };
    #endregion

    #region Fields
    private readonly Application application;
    private readonly UIA3Automation automation;
    private readonly Pace pace;
    private readonly RunLog log;
    #endregion

    #region Properties
    public Window Window { get; }

    public int ProcessId
    {
        get
        {
            return application.ProcessId;
        }
    }

    public bool HasExited
    {
        get
        {
            return application.HasExited;
        }
    }

    /// <summary>
    /// The code Bastion ended with, once it has exited.
    /// </summary>
    public int ExitCode
    {
        get
        {
            return application.ExitCode;
        }
    }

    public UIA3Automation Automation
    {
        get
        {
            return automation;
        }
    }
    #endregion

    private BastionApp(Application application, UIA3Automation automation, Window window, Pace pace, RunLog log)
    {
        this.application = application;
        this.automation = automation;
        this.pace = pace;
        this.log = log;
        Window = window;
    }

    #region Public Methods
    /// <summary>
    /// The first element with this automation id, waiting for it to appear.
    /// </summary>
    public AutomationElement Find(string automationId, TimeSpan? timeout = null)
    {
        return WaitFor(() => TryFind(automationId), timeout, $"the control '{automationId}'");
    }

    /// <summary>
    /// The element with this automation id that belongs to the named item: its name, its
    /// help text or its full description (a startup entry's id) is the item's name.
    /// </summary>
    public AutomationElement Find(string automationId, string itemName, TimeSpan? timeout = null)
    {
        Stopwatch watch = Stopwatch.StartNew();
        int turns = 0;

        // Lists draw only the rows near the screen, so after a moment the page is scrolled
        // down, then back up, while looking.
        return WaitFor(() =>
        {
            AutomationElement? found = TryFind(automationId, itemName);

            if (found == null && watch.Elapsed > ScrollSearchDelay)
            {
                Rectangle visible = Rectangle.Intersect(Window.BoundingRectangle, System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? Window.BoundingRectangle);
                Mouse.MoveTo(new Point(visible.Left + (visible.Width * 2 / 3), visible.Top + (visible.Height / 2)));
                Mouse.Scroll(turns++ % (MaxWheelTurns * 2) < MaxWheelTurns ? -WheelStep : WheelStep);
            }

            return found;
        }, timeout, $"the control '{automationId}' for '{itemName}'");
    }

    /// <summary>
    /// The element with this id. A layout element such as an ItemsRepeater is left out of
    /// UI Automation's usual view, so the raw view is searched when the usual one has none.
    /// </summary>
    public AutomationElement? TryFind(string automationId)
    {
        AutomationElement? element = Window.FindFirstDescendant(condition => condition.ByAutomationId(automationId));

        if (element != null)
            return element;

        using (RawView())
            return Window.FindFirstDescendant(condition => condition.ByAutomationId(automationId));
    }

    /// <summary>
    /// The window's elements that match and lie inside the element with this id. UI
    /// Automation cannot search down from a layout element such as an ItemsRepeater, so
    /// each match is walked up through the raw view instead.
    /// </summary>
    public IReadOnlyList<AutomationElement> FindAllInside(string ancestorId, Func<ConditionFactory, ConditionBase> condition)
    {
        ITreeWalker walker = automation.TreeWalkerFactory.GetRawViewWalker();
        return Window.FindAllDescendants(condition).Where(element => HasAncestor(walker, element, ancestorId)).ToList();
    }

    public AutomationElement? TryFind(string automationId, string itemName)
    {
        AutomationElement[] candidates = Window.FindAllDescendants(condition => condition.ByAutomationId(automationId));
        return candidates.FirstOrDefault(element => string.Equals(element.Properties.Name.ValueOrDefault, itemName, StringComparison.Ordinal) || string.Equals(element.Properties.HelpText.ValueOrDefault, itemName, StringComparison.Ordinal) || string.Equals(element.Properties.FullDescription.ValueOrDefault, itemName, StringComparison.Ordinal));
    }

    /// <summary>
    /// Text shown anywhere in the window with exactly this content, waiting for it.
    /// </summary>
    public AutomationElement FindText(string text, TimeSpan? timeout = null)
    {
        return WaitFor(() => TryFindText(text), timeout, $"the text '{text}'");
    }

    public AutomationElement? TryFindText(string text)
    {
        return Window.FindFirstDescendant(condition => condition.ByName(text));
    }

    public bool HasText(string text)
    {
        return TryFindText(text) != null;
    }

    /// <summary>
    /// Every piece of text in the window or under the given element, in order.
    /// </summary>
    /// <summary>
    /// Every text in the element, read as a person reads a long list: rows below the window
    /// are only made as they scroll into view, so the wheel moves down through the element and
    /// each new text is kept once.
    /// </summary>
    public IReadOnlyList<string> TextsWhileScrolling(AutomationElement scope)
    {
        List<string> seen = Texts(scope).Distinct(StringComparer.Ordinal).ToList();
        Rectangle visible = Rectangle.Intersect(Window.BoundingRectangle, System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? Window.BoundingRectangle);

        WheelThrough(scope, visible, seen, bounds => bounds.Bottom > visible.Bottom, -WheelStep);
        return seen;
    }

    /// <summary>
    /// Scrolls the page back to its top, where a long list made of expandable groups has its
    /// first groups again: far down the page, the list drops them. The page's scroll area is
    /// the largest area of the window that scrolls up and down; a list's own element cannot
    /// be walked up from, since it is only in the raw view.
    /// </summary>
    public void ScrollPageToTop()
    {
        try
        {
            AutomationElement? page = Window.FindAllDescendants(condition => condition.ByControlType(ControlType.Pane))
                .Where(pane => pane.Patterns.Scroll.TryGetPattern(out FlaUI.Core.Patterns.IScrollPattern? pattern) && pattern.VerticallyScrollable.ValueOrDefault)
                .OrderByDescending(pane => (long)SafeBounds(pane).Width * SafeBounds(pane).Height)
                .FirstOrDefault();

            if (page == null)
                return;

            FlaUI.Core.Patterns.IScrollPattern scroll = page.Patterns.Scroll.Pattern;
            scroll.SetScrollPercent(scroll.HorizontalScrollPercent.ValueOrDefault, 0);
            Settle();
        }
        catch (Exception exception) when (exception is COMException or ElementNotAvailableException or InvalidOperationException)
        {
            // The area may have closed meanwhile; the search that follows says what it finds.
        }
    }

    /// <summary>
    /// Every text in an expandable group of a long list, read as a person reads it: its header
    /// is brought near the top of the window, so its first rows are on the screen, then the
    /// wheel moves down until two turns in a row show nothing new. The group's own bounds are
    /// not used to decide when to stop, since they can cover its header alone.
    /// </summary>
    public IReadOnlyList<string> TextsOfGroup(AutomationElement group)
    {
        Rectangle visible = Rectangle.Intersect(Window.BoundingRectangle, System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? Window.BoundingRectangle);
        int headerLine = visible.Top + (visible.Height / 3);
        Rectangle last = Rectangle.Empty;

        for (int turn = 0; turn < MaxWheelTurns; turn++)
        {
            Rectangle header = SafeBounds(group);

            // Stops when the header is in the top third, or when the page no longer moves.
            if (header.IsEmpty || header == last || (header.Top >= visible.Top && header.Top <= headerLine))
                break;

            last = header;
            Mouse.MoveTo(new Point(visible.Left + (visible.Width * 2 / 3), visible.Top + (visible.Height / 2)));
            Mouse.Scroll(header.Top < visible.Top ? WheelStep : -WheelStep);
            Thread.Sleep(150);
        }

        Thread.Sleep(GroupSettle);
        List<string> seen = Texts(group).Distinct(StringComparer.Ordinal).ToList();
        int quietTurns = 0;

        for (int turn = 0; turn < MaxWheelTurns * 2 && quietTurns < QuietTurns; turn++)
        {
            Mouse.MoveTo(new Point(visible.Left + (visible.Width * 2 / 3), visible.Top + (visible.Height / 2)));
            Mouse.Scroll(-WheelStep);
            Thread.Sleep(GroupSettle);
            List<string> added = Texts(group).Where(text => !seen.Contains(text, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToList();
            quietTurns = added.Count == 0 ? quietTurns + 1 : 0;
            seen.AddRange(added);
        }

        return seen;
    }

    /// <summary>
    /// The text shown inside the scope. A list that is rebuilt while it is read gets read again.
    /// </summary>
    public IReadOnlyList<string> Texts(AutomationElement? scope = null)
    {
        AutomationElement root = scope ?? Window;

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                return root.FindAllDescendants(condition => condition.ByControlType(ControlType.Text)).Select(element => element.Properties.Name.ValueOrDefault ?? string.Empty).Where(text => text.Length > 0).ToList();
            }
            catch (Exception exception) when ((exception is COMException or ElementNotAvailableException) && attempt < ReadAttempts)
            {
                Thread.Sleep(PollInterval);
            }
        }
    }

    /// <summary>
    /// Opens a page from the navigation pane and waits for it to settle.
    /// </summary>
    public void Navigate(string navigationId)
    {
        log.Write($"open page {navigationId}");

        if (string.Equals(navigationId, "NavHealth", StringComparison.Ordinal))
        {
            Click(Find("NavHome"));
            pace.Read();
            Click(Find("HomeTrendsDetails"));
            pace.Read();
            return;
        }

        if (tabItems.TryGetValue(navigationId, out string? item))
        {
            Click(Find(item));
            pace.Read();
        }

        Click(Find(navigationId));
        pace.Read();
    }

    public void Click(AutomationElement element)
    {
        string label = Describe(element);
        BringIntoView(element);
        pace.Action();

        if (element.TryGetClickablePoint(out Point point))
        {
            try
            {
                ClickAt(point, label);
            }
            catch (Win32Exception)
            {
                // Just after signing in, Windows may still show its own secure screen for a
                // moment: a person waits for the desktop and clicks again.
                WaitForDesktop(label);

                try
                {
                    ClickAt(point, label);
                }
                catch (Win32Exception exception)
                {
                    throw new StepFailedException($"Windows refused the click on {label} ({exception.Message}); {InputDesktop.Describe()}.");
                }
            }
        }
        else if (element.Patterns.Invoke.TryGetPattern(out FlaUI.Core.Patterns.IInvokePattern? invoke))
        {
            invoke.Invoke();
        }
        else if (element.Patterns.SelectionItem.TryGetPattern(out FlaUI.Core.Patterns.ISelectionItemPattern? selection))
        {
            selection.Select();
        }
        else
        {
            throw new StepFailedException($"{label} cannot be clicked: it is not on the screen.");
        }

        log.Write($"click {label}");
        Wait.UntilInputIsProcessed();
    }

    /// <summary>
    /// Clicks the element with this id. A page that rebuilds itself just as the element is
    /// found, as Clean does when a scan finishes, leaves a stale element that cannot be read:
    /// that one is found again before anything is clicked.
    /// </summary>
    public void ClickId(string automationId, TimeSpan? timeout = null)
    {
        for (int attempt = 1; ; attempt++)
        {
            AutomationElement element = Find(automationId, timeout);

            try
            {
                Describe(element);
            }
            catch (Exception exception) when ((exception is COMException or ElementNotAvailableException) && attempt < ReadAttempts)
            {
                log.Write($"{automationId} was replaced while it was read; finding it again");
                Thread.Sleep(PollInterval);
                continue;
            }

            Click(element);
            return;
        }
    }

    public void ClickText(string text, TimeSpan? timeout = null)
    {
        Click(FindText(text, timeout));
    }

    public bool IsOn(AutomationElement toggle)
    {
        return toggle.Patterns.Toggle.Pattern.ToggleState.Value == ToggleState.On;
    }

    /// <summary>
    /// Turns a toggle switch on or off by clicking it, and waits for it to show the new
    /// state. Nothing happens when it is already there.
    /// </summary>
    public void SetToggle(AutomationElement toggle, bool on)
    {
        if (IsOn(toggle) == on)
            return;

        Click(toggle);
        WaitUntil(() => IsOn(toggle) == on, DefaultWait, $"{Describe(toggle)} to turn {(on ? "on" : "off")}");
    }

    /// <summary>
    /// Opens a drop-down and clicks the option with this text.
    /// </summary>
    /// <summary>
    /// Opens the list and clicks the option. A click on an editable combo box only puts
    /// the cursor in its text, so that kind is opened through its expand pattern instead.
    /// </summary>
    /// <summary>
    /// Picks the option and confirms the box shows it. When Bastion may refuse the choice and
    /// put the box back, as for a service another service needs, the option is only clicked.
    /// </summary>
    public void Choose(AutomationElement comboBox, string option, bool mayBeRefused = false)
    {
        if (comboBox.FindFirstChild(condition => condition.ByControlType(ControlType.Edit)) != null && comboBox.Patterns.ExpandCollapse.IsSupported)
        {
            BringIntoView(comboBox);
            comboBox.Patterns.ExpandCollapse.Pattern.Expand();
            log.Write($"open {Describe(comboBox)}");
            pace.Action();
        }
        else
        {
            Click(comboBox);
        }

        AutomationElement item = WaitFor(() => comboBox.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(option))) ?? FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(option)))), DefaultWait, $"the option '{option}'");
        Click(item);

        if (mayBeRefused || Shows(comboBox, option))
            return;

        // An option below the open list's visible part takes no click: a person would scroll
        // the list, and selecting it through its own pattern does the same.
        if (item.Patterns.SelectionItem.TryGetPattern(out FlaUI.Core.Patterns.ISelectionItemPattern? selection))
        {
            selection.Select();
            log.Write($"select '{option}'");
        }

        if (comboBox.Patterns.ExpandCollapse.TryGetPattern(out FlaUI.Core.Patterns.IExpandCollapsePattern? expand) && expand.ExpandCollapseState.ValueOrDefault != ExpandCollapseState.Collapsed)
            expand.Collapse();

        if (!Shows(comboBox, option))
            throw new StepFailedException($"The option '{option}' could not be chosen; the box shows '{SelectedOption(comboBox)}'.");
    }

    /// <summary>
    /// Whether the combo box shows the option, allowing it a moment to close and update.
    /// </summary>
    private bool Shows(AutomationElement comboBox, string option)
    {
        DateTime limit = DateTime.UtcNow + ChooseSettle;

        while (true)
        {
            if (SafeCheck(() => string.Equals(SelectedOption(comboBox), option, StringComparison.Ordinal)))
                return true;

            if (DateTime.UtcNow >= limit)
                return false;

            Thread.Sleep(PollInterval);
        }
    }

    /// <summary>
    /// Clicks an item in an open menu. A click that lands while the menu is still opening
    /// can be lost, so if the menu is still open a moment later the item is invoked, as a
    /// person would click it again.
    /// </summary>
    public void ClickMenuItem(AutomationElement item, string itemId)
    {
        Click(item);
        DateTime limit = DateTime.UtcNow + MenuSettle;

        while (DateTime.UtcNow < limit)
        {
            if (FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(itemId))) == null)
                return;

            Thread.Sleep(PollInterval);
        }

        if (FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(itemId))) is not AutomationElement still)
            return;

        if (!still.Patterns.Invoke.TryGetPattern(out FlaUI.Core.Patterns.IInvokePattern? invoke))
            throw new StepFailedException($"The menu item {Describe(still)} took no click and cannot be invoked.");

        invoke.Invoke();
        log.Write($"invoke {Describe(still)}: the click was not taken");
    }

    /// <summary>
    /// Clicks a button that opens a flyout and returns the flyout's element. A click that
    /// lands while the page is still moving opens nothing; the button is then invoked.
    /// </summary>
    public AutomationElement ClickToShow(string buttonId, string shownId, TimeSpan timeout, string what)
    {
        ClickId(buttonId);
        DateTime limit = DateTime.UtcNow + FlyoutSettle;

        while (DateTime.UtcNow < limit)
        {
            if (FindShown(shownId) is AutomationElement shown)
                return shown;

            Thread.Sleep(PollInterval);
        }

        AutomationElement button = Find(buttonId);

        if (!button.Patterns.Invoke.TryGetPattern(out FlaUI.Core.Patterns.IInvokePattern? invoke))
            throw new StepFailedException($"The button {Describe(button)} opened nothing and cannot be invoked.");

        invoke.Invoke();
        log.Write($"invoke {Describe(button)}: the click opened nothing");
        return WaitFor(() => FindShown(shownId), timeout, what);
    }

    public string SelectedOption(AutomationElement comboBox)
    {
        return comboBox.Patterns.Value.PatternOrDefault?.Value.ValueOrDefault ?? comboBox.AsComboBox().SelectedItem?.Name ?? string.Empty;
    }

    /// <summary>
    /// Clicks into a text box, replaces what is there and types the text.
    /// </summary>
    public void Type(AutomationElement box, string text)
    {
        Click(box);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Press(VirtualKeyShort.DELETE);
        pace.Action();
        Keyboard.Type(text);
        log.Write($"type into {Describe(box)}: {text}");
        Wait.UntilInputIsProcessed();
    }

    /// <summary>
    /// Types a secret the way <see cref="Type"/> types text, but writes only its length to
    /// the log, so the run's own results never hold it.
    /// </summary>
    public void TypeSecret(AutomationElement box, string secret)
    {
        Click(box);
        Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
        Keyboard.Press(VirtualKeyShort.DELETE);
        pace.Action();
        Keyboard.Type(secret);
        log.Write($"type a secret into {Describe(box)}: {secret.Length} characters");
        Wait.UntilInputIsProcessed();
    }

    public void PressEnter()
    {
        pace.Action();
        Keyboard.Press(VirtualKeyShort.RETURN);
        Wait.UntilInputIsProcessed();
    }

    /// <summary>
    /// The dialog Bastion shows over its window, waiting for it to open.
    /// </summary>
    public AppDialog WaitForDialog(TimeSpan? timeout = null)
    {
        AutomationElement dialog = WaitFor(FindDialog, timeout, "a dialog");
        pace.Read();
        return new AppDialog(this, dialog);
    }

    public bool HasDialog()
    {
        try
        {
            return FindDialog() != null;
        }
        catch (COMException)
        {
            return true;
        }
        catch (ElementNotAvailableException)
        {
            return true;
        }
    }

    /// <summary>
    /// The first element the search finds in the main window or in any other top-level
    /// window of Bastion's process, such as the popup windows WinUI opens for lists and menus.
    /// </summary>
    private AutomationElement? FindShown(string automationId)
    {
        return FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(automationId)));
    }

    public AutomationElement? FindInAnyWindow(Func<AutomationElement, AutomationElement?> search)
    {
        AutomationElement? found = search(Window);

        if (found != null)
            return found;

        foreach (AutomationElement window in automation.GetDesktop().FindAllChildren(condition => condition.ByProcessId(ProcessId)))
        {
            found = search(window);

            if (found != null)
                return found;
        }

        return null;
    }

    /// <summary>
    /// The open dialog, wherever WinUI put it: inside the main window, or in a popup window
    /// of its own, which newer versions of the Windows App SDK use. A popup window that holds
    /// the dialog's primary button counts as the dialog when no element names its class.
    /// </summary>
    public AutomationElement? FindDialog()
    {
        AutomationElement? inside = Window.FindFirstDescendant(condition => condition.ByClassName(DialogClass));

        if (inside != null)
            return inside;

        AutomationElement[] windows = automation.GetDesktop().FindAllChildren(condition => condition.ByProcessId(ProcessId));

        foreach (AutomationElement window in windows)
        {
            if (string.Equals(window.Properties.ClassName.ValueOrDefault, DialogClass, StringComparison.Ordinal))
                return window;

            AutomationElement? dialog = window.FindFirstDescendant(condition => condition.ByClassName(DialogClass));

            if (dialog != null)
                return dialog;
        }

        foreach (AutomationElement window in windows)
        {
            if (window.FindFirstDescendant(condition => condition.ByAutomationId(PrimaryButtonId)) != null)
                return window;
        }

        return null;
    }

    /// <summary>
    /// A window of Bastion's other than its main window, such as a file picker. UI
    /// Automation lists a window owned by the main window as the main window's child, and
    /// other windows of the process on the desktop, so both places are searched.
    /// </summary>
    public AutomationElement FindOwnedWindow(string className, TimeSpan? timeout = null)
    {
        return WaitFor(() => TryFindOwnedWindow(className), timeout, $"a {className} window from Bastion");
    }

    /// <summary>
    /// A window of that class from Bastion. The Windows App SDK's file pickers show their
    /// dialog from a process of Windows' own, so a window owned by Bastion's main window
    /// counts as well.
    /// </summary>
    public AutomationElement? TryFindOwnedWindow(string className)
    {
        AutomationElement? inside = Window.FindFirstChild(condition => condition.ByClassName(className));

        if (inside != null)
            return inside;

        IntPtr main = Window.Properties.NativeWindowHandle.ValueOrDefault;
        return automation.GetDesktop().FindAllChildren(condition => condition.ByClassName(className)).FirstOrDefault(window => window.Properties.ProcessId.ValueOrDefault == ProcessId || IsOwnedBy(window, main) || IsPickerHost(window));
    }

    public AutomationElement WaitFor(Func<AutomationElement?> find, TimeSpan? timeout, string what)
    {
        Stopwatch watch = Stopwatch.StartNew();
        TimeSpan limit = timeout ?? DefaultWait;

        while (true)
        {
            AutomationElement? element = null;

            try
            {
                element = find();
            }
            catch (COMException)
            {
                // The window was redrawing; ask again.
            }
            catch (ElementNotAvailableException)
            {
            }

            if (element != null)
                return element;

            if (application.HasExited)
                throw new StepFailedException($"Bastion closed while waiting for {what}.{CrashReport()}");

            if (watch.Elapsed > limit)
                throw new StepFailedException($"Waited {limit.TotalSeconds:0} s for {what}; it did not appear.");

            Thread.Sleep(PollInterval);
        }
    }

    public void WaitUntil(Func<bool> condition, TimeSpan timeout, string what)
    {
        WaitFor(() => SafeCheck(condition) ? Window : null, timeout, what);
    }

    /// <summary>
    /// Closes the window as a person would and waits for Bastion to exit. Closing the window
    /// leaves Bastion in the notification area, so when it is still running a moment later
    /// it is asked to quit as the setup program asks, through its close request.
    /// </summary>
    public void Close()
    {
        if (application.HasExited)
            return;

        log.Write("close Bastion");

        try
        {
            application.Close();
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or COMException or ElementNotAvailableException)
        {
            // It closed on its own in the meantime.
        }

        Stopwatch watch = Stopwatch.StartNew();

        while (!application.HasExited && watch.Elapsed < HideGrace)
        {
            Thread.Sleep(PollInterval);
        }

        bool asked = !application.HasExited && SendCloseRequest(true);

        while (!application.HasExited && watch.Elapsed < TimeSpan.FromSeconds(20))
        {
            Thread.Sleep(PollInterval);
        }

        if (asked)
            SendCloseRequest(false);

        if (!application.HasExited)
        {
            log.Write("Bastion did not close within 20 s; ending it");
            application.Kill();
        }
    }

    /// <summary>
    /// Gives the window a moment to show what the last action changed.
    /// </summary>
    public void Settle()
    {
        pace.Read();
    }

    /// <summary>
    /// Scrolls the control into the visible part of the screen: through UI Automation when
    /// it offers that, otherwise with the mouse wheel over the page, as a person would.
    /// </summary>
    public void BringIntoView(AutomationElement element)
    {
        try
        {
            if (element.Patterns.ScrollItem.TryGetPattern(out FlaUI.Core.Patterns.IScrollItemPattern? scroll))
                scroll.ScrollIntoView();
        }
        catch (COMException)
        {
            // Not every element can scroll; the wheel below can.
        }

        ScrollWithin(element);
        Rectangle visible = Rectangle.Intersect(Window.BoundingRectangle, System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? Window.BoundingRectangle);

        for (int turn = 0; turn < MaxWheelTurns; turn++)
        {
            Rectangle bounds = SafeBounds(element);

            int direction = bounds.IsEmpty ? 0 : ScrollDirection(visible, bounds);

            if (direction == 0)
                return;

            Mouse.MoveTo(new Point(visible.Left + (visible.Width * 2 / 3), visible.Top + (visible.Height / 2)));
            Mouse.Scroll(direction > 0 ? -WheelStep : WheelStep);
            Thread.Sleep(150);
        }
    }

    /// <summary>
    /// A person does not click through a notification that has just popped up over the
    /// window: it waits for it to go. Clicking a Bastion notification opens Bastion, which asks
    /// for administrator rights, and the UAC prompt then holds the screen for the rest of the run.
    /// </summary>
    private static bool HasAncestor(ITreeWalker walker, AutomationElement element, string ancestorId)
    {
        for (AutomationElement? parent = walker.GetParent(element); parent != null; parent = walker.GetParent(parent))
        {
            if (string.Equals(parent.Properties.AutomationId.ValueOrDefault, ancestorId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private IDisposable RawView()
    {
        CacheRequest rawView = new CacheRequest { TreeScope = TreeScope.Element, TreeFilter = TrueCondition.Default };
        rawView.Add(automation.PropertyLibrary.Element.AutomationId);
        return rawView.Activate();
    }

    private void ClickAt(Point point, string label)
    {
        WaitUntilUncovered(point, label);
        Mouse.MoveTo(point);
        Mouse.Click(MouseButton.Left);
    }

    private void WaitForDesktop(string label)
    {
        log.Write($"Windows refused the click on {label}; {InputDesktop.Describe()}; waiting for the desktop");
        Stopwatch watch = Stopwatch.StartNew();

        while (!InputDesktop.IsDefault() && watch.Elapsed < DesktopLimit)
            Thread.Sleep(PollInterval);
    }

    private void WaitUntilUncovered(Point point, string label)
    {
        Stopwatch watch = Stopwatch.StartNew();
        string? cover = CoverAt(point);

        if (cover == null)
            return;

        log.Write($"waiting for {cover} to move off {label}");

        while (cover != null)
        {
            if (watch.Elapsed > CoverLimit)
                throw new StepFailedException($"{label} stayed covered by {cover} for {CoverLimit.TotalSeconds:0} s.");

            DismissUpdatePrompt();
            Thread.Sleep(PollInterval);
            cover = CoverAt(point);
        }
    }

    /// <summary>
    /// Windows Update can ask the test machine to restart in a dialog that dims the whole
    /// screen and covers Bastion. A person would answer "Remind me later", or "OK" where the
    /// restart is already scheduled for outside active hours, or "Pick a time" for a feature
    /// update, closing Settings without picking one; and so does the runner. "OK" and "Pick a
    /// time" are pressed only in a window that also offers "Restart now", and that button is
    /// never pressed: nothing about the update or its settings changes.
    /// </summary>
    private void DismissUpdatePrompt()
    {
        try
        {
            foreach (AutomationElement window in automation.GetDesktop().FindAllChildren())
            {
                AutomationElement[] buttons = window.FindAllDescendants(condition => condition.ByControlType(ControlType.Button));

                bool offersRestart = ButtonNamed(buttons, RestartNow) != null;
                AutomationElement? answer = ButtonNamed(buttons, RemindMeLater) ?? (offersRestart ? ButtonNamed(buttons, Acknowledge) ?? ButtonNamed(buttons, PickATime) : null);

                if (answer == null || !answer.Patterns.Invoke.IsSupported)
                    continue;

                string name = answer.Properties.Name.ValueOrDefault ?? string.Empty;
                answer.Patterns.Invoke.Pattern.Invoke();
                log.Write($"answered Windows Update's restart prompt with '{name}'");
                Thread.Sleep(PollInterval);

                if (string.Equals(name, PickATime, StringComparison.Ordinal))
                    CloseSettings();

                return;
            }
        }
        catch (COMException)
        {
            // The prompt closed while it was being read.
        }
    }

    /// <summary>
    /// "Pick a time" only opens the Windows Update page of Settings, where nothing is chosen
    /// until a time is picked; the runner closes Settings again without picking one.
    /// </summary>
    private void CloseSettings()
    {
        Stopwatch watch = Stopwatch.StartNew();

        while (watch.Elapsed < SettingsLimit)
        {
            AutomationElement? settings = automation.GetDesktop().FindAllChildren(condition => condition.ByClassName(SettingsWindowClass)).FirstOrDefault(window => string.Equals(window.Properties.Name.ValueOrDefault, SettingsWindowName, StringComparison.Ordinal));

            if (settings != null && settings.Patterns.Window.TryGetPattern(out FlaUI.Core.Patterns.IWindowPattern? window))
            {
                window.Close();
                log.Write("closed Settings without picking a restart time");
                return;
            }

            Thread.Sleep(PollInterval);
        }
    }

    /// <summary>
    /// What lies at the point, when it is not part of Bastion: its window's name, class and
    /// program.
    /// </summary>
    private string? CoverAt(Point point)
    {
        AutomationElement element;

        try
        {
            element = automation.FromPoint(point);
        }
        catch (COMException)
        {
            return null;
        }

        int owner = element.Properties.ProcessId.ValueOrDefault;

        if (owner == 0 || owner == ProcessId)
            return null;

        string program;

        try
        {
            using Process process = Process.GetProcessById(owner);
            program = process.ProcessName;
        }
        catch (ArgumentException)
        {
            program = $"process {owner}";
        }

        return $"'{element.Properties.Name.ValueOrDefault}' ({element.Properties.ClassName.ValueOrDefault}, {program})";
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        try
        {
            Close();
        }
        finally
        {
            application.Dispose();
            automation.Dispose();
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Sets or clears Bastion's close request, as the setup program does: set to ask it to
    /// quit, cleared afterwards so the next start is not asked to close. False when there is
    /// no request to set, as with an older build that quits when its window closes.
    /// </summary>
    private static bool SendCloseRequest(bool set)
    {
        try
        {
            using EventWaitHandle request = EventWaitHandle.OpenExisting(CloseRequestName);
            return set ? request.Set() : request.Reset();
        }
        catch (Exception exception) when (exception is WaitHandleCannotBeOpenedException or UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts Bastion with the given arguments and waits for its window.
    /// </summary>
    private static bool IsOwnedBy(AutomationElement window, IntPtr owner)
    {
        IntPtr handle = window.Properties.NativeWindowHandle.ValueOrDefault;
        return owner != IntPtr.Zero && handle != IntPtr.Zero && PersonalNativeMethods.GetWindow(handle, PersonalNativeMethods.OwnerWindow) == owner;
    }

    private static AutomationElement? ButtonNamed(IEnumerable<AutomationElement> buttons, string name)
    {
        return buttons.FirstOrDefault(button => string.Equals(button.Properties.Name.ValueOrDefault, name, StringComparison.Ordinal));
    }

    private static bool IsPickerHost(AutomationElement window)
    {
        try
        {
            using Process process = Process.GetProcessById(window.Properties.ProcessId.ValueOrDefault);
            return string.Equals(process.ProcessName, PickerHostProcess, StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static BastionApp Start(string exePath, string arguments, Pace pace, RunLog log)
    {
        log.Write($"start Bastion {arguments}".TrimEnd());
        ProcessStartInfo start = new ProcessStartInfo(exePath, arguments) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exePath)! };
        return Open(Application.Launch(start), pace, log);
    }

    /// <summary>
    /// Takes over a Bastion something else started, such as the setup program or a
    /// bastion-tweaker: link, once its window is up.
    /// </summary>
    public static BastionApp Attach(int processId, Pace pace, RunLog log)
    {
        log.Write($"attach to Bastion, process {processId}");
        return Open(Application.Attach(processId), pace, log);
    }

    private static BastionApp Open(Application application, Pace pace, RunLog log)
    {
        UIA3Automation automation = new UIA3Automation();
        Window? window = application.GetMainWindow(automation, StartLimit);

        if (window == null)
        {
            application.Dispose();
            automation.Dispose();
            throw new StepFailedException($"Bastion showed no window within {StartLimit.TotalSeconds:0} s.");
        }

        BastionApp app = new BastionApp(application, automation, window, pace, log);
        app.Find("NavHome", StartLimit);
        app.DismissUpdatePrompt();
        window.SetForeground();

        // On a small screen part of the window, the Settings item with it, is off the
        // screen; a person would maximize it.
        if (window.Patterns.Window.TryGetPattern(out FlaUI.Core.Patterns.IWindowPattern? frame) && frame.CanMaximize.ValueOrDefault)
            frame.SetWindowVisualState(WindowVisualState.Maximized);

        pace.Read();
        return app;
    }

    /// <summary>
    /// What Bastion wrote about an exception it could not handle: its code and the first
    /// lines of its stack, or nothing when it left no report in the last ten minutes.
    /// </summary>
    public static string CrashReport()
    {
        string path = Path.Join(Machine.BastionInstall.DataFolder(), "crash.txt");

        if (!File.Exists(path) || File.GetLastWriteTimeUtc(path) < DateTime.UtcNow.AddMinutes(-10))
            return string.Empty;

        string[] lines = File.ReadAllLines(path);
        return " Bastion's crash report: " + string.Join(" | ", lines.Skip(1).Take(8).Select(line => line.Trim()));
    }

    public static string Describe(AutomationElement element)
    {
        string id = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
        string name = element.Properties.Name.ValueOrDefault ?? string.Empty;
        return id.Length > 0 && name.Length > 0 ? $"'{name}' ({id})" : id.Length > 0 ? $"'{id}'" : $"'{name}'";
    }

    /// <summary>
    /// An element inside a scrolled area of the page, such as a day low in the month grid, can
    /// be within the window yet hidden by that area: scroll the area until it shows.
    /// </summary>
    private void ScrollWithin(AutomationElement element)
    {
        try
        {
            AutomationElement? scroller = ScrollerOf(element);

            if (scroller == null)
                return;

            FlaUI.Core.Patterns.IScrollPattern scroll = scroller.Patterns.Scroll.Pattern;

            for (int turn = 0; turn < MaxWheelTurns; turn++)
            {
                Rectangle area = SafeBounds(scroller);
                Rectangle bounds = SafeBounds(element);

                int direction = area.IsEmpty || bounds.IsEmpty ? 0 : ScrollDirection(area, bounds);

                if (direction == 0)
                    return;

                scroll.Scroll(ScrollAmount.NoAmount, direction > 0 ? ScrollAmount.SmallIncrement : ScrollAmount.SmallDecrement);
                Thread.Sleep(PollInterval);
            }
        }
        catch (Exception exception) when (exception is COMException or ElementNotAvailableException or InvalidOperationException)
        {
            // The area may have closed meanwhile; the window-level scrolling still runs.
        }
    }

    /// <summary>
    /// Turns the wheel over the page while the element still reaches past the screen on
    /// that side, keeping each new text the element shows.
    /// </summary>
    private void WheelThrough(AutomationElement scope, Rectangle visible, List<string> seen, Func<Rectangle, bool> beyond, double step)
    {
        for (int turn = 0; turn < MaxWheelTurns; turn++)
        {
            Rectangle bounds = SafeBounds(scope);

            if (bounds.IsEmpty || !beyond(bounds))
                return;

            Mouse.MoveTo(new Point(visible.Left + (visible.Width * 2 / 3), visible.Top + (visible.Height / 2)));
            Mouse.Scroll(step);
            Thread.Sleep(150);
            seen.AddRange(Texts(scope).Where(text => !seen.Contains(text, StringComparer.Ordinal)).ToList());
        }
    }

    /// <summary>
    /// The nearest area around the element that scrolls up and down.
    /// </summary>
    private AutomationElement? ScrollerOf(AutomationElement element)
    {
        ITreeWalker walker = automation.TreeWalkerFactory.GetControlViewWalker();
        AutomationElement? scroller = walker.GetParent(element);

        while (scroller != null && !(scroller.Patterns.Scroll.TryGetPattern(out FlaUI.Core.Patterns.IScrollPattern? pattern) && pattern.VerticallyScrollable.ValueOrDefault))
            scroller = walker.GetParent(scroller);

        return scroller;
    }

    /// <summary>
    /// Which way to scroll to bring the element into the area: 1 down, -1 up, 0 when it is
    /// in view. An element taller than the area cannot be wholly in view, so its top is
    /// brought in and a read that scrolls on from there starts at its first row; scrolling on
    /// to its bottom would leave the first rows recycled by the list before they are read.
    /// </summary>
    private static int ScrollDirection(Rectangle area, Rectangle bounds)
    {
        if (bounds.Height > area.Height)
        {
            if (bounds.Top < area.Top)
                return -1;

            return bounds.Top >= area.Bottom ? 1 : 0;
        }

        if (bounds.Top >= area.Top && bounds.Bottom <= area.Bottom)
            return 0;

        return bounds.Bottom > area.Bottom ? 1 : -1;
    }

    private static Rectangle SafeBounds(AutomationElement element)
    {
        try
        {
            return element.BoundingRectangle;
        }
        catch (COMException)
        {
            return Rectangle.Empty;
        }
        catch (ElementNotAvailableException)
        {
            return Rectangle.Empty;
        }
    }

    private static bool SafeCheck(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (COMException)
        {
            return false;
        }
        catch (ElementNotAvailableException)
        {
            return false;
        }
        catch (PropertyNotSupportedException)
        {
            return false;
        }
    }
    #endregion
}
