using System.Globalization;
using System.Management;
using System.Text.RegularExpressions;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Tweaks, every one from the catalog the app is built with. Turning one on must write the
/// catalog's values to Windows; turning it back must put back exactly what was there. The
/// three that need a restart are checked across a real restart. A tweak Windows put back
/// must show the banner, and "Apply again" must restore it. "Recommended for this PC" must
/// apply every Safe tweak. A tweak the newer Windows build does not take is reported as a
/// finding rather than failed.
/// </summary>
public static class TweakSteps
{
    #region Constants
    public const string Area = "Tweaks";
    public const string FileExtensions = "file-explorer.file-name-extensions";
    private const string BeforePrefix = "tweak.before.";
    private const string PowerKey = @"SYSTEM\CurrentControlSet\Control\Power";
    private const string RegistryValueKind = "registryValue";
    private const string PowerSettingKind = "powerSetting";
    private const string Separator = "\u001f";
    private static readonly TimeSpan ListWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ChangeWait = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan LongStep = TimeSpan.FromMinutes(20);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("tweaks-hidden", Area, "Smaller hibernation file and Turn off Widgets are listed only where Windows can take them", HiddenWhereUnavailable),
            new E2EStep("tweaks-each", Area, "Each tweak without a restart: on writes Windows' settings, off puts back what was there", EachTweak) { Limit = LongStep },
            new E2EStep("tweaks-restart-on", Area, "The three tweaks that need a restart are turned on, then Windows restarts", RestartTweaksOn) { Break = StepBreak.Restart },
            new E2EStep("tweaks-restart-after", Area, "After the restart they are still on; turned back, the old values return", RestartTweaksAfter),
            new E2EStep("tweaks-reset", Area, "A tweak Windows put back shows the banner; Apply again restores it", ResetByWindows),
            new E2EStep("tweaks-recommended", Area, "Recommended for this PC applies every Safe tweak, and each turns back", Recommended) { Limit = LongStep },
        ];
    }

    /// <summary>
    /// The registry values the catalog's tweaks change, for the before and after record.
    /// </summary>
    public static IEnumerable<(RegistryHive Hive, string Key, string Value)> WatchedValues(RunPaths paths)
    {
        return Catalog(paths).SelectMany(tweak => tweak.Operations).Where(operation => string.Equals(operation.Kind, RegistryValueKind, StringComparison.Ordinal)).Select(operation => (operation.Hive, operation.Target, operation.ValueName)).ToList();
    }

    public static IReadOnlyList<TweakSpec> Catalog(RunPaths paths)
    {
        return TweakSpec.Load(Path.Join(paths.Spec, "tweaks.json"));
    }

    /// <summary>
    /// Opens Tweaks and turns the tweak on or off with its toggle. Returns the message the
    /// page showed when the change was refused, or null.
    /// </summary>
    public static string? Switch(StepContext context, BastionApp app, TweakSpec tweak, bool on)
    {
        string name = context.Text(tweak.NameKey);
        AutomationElement toggle = app.Find("TweakToggle", name, ListWait);
        context.Note($"{(on ? "turn on" : "turn back")}: {name}");

        // A refused change leaves the toggle where it was and says why at the top of the
        // page, so either outcome ends the wait.
        if (app.IsOn(toggle) != on)
        {
            app.Click(toggle);
            app.WaitUntil(() => app.IsOn(toggle) == on || RefusalShown(context, app, name) != null, ChangeWait, $"{name} to turn {(on ? "on" : "off")} or a message saying why not");
        }

        app.WaitUntil(() => toggle.IsEnabled, ChangeWait, $"{name} to finish changing");
        app.Settle();
        return RefusalShown(context, app, name);
    }

    public static BastionApp Open(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavTweaks");
        app.Find("TweakToggle", ListWait);
        app.Settle();
        return app;
    }

    /// <summary>
    /// Every value the tweak changes, as it is on the machine now.
    /// </summary>
    public static IReadOnlyList<string> Read(TweakSpec tweak)
    {
        return tweak.Operations.Select(ReadOperation).ToList();
    }

    public static bool IsApplied(TweakSpec tweak)
    {
        return tweak.Operations.All(IsOperationApplied);
    }

    private static string ReadOperation(TweakOperation operation)
    {
        if (string.Equals(operation.Kind, PowerSettingKind, StringComparison.Ordinal))
            return RegistryProbe.Show(RegistryProbe.Read(RegistryHive.LocalMachine, PowerKey, "HiberFileType"));

        return RegistryProbe.Show(RegistryProbe.Read(operation.Hive, operation.Target, operation.ValueName));
    }

    private static bool IsOperationApplied(TweakOperation operation)
    {
        string value = ReadOperation(operation);

        if (string.Equals(operation.Kind, PowerSettingKind, StringComparison.Ordinal))
            return string.Equals(value, "1", StringComparison.Ordinal);

        // The fixed page file: "C:\pagefile.sys N N", the size worked out on the machine.
        if (operation.Applied.Contains("{pageFileMegabytes}", StringComparison.Ordinal))
            return Regex.IsMatch(value, @"^[A-Za-z]:\\pagefile\.sys (\d+) \1$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        return string.Equals(value, operation.Applied, StringComparison.Ordinal);
    }

    private static string? RefusalShown(StepContext context, BastionApp app, string name)
    {
        foreach (string key in new[] { "Tweaks_Failed", "Tweaks_NotOffered", "Tweaks_NoDesktopUser" })
        {
            string message = context.Text(key, name);

            if (app.HasText(message))
                return message;
        }

        return null;
    }

    private static string Describe(TweakSpec tweak, IReadOnlyList<string> values)
    {
        return string.Join(", ", tweak.Operations.Select((operation, index) => $"{(operation.ValueName.Length > 0 ? operation.ValueName : operation.Target)}={values[index]}"));
    }

    /// <summary>
    /// Turns each tweak on, checks Windows, reopens the page to see them still on, then turns
    /// each back and checks the old values returned.
    /// </summary>
    private static void ApplyAndTurnBack(StepContext context, IReadOnlyList<TweakSpec> tweaks, List<string> findings)
    {
        BastionApp app = Open(context);
        Dictionary<string, IReadOnlyList<string>> before = [];
        List<TweakSpec> applied = [];

        foreach (TweakSpec tweak in tweaks)
        {
            string name = context.Text(tweak.NameKey);

            if (app.TryFind("TweakToggle", name) == null)
            {
                context.Pass($"{name} is not offered on this machine, so it is not listed");
                continue;
            }

            // Windows may already have a tweak's values. Turning it back would then write
            // Windows' defaults rather than what the machine had, so it is left as it is.
            if (app.IsOn(app.Find("TweakToggle", name, ListWait)))
            {
                context.Pass($"{name} was already in place before the step: {Describe(tweak, Read(tweak))}; left as it is");
                continue;
            }

            before[tweak.Id] = Read(tweak);
            string? refusal = Switch(context, app, tweak, true);

            if (refusal != null)
            {
                findings.Add(refusal);
                continue;
            }

            context.Eventually(() => IsApplied(tweak), ChangeWait, $"{name} to be in place on the machine");
            context.Pass($"{name} on: {Describe(tweak, Read(tweak))}");
            applied.Add(tweak);
        }

        app = Open(context);

        foreach (TweakSpec tweak in applied)
        {
            string name = context.Text(tweak.NameKey);
            context.Check(app.IsOn(app.Find("TweakToggle", name, ListWait)), $"{name} is on on the machine but its toggle shows off after reopening Tweaks.");
        }

        foreach (TweakSpec tweak in applied)
        {
            string name = context.Text(tweak.NameKey);
            string? refusal = Switch(context, app, tweak, false);
            context.Check(refusal == null, $"Turning back {name} was refused: {refusal}");
            IReadOnlyList<string> expected = before[tweak.Id];
            context.Eventually(() => Read(tweak).SequenceEqual(expected), ChangeWait, $"{name}'s old values to return ({Describe(tweak, expected)})");
        }

        context.CloseApp();
    }

    /// <summary>
    /// The runner works out on its own whether the machine can hibernate and whether the
    /// Widgets policy can be written, and the page must list each tweak exactly when it can.
    /// </summary>
    private static Task HiddenWhereUnavailable(StepContext context)
    {
        BastionApp app = Open(context);
        (string Id, bool Available, string Reason)[] checks =
        [
            ("performance.reduced-hibernation-file", TweakAvailability.CanHibernate(), "the power manager reports hibernation and a hibernation file"),
            ("annoyances.widgets", TweakAvailability.CanWriteWidgetsPolicy(), "User Choice Protection is not running and the Widgets policy key opens for writing"),
        ];

        foreach ((string id, bool available, string reason) in checks)
        {
            TweakSpec? tweak = Catalog(context.Paths).FirstOrDefault(spec => string.Equals(spec.Id, id, StringComparison.Ordinal));
            context.Check(tweak != null, $"The catalog has no tweak {id}.");
            string name = context.Text(tweak!.NameKey);
            bool listed = app.TryFind("TweakToggle", name) != null;
            context.Check(listed == available, available ? $"{name} is hidden although {reason}." : $"{name} is listed although Windows cannot take it (not true here that {reason}).");
            context.Pass(available ? $"{name} is listed: {reason}" : $"{name} is hidden: it is not true here that {reason}");
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task EachTweak(StepContext context)
    {
        List<string> findings = [];
        ApplyAndTurnBack(context, Catalog(context.Paths).Where(tweak => !tweak.RequiresRestart).ToList(), findings);

        if (findings.Count > 0)
            context.Finding(string.Join(" ", findings));

        return Task.CompletedTask;
    }

    private static Task RestartTweaksOn(StepContext context)
    {
        BastionApp app = Open(context);
        List<string> findings = [];

        foreach (TweakSpec tweak in Catalog(context.Paths).Where(tweak => tweak.RequiresRestart))
        {
            string name = context.Text(tweak.NameKey);

            if (app.TryFind("TweakToggle", name) == null)
            {
                context.Pass($"{name} is not offered on this machine");
                continue;
            }

            context.Set(BeforePrefix + tweak.Id, string.Join(Separator, Read(tweak)));
            string? refusal = Switch(context, app, tweak, true);

            if (refusal != null)
            {
                findings.Add(refusal);
                context.Set(BeforePrefix + tweak.Id, string.Empty);
                continue;
            }

            context.Eventually(() => IsApplied(tweak), ChangeWait, $"{name} to be in place on the machine");
        }

        context.Check(app.HasText(context.Text("Tweaks_RestartNeeded")), "No tweak row says a restart is needed.");
        context.CloseApp();

        if (findings.Count > 0)
            context.Finding(string.Join(" ", findings));

        return Task.CompletedTask;
    }

    private static Task RestartTweaksAfter(StepContext context)
    {
        BastionApp app = Open(context);
        context.Check(!app.HasText(context.Text("Tweaks_ResetTitle_One")) && !app.Texts().Any(text => text.EndsWith(context.Text("Tweaks_ResetTitle", string.Empty).Trim(), StringComparison.Ordinal)), "After the restart, Tweaks says Windows reset tweaks Bastion had just applied.");

        foreach (TweakSpec tweak in Catalog(context.Paths).Where(tweak => tweak.RequiresRestart))
        {
            string? saved = context.TryGet(BeforePrefix + tweak.Id);
            string name = context.Text(tweak.NameKey);

            if (string.IsNullOrEmpty(saved))
                continue;

            context.Check(IsApplied(tweak), $"{name} is no longer in place after the restart: {Describe(tweak, Read(tweak))}");
            context.Check(app.IsOn(app.Find("TweakToggle", name, ListWait)), $"{name}'s toggle shows off after the restart.");

            if (tweak.Operations.Any(operation => operation.Applied.Contains("{pageFileMegabytes}", StringComparison.Ordinal)))
                CheckPageFileInUse(context, tweak);

            context.Pass($"{name} is still on after the restart");
            string? refusal = Switch(context, app, tweak, false);
            context.Check(refusal == null, $"Turning back {name} was refused: {refusal}");
            string[] expected = saved.Split(Separator);
            context.Eventually(() => Read(tweak).SequenceEqual(expected), ChangeWait, $"{name}'s old values to return ({Describe(tweak, expected)})");
        }

        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// After the restart Windows itself reports the fixed size the tweak wrote.
    /// </summary>
    private static void CheckPageFileInUse(StepContext context, TweakSpec tweak)
    {
        string value = Read(tweak)[0];
        Match match = Regex.Match(value, @" (\d+) \d+$", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        uint megabytes = uint.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        using ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT InitialSize, MaximumSize FROM Win32_PageFileSetting");
        List<(uint Initial, uint Maximum)> settings = searcher.Get().Cast<ManagementObject>().Select(setting => (Convert.ToUInt32(setting["InitialSize"], CultureInfo.InvariantCulture), Convert.ToUInt32(setting["MaximumSize"], CultureInfo.InvariantCulture))).ToList();
        context.Check(settings.Any(setting => setting.Initial == megabytes && setting.Maximum == megabytes), $"Windows does not report a {megabytes} MB fixed page file after the restart; it reports {string.Join(", ", settings.Select(setting => $"{setting.Initial}-{setting.Maximum} MB"))}.");
        context.Pass($"Windows uses a fixed {megabytes} MB page file");
    }

    private static Task ResetByWindows(StepContext context)
    {
        TweakSpec tweak = Catalog(context.Paths).First(candidate => string.Equals(candidate.Id, FileExtensions, StringComparison.Ordinal));
        TweakOperation operation = tweak.Operations[0];
        string name = context.Text(tweak.NameKey);
        IReadOnlyList<string> before = Read(tweak);

        BastionApp app = Open(context);
        context.Check(Switch(context, app, tweak, true) == null, $"{name} could not be turned on.");
        context.Eventually(() => IsApplied(tweak), ChangeWait, $"{name} to be in place");
        context.CloseApp();

        context.Note("Windows puts the setting back");
        RegistryProbe.Write(operation.Hive, operation.Target, operation.ValueName, 1, Microsoft.Win32.RegistryValueKind.DWord);

        app = Open(context);
        app.FindText(context.Text("Tweaks_ResetTitle_One"), ListWait);
        context.Pass("the banner says 1 tweak was reset by Windows");
        context.Check(!app.IsOn(app.Find("TweakToggle", name, ListWait)), $"{name}'s toggle shows on although Windows put it back.");
        app.ClickId("TweaksApplyAgain");
        context.Eventually(() => IsApplied(tweak), ChangeWait, $"Apply again to put {name} back in place");
        app.WaitUntil(() => !app.HasText(context.Text("Tweaks_ResetTitle_One")), ChangeWait, "the banner to close");
        app.WaitUntil(() => app.IsOn(app.Find("TweakToggle", name, ListWait)), ChangeWait, $"{name}'s toggle to show on");

        context.Check(Switch(context, app, tweak, false) == null, $"Turning back {name} was refused.");
        context.Eventually(() => Read(tweak).SequenceEqual(before), ChangeWait, $"{name}'s old value to return");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task Recommended(StepContext context)
    {
        List<TweakSpec> safe = Catalog(context.Paths).Where(tweak => string.Equals(tweak.Risk, "safe", StringComparison.Ordinal)).ToList();
        BastionApp app = Open(context);
        List<TweakSpec> listed = safe.Where(tweak => app.TryFind("TweakToggle", context.Text(tweak.NameKey)) != null).ToList();
        List<TweakSpec> offered = listed.Where(tweak => !app.IsOn(app.Find("TweakToggle", context.Text(tweak.NameKey)))).ToList();

        foreach (TweakSpec tweak in listed.Except(offered))
            context.Pass($"{context.Text(tweak.NameKey)} was already in place before the step; left as it is");

        Dictionary<string, IReadOnlyList<string>> before = offered.ToDictionary(tweak => tweak.Id, Read, StringComparer.Ordinal);
        List<string> findings = [];

        context.Note("Recommended for this PC");
        app.ClickId("TweaksRecommended");
        AppDialog dialog = app.WaitForDialog();
        context.Check(dialog.Shows(context.Strings.Start("Tweaks_RecommendedTitle")), $"The confirmation has the wrong title: {string.Join(" | ", dialog.Texts)}");

        foreach (TweakSpec tweak in offered)
            context.Check(dialog.Shows(context.Text(tweak.NameKey)), $"The confirmation does not list {context.Text(tweak.NameKey)}.");

        dialog.Confirm();
        app.WaitUntil(() => offered.All(tweak => app.IsOn(app.Find("TweakToggle", context.Text(tweak.NameKey))) || RefusalShown(context, app, context.Text(tweak.NameKey)) != null), LongStep / 4, "every tweak to be on or refused");
        app.Settle();

        foreach (TweakSpec tweak in offered)
        {
            string name = context.Text(tweak.NameKey);
            string? refusal = RefusalShown(context, app, name);

            if (refusal != null)
            {
                findings.Add(refusal);
                continue;
            }

            context.Eventually(() => IsApplied(tweak), ChangeWait, $"{name} to be in place");
        }

        app = Open(context);

        foreach (TweakSpec tweak in offered.Where(IsApplied))
        {
            string name = context.Text(tweak.NameKey);
            context.Check(app.IsOn(app.Find("TweakToggle", name, ListWait)), $"{name} was applied but shows off.");
            context.Check(Switch(context, app, tweak, false) == null, $"Turning back {name} was refused.");
            IReadOnlyList<string> expected = before[tweak.Id];
            context.Eventually(() => Read(tweak).SequenceEqual(expected), ChangeWait, $"{name}'s old values to return");
        }

        context.CloseApp();

        if (findings.Count > 0)
            context.Finding(string.Join(" ", findings));

        return Task.CompletedTask;
    }
    #endregion
}
