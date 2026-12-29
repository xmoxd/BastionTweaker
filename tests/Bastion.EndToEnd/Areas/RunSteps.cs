using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Safety;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// The checks every run starts with: this really is the disposable test machine, and the
/// Bastion under test still asks Windows for administrator rights, which the elevated
/// runner would otherwise hide.
/// </summary>
public static class RunSteps
{
    #region Constants
    public const string Area = "Run";
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("run-machine", Area, "The test machine is a virtual machine set up for the tests", CheckMachine),
            new E2EStep("run-manifest", Area, "The BastionTweaker.exe under test asks for administrator rights", CheckManifest),
        ];
    }

    private static Task CheckMachine(StepContext context)
    {
        context.Check(RunGuard.FindReasonToRefuse() == null, "The safety check refused this machine.");
        string? platform = VirtualMachineCheck.FindVirtualPlatform();
        context.Check(platform != null, "The firmware does not report a virtual platform.");
        context.Note($"virtual platform: {platform}; {MachineSnapshot.DescribeWindows()}");
        context.Check(File.Exists(context.Paths.AppExe), $"Bastion is not at {context.Paths.AppExe}.");
        return Task.CompletedTask;
    }

    private static Task CheckManifest(StepContext context)
    {
        string? manifest = ExeManifest.Read(context.Paths.AppExe);
        context.Check(manifest != null, "BastionTweaker.exe has no manifest built in.");
        context.Check(manifest!.Contains("level=\"requireAdministrator\"", StringComparison.Ordinal), "BastionTweaker.exe's manifest no longer asks for administrator rights (requireAdministrator).");
        context.Pass("the manifest built into BastionTweaker.exe asks for administrator rights");
        return Task.CompletedTask;
    }
    #endregion
}
