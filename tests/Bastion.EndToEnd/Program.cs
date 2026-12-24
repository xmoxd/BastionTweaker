using Bastion.EndToEnd.Fixture;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Safety;

namespace Bastion.EndToEnd;

/// <summary>
/// Bastion.EndToEnd.exe run --root C:\BastionE2E [--fast] [--only Startup,Services] [--self-managed]
/// Bastion.EndToEnd.exe fixture &lt;mode&gt; ...
/// Bastion.EndToEnd.exe check
///
/// Every command first makes sure this is a disposable test machine set up for the tests,
/// and stops with <see cref="RefusedExitCode"/> otherwise, before anything is touched.
/// </summary>
public static class Program
{
    #region Constants
    public const int RefusedExitCode = 3;
    private const int UsageExitCode = 2;
    #endregion

    #region Static Methods
    [STAThread]
    public static int Main(string[] args)
    {
        string? refusal = RunGuard.FindReasonToRefuse();

        if (refusal != null)
        {
            Console.Error.WriteLine($"Bastion end-to-end tests refused to run: {refusal}");
            return RefusedExitCode;
        }

        if (args.Length == 0)
        {
            Console.Error.WriteLine("Usage: Bastion.EndToEnd.exe run|fixture|check ...");
            return UsageExitCode;
        }

        return args[0] switch
        {
            "check" => 0,
            "run" => Runner.Run(RunOptions.Parse(args[1..])),
            "fixture" => FixtureProgram.Run(args[1..]),
            _ => UsageExitCode,
        };
    }
    #endregion
}
