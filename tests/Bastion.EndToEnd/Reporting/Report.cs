using System.Globalization;
using System.Net;
using System.Text;
using Bastion.EndToEnd.Enums;
using Bastion.EndToEnd.Running;

namespace Bastion.EndToEnd.Reporting;

/// <summary>
/// Writes report.html, every step with its outcome, time and picture, and summary.txt,
/// the counts, what failed and why, and the findings. Both are rewritten after every step,
/// so a run that is cut off still has a report.
/// </summary>
public static class Report
{
    #region Static Methods
    public static void Write(RunPaths paths, RunState state, int total, string machine)
    {
        File.WriteAllText(Path.Join(paths.Results, "summary.txt"), Redaction.Apply(Summary(state, total, machine)));
        File.WriteAllText(Path.Join(paths.Results, "report.html"), Redaction.Apply(Html(state, total, machine)));
    }

    public static string Summary(RunState state, int total, string machine)
    {
        List<StepResult> results = state.Results;
        StringBuilder text = new StringBuilder();
        text.AppendLine(CultureInfo.InvariantCulture, $"Bastion end-to-end run {state.RunId}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Machine: {machine}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Steps run: {results.Count} of {total}");
        text.AppendLine(CultureInfo.InvariantCulture, $"Passed: {Count(results, StepOutcome.Passed)}  Failed: {Count(results, StepOutcome.Failed)}  Findings: {Count(results, StepOutcome.Finding)}  Skipped: {Count(results, StepOutcome.Skipped)}");
        AppendList(text, "Failed", results.Where(result => result.Outcome == StepOutcome.Failed));
        AppendList(text, "Findings", results.Where(result => result.Outcome == StepOutcome.Finding));
        text.AppendLine();
        text.AppendLine("Report: report.html, pictures in shots, log in runner.log.");
        return text.ToString();
    }
    #endregion

    #region Private Methods
    private static void AppendList(StringBuilder text, string heading, IEnumerable<StepResult> results)
    {
        List<StepResult> listed = results.ToList();

        if (listed.Count == 0)
            return;

        text.AppendLine();
        text.AppendLine(CultureInfo.InvariantCulture, $"{heading}:");

        foreach (StepResult result in listed)
        {
            text.AppendLine(CultureInfo.InvariantCulture, $"  {result.Index + 1,3}. {result.Area} - {result.Title}");
            text.AppendLine(CultureInfo.InvariantCulture, $"       {result.Message}");
        }
    }

    private static string Html(RunState state, int total, string machine)
    {
        StringBuilder html = new StringBuilder();
        html.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Bastion end-to-end report</title>");
        html.AppendLine("<style>body{font-family:Segoe UI,sans-serif;margin:24px;color:#1b1b1b}table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #ddd;padding:6px 8px;text-align:left;vertical-align:top}th{background:#f3f3f3}.Passed{color:#0f7b0f}.Failed{color:#c42b1c;font-weight:600}.Finding{color:#9d5d00;font-weight:600}.Skipped{color:#616161}img{width:200px;border:1px solid #ccc}pre{white-space:pre-wrap;margin:0}</style></head><body>");
        html.AppendLine(CultureInfo.InvariantCulture, $"<h1>Bastion end-to-end run {Encode(state.RunId)}</h1>");
        html.AppendLine(CultureInfo.InvariantCulture, $"<p>{Encode(machine)}<br>Started {state.StartedUtc:yyyy-MM-dd HH:mm} UTC. {state.Results.Count} of {total} steps run: {Count(state.Results, StepOutcome.Passed)} passed, {Count(state.Results, StepOutcome.Failed)} failed, {Count(state.Results, StepOutcome.Finding)} findings, {Count(state.Results, StepOutcome.Skipped)} skipped.</p>");
        html.AppendLine("<p>Machine state before and after the run: <a href=\"state-before.json\">state-before.json</a>, <a href=\"state-after.json\">state-after.json</a>. Log: <a href=\"runner.log\">runner.log</a>.</p>");
        html.AppendLine("<table><tr><th>#</th><th>Area</th><th>Step</th><th>Result</th><th>Time</th><th>Details</th><th>Screen</th></tr>");

        foreach (StepResult result in state.Results)
        {
            string picture = result.Screenshot == null ? string.Empty : $"<a href=\"shots/{Encode(Path.GetFileName(result.Screenshot))}\"><img src=\"shots/{Encode(Path.GetFileName(result.Screenshot))}\" alt=\"\"></a>";
            html.AppendLine(CultureInfo.InvariantCulture, $"<tr><td>{result.Index + 1}</td><td>{Encode(result.Area)}</td><td>{Encode(result.Title)}</td><td class=\"{result.Outcome}\">{result.Outcome}</td><td>{result.Seconds:0.0} s</td><td><pre>{Encode(result.Message)}</pre></td><td>{picture}</td></tr>");
        }

        html.AppendLine("</table></body></html>");
        return html.ToString();
    }

    private static int Count(IEnumerable<StepResult> results, StepOutcome outcome)
    {
        return results.Count(result => result.Outcome == outcome);
    }

    private static string Encode(string text)
    {
        return WebUtility.HtmlEncode(text);
    }
    #endregion
}
