namespace Bastion.EndToEnd.Machine;

public sealed record ShellResult(int ExitCode, string Output, string Error);
