using System.Diagnostics;
using System.Globalization;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Reporting;
using Bastion.EndToEnd.Ui;
using Bastion.EndToEnd.Watch;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// Runs the steps in order, saving its place after each one. A step that needs a sign-out
/// or a restart ends the run with <see cref="WaitingExitCode"/> after asking for it in
/// status.json; the next start, at the next sign-in, carries on with the following step.
///
/// Flow per step: show the caption → run it within its time limit → take a picture →
/// record pass, fail or finding with the reason → rewrite the report.
/// </summary>
public static class Runner
{
    #region Constants
    public const int AllPassedExitCode = 0;
    public const int SomeFailedExitCode = 1;
    public const int WaitingExitCode = 10;
    #endregion

    #region Static Methods
    public static int Run(RunOptions options)
    {
        RunPaths paths = new RunPaths(options.Root);
        paths.Create();
        RunLog log = new RunLog(paths.LogPath);
        RunState state = RunState.Load(paths.StatePath) ?? new RunState { RunId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture), StartedUtc = DateTime.UtcNow };
        AppStrings strings = new AppStrings(Path.Join(paths.Spec, "Resources.resw"));
        Pace pace = new Pace(options.IsWatching);
        IReadOnlyList<E2EStep> steps = Suite.Create(options.Areas);
        string machine = MachineSnapshot.DescribeWindows();
        log.Write($"runner started: {steps.Count} steps, next {state.NextIndex + 1}, watch {pace.IsWatching}, {machine}");

        if (state.RunningIndex >= 0 && state.RunningIndex < steps.Count)
        {
            E2EStep cut = steps[state.RunningIndex];
            state.Results.Add(new StepResult(state.RunningIndex, cut.Id, cut.Area, cut.Title, StepOutcome.Failed, "The run was cut off during this step: the runner stopped or the machine restarted before it finished.", 0, null, DateTime.UtcNow));
            state.NextIndex = state.RunningIndex + 1;
            state.RunningIndex = -1;
            state.Save(paths.StatePath);
        }

        if (state.NextIndex == 0 && state.Results.Count == 0)
            MachineSnapshot.Write(Path.Join(paths.Results, "state-before.json"), paths.Work, Areas.TweakSteps.WatchedValues(paths));

        using Caption? caption = pace.IsWatching ? Caption.Start() : null;
        using StepContext context = new StepContext(paths, log, pace, strings, state, caption);

        for (int index = state.NextIndex; index < steps.Count; index++)
        {
            E2EStep step = steps[index];
            state.RunningIndex = index;
            state.Save(paths.StatePath);
            RunStatus.Write(paths, "running", null, step.Title, index + 1, steps.Count, state);
            log.Write($"--- step {index + 1}/{steps.Count} {step.Area}: {step.Title}");
            context.BeginStep($"{index + 1}/{steps.Count}  {step.Area}  ·  {step.Title}", step.Title, index + 1, steps.Count);

            StepResult result = Execute(step, index, context, paths, log);
            state.Results.Add(result);
            state.NextIndex = index + 1;
            state.RunningIndex = -1;
            state.Save(paths.StatePath);
            Report.Write(paths, state, steps.Count, machine);
            log.Write($"--- {result.Outcome} in {result.Seconds:0.0} s {result.Message}");

            if (step.Break != StepBreak.None)
            {
                context.CloseApp();
                string request = step.Break == StepBreak.SignOut ? "signout" : "restart";
                RunStatus.Write(paths, "waiting", request, step.Title, index + 1, steps.Count, state);
                log.Write($"waiting for a {request}");

                if (options.IsSelfManaged)
                    Perform(request, log);

                return WaitingExitCode;
            }
        }

        context.CloseApp();
        MachineSnapshot.Write(Path.Join(paths.Results, "state-after.json"), paths.Work, Areas.TweakSteps.WatchedValues(paths));
        Report.Write(paths, state, steps.Count, machine);
        RunStatus.Write(paths, "done", null, string.Empty, steps.Count, steps.Count, state);
        log.Write("run finished");

        // Without a host, the runner removes the automatic sign-in and its own task.
        if (options.IsSelfManaged)
            Shell.Run("powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", Path.Join(paths.Root, "tools", "Clear-E2EGuest.ps1"));

        return state.Results.Any(result => result.Outcome == StepOutcome.Failed) ? SomeFailedExitCode : AllPassedExitCode;
    }
    #endregion

    #region Private Methods
    private static StepResult Execute(E2EStep step, int index, StepContext context, RunPaths paths, RunLog log)
    {
        DateTime started = DateTime.UtcNow;
        Stopwatch watch = Stopwatch.StartNew();
        StepOutcome outcome;
        string message;

        try
        {
            Task body = Task.Run(() => step.Body(context));

            if (Task.WhenAny(body, Task.Delay(step.Limit)).GetAwaiter().GetResult() != body)
            {
                outcome = StepOutcome.Failed;
                message = $"The step did not finish within {step.Limit.TotalMinutes:0} minutes.";
                context.LogShownTexts();
                context.CloseApp();
            }
            else
            {
                body.GetAwaiter().GetResult();
                outcome = StepOutcome.Passed;
                message = string.Empty;
            }
        }
        catch (StepFailedException exception)
        {
            outcome = StepOutcome.Failed;
            message = exception.Message;
        }
        catch (FindingException exception)
        {
            outcome = StepOutcome.Finding;
            message = exception.Message;
        }
        catch (StepSkippedException exception)
        {
            outcome = StepOutcome.Skipped;
            message = exception.Message;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            outcome = StepOutcome.Failed;
            message = $"{exception.GetType().Name}: {exception.Message}";
            log.Write(exception.ToString());
        }

        string? picture = ScreenShots.Save(paths.Shots, $"{index + 1:000}-{step.Id}");

        // A failed step may leave a dialog or a half-finished page; the next step starts
        // from a fresh window.
        if (outcome == StepOutcome.Failed)
        {
            context.LogShownTexts();
            context.CloseApp();
        }

        return new StepResult(index, step.Id, step.Area, step.Title, outcome, Redaction.Apply(message), watch.Elapsed.TotalSeconds, picture, started);
    }

    /// <summary>
    /// Without a host script, the runner restarts or signs out the machine itself.
    /// </summary>
    private static void Perform(string request, RunLog log)
    {
        log.Write($"performing the {request} myself");

        if (string.Equals(request, "restart", StringComparison.Ordinal))
            Shell.Run("shutdown.exe", "/r", "/t", "5", "/c", "Bastion end-to-end tests: restart");
        else
            Shell.Run("shutdown.exe", "/l");
    }
    #endregion
}
