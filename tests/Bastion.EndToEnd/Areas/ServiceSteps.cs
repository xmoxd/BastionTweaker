using System.ServiceProcess;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Services, with three small test services the fixture runs: Alpha, Beta that depends on
/// Alpha, and one named like a catalog service Bastion recommends keeping. Every change is
/// made in the window and read back from the Service Control Manager.
/// </summary>
public static class ServiceSteps
{
    #region Constants
    public const string Area = "Services";
    public const string Alpha = "BastionE2EAlpha";
    public const string AlphaName = "Bastion E2E Alpha";
    private const string Beta = "BastionE2EBeta";
    private const string BetaName = "Bastion E2E Beta";
    // The catalog matches this service by name and recommends keeping it.
    private const string Keep = "FACEITService";
    private const string KeepName = "Bastion E2E Keep";
    private static readonly TimeSpan ListWait = TimeSpan.FromSeconds(30);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("services-install", Area, "Test services are listed with their start type and state", InstallServices),
            new E2EStep("services-start-type", Area, "Start type: Apply changes it, Discard leaves it", ChangeStartType),
            new E2EStep("services-start-stop", Area, "Start and Stop act on the service at once", StartAndStop),
            new E2EStep("services-dependent", Area, "A service another running service needs cannot be turned off or stopped", RefuseDependent),
            new E2EStep("services-keep", Area, "A Keep service asks first: Cancel changes nothing, confirming changes it", KeepConfirmation),
        ];
    }

    public static IReadOnlyList<E2EStep> CreateCleanup()
    {
        return [new E2EStep("services-remove", Area, "Removes the test services", RemoveServices)];
    }

    private static void RemoveAll()
    {
        foreach (string name in new[] { Beta, Alpha, Keep })
        {
            if (ServiceProbe.Exists(name))
                ServiceProbe.Remove(name);
        }
    }

    private static Task InstallServices(StepContext context)
    {
        RemoveAll();
        ServiceProbe.Install(Alpha, AlphaName, Fixtures.CommandLine(context.Paths, "service", "--name", Alpha), "demand", null);
        ServiceProbe.Install(Beta, BetaName, Fixtures.CommandLine(context.Paths, "service", "--name", Beta), "demand", Alpha);
        ServiceProbe.Install(Keep, KeepName, Fixtures.CommandLine(context.Paths, "service", "--name", Keep), "demand", null);

        BastionApp app = Open(context);

        foreach (string name in new[] { AlphaName, BetaName, KeepName })
        {
            ExpectListed(context, app, name);
            context.Equal(context.Text("Services_StartTypeManual"), app.SelectedOption(app.Find("ServiceStartType", name, ListWait)), $"{name} start type shown");
        }

        context.Equal(ServiceStartMode.Manual, ServiceProbe.StartType(Alpha), "Alpha's start type on the machine");
        return Task.CompletedTask;
    }

    private static void ExpectListed(StepContext context, BastionApp app, string name)
    {
        app.Find("ServiceStartType", name, ListWait);
        context.Pass($"{name} is listed");
    }

    private static BastionApp Open(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavServices");
        app.Type(app.Find("ServicesSearch", ListWait), "Bastion E2E");
        app.Settle();
        return app;
    }

    private static void Choose(StepContext context, BastionApp app, string name, string optionKey, bool mayBeRefused = false)
    {
        context.Note($"{name}: {context.Text(optionKey)}");
        app.Choose(app.Find("ServiceStartType", name, ListWait), context.Text(optionKey), mayBeRefused);
    }

    private static Task ChangeStartType(StepContext context)
    {
        BastionApp app = Open(context);
        Choose(context, app, AlphaName, "Services_StartTypeAutomatic");
        context.Equal(ServiceStartMode.Manual, ServiceProbe.StartType(Alpha), "Alpha before Apply");
        app.ClickId("ServicesApply");
        context.Eventually(() => ServiceProbe.StartType(Alpha) == ServiceStartMode.Automatic, TimeSpan.FromSeconds(20), "Alpha to be Automatic on the machine");

        Choose(context, app, AlphaName, "Services_StartTypeOff");
        app.ClickId("ServicesDiscard");
        app.Settle();
        context.Equal(ServiceStartMode.Automatic, ServiceProbe.StartType(Alpha), "Alpha after Discard");
        context.Equal(context.Text("Services_StartTypeAutomatic"), app.SelectedOption(app.Find("ServiceStartType", AlphaName, ListWait)), "Alpha shown after Discard");

        // Back as it was.
        Choose(context, app, AlphaName, "Services_StartTypeManual");
        app.ClickId("ServicesApply");
        context.Eventually(() => ServiceProbe.StartType(Alpha) == ServiceStartMode.Manual, TimeSpan.FromSeconds(20), "Alpha to be Manual again");
        context.CloseApp();
        return Task.CompletedTask;
    }

    /// <summary>
    /// Presses the row's Start or Stop button once it reads as expected and can be
    /// pressed, as a person would; the row is busy while Bastion refreshes the list.
    /// </summary>
    private static void PressStartStop(StepContext context, BastionApp app, string name, string labelKey)
    {
        string label = context.Text(labelKey);
        AutomationElement button = app.WaitFor(() => ReadyButton(app.Find("ServiceStartStop", name, ListWait), label), ListWait, $"the {label} button of {name}");
        app.Click(button);
    }

    private static AutomationElement? ReadyButton(AutomationElement button, string label)
    {
        return button.IsEnabled && string.Equals(button.Properties.Name.ValueOrDefault, label, StringComparison.Ordinal) ? button : null;
    }

    private static Task StartAndStop(StepContext context)
    {
        BastionApp app = Open(context);
        context.Note($"start {BetaName}");
        PressStartStop(context, app, BetaName, "Services_Start");
        context.Eventually(() => ServiceProbe.Status(Beta) == ServiceControllerStatus.Running, TimeSpan.FromSeconds(30), "Beta to run");
        context.Equal(ServiceControllerStatus.Running, ServiceProbe.Status(Alpha), "Alpha, which Beta depends on");

        context.Note($"stop {BetaName}");
        PressStartStop(context, app, BetaName, "Services_Stop");
        context.Eventually(() => ServiceProbe.Status(Beta) == ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30), "Beta to stop");

        context.Note($"stop {AlphaName}");
        PressStartStop(context, app, AlphaName, "Services_Stop");
        context.Eventually(() => ServiceProbe.Status(Alpha) == ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30), "Alpha to stop");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task RefuseDependent(StepContext context)
    {
        ServiceProbe.Start(Beta);
        ServiceProbe.WaitForStatus(Beta, ServiceControllerStatus.Running);
        BastionApp app = Open(context);

        Choose(context, app, AlphaName, "Services_StartTypeOff", true);
        app.FindText(context.Text("Services_NeededTurnOffTitle", AlphaName), TimeSpan.FromSeconds(10));
        context.Check(app.HasText(context.Text("Services_NeededMessage", BetaName)), "The refusal does not name Beta.");
        context.Equal(context.Text("Services_StartTypeManual"), app.SelectedOption(app.Find("ServiceStartType", AlphaName, ListWait)), "Alpha shown after the refusal");
        context.Equal(ServiceStartMode.Manual, ServiceProbe.StartType(Alpha), "Alpha on the machine after the refusal");

        context.Note($"stop {AlphaName} while {BetaName} runs");
        PressStartStop(context, app, AlphaName, "Services_Stop");
        app.FindText(context.Text("Services_NeededStopTitle", AlphaName), TimeSpan.FromSeconds(30));
        context.Equal(ServiceControllerStatus.Running, ServiceProbe.Status(Alpha), "Alpha after the refused stop");
        context.CloseApp();

        ServiceProbe.Stop(Beta);
        ServiceProbe.Stop(Alpha);
        return Task.CompletedTask;
    }

    private static Task KeepConfirmation(StepContext context)
    {
        BastionApp app = Open(context);

        Choose(context, app, KeepName, "Services_StartTypeOff");
        AppDialog dialog = app.WaitForDialog();
        context.Check(dialog.Shows(context.Text("Services_KeepStartTypeTitle", KeepName, context.Text("Services_StartTypeOff"))), "The Keep confirmation has the wrong title.");
        dialog.Cancel();
        app.Settle();
        context.Equal(context.Text("Services_StartTypeManual"), app.SelectedOption(app.Find("ServiceStartType", KeepName, ListWait)), "the Keep service shown after Cancel");
        context.Check(app.TryFind("ServicesApply") == null || !app.Find("ServicesApply").IsEnabled, "Cancel left a change waiting.");

        Choose(context, app, KeepName, "Services_StartTypeOff");
        app.WaitForDialog().Confirm();
        app.ClickId("ServicesApply");
        context.Eventually(() => ServiceProbe.StartType(Keep) == ServiceStartMode.Disabled, TimeSpan.FromSeconds(20), "the Keep service to be off on the machine");

        Choose(context, app, KeepName, "Services_StartTypeManual");
        app.WaitForDialog().Confirm();
        app.ClickId("ServicesApply");
        context.Eventually(() => ServiceProbe.StartType(Keep) == ServiceStartMode.Manual, TimeSpan.FromSeconds(20), "the Keep service to be Manual again");

        context.Note("start the Keep service, then stop it: Cancel first");
        PressStartStop(context, app, KeepName, "Services_Start");
        context.Eventually(() => ServiceProbe.Status(Keep) == ServiceControllerStatus.Running, TimeSpan.FromSeconds(30), "the Keep service to run");
        PressStartStop(context, app, KeepName, "Services_Stop");
        AppDialog stop = app.WaitForDialog();
        context.Check(stop.Shows(context.Text("Services_KeepStopTitle", KeepName)), "The stop confirmation has the wrong title.");
        stop.Cancel();
        app.Settle();
        context.Equal(ServiceControllerStatus.Running, ServiceProbe.Status(Keep), "the Keep service after Cancel");
        PressStartStop(context, app, KeepName, "Services_Stop");
        app.WaitForDialog().Confirm();
        context.Eventually(() => ServiceProbe.Status(Keep) == ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(30), "the Keep service to stop");
        context.CloseApp();
        return Task.CompletedTask;
    }

    private static Task RemoveServices(StepContext context)
    {
        RemoveAll();
        context.Check(!ServiceProbe.Exists(Alpha) && !ServiceProbe.Exists(Beta) && !ServiceProbe.Exists(Keep), "A test service is still installed.");
        context.Pass("the test services are removed");
        return Task.CompletedTask;
    }
    #endregion
}
