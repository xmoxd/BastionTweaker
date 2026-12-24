namespace Bastion.EndToEnd.Running;

/// <summary>
/// The runner's command line: run --root &lt;folder&gt; [--fast] [--only area,area]
/// [--self-managed]. Self-managed runs restart or sign out the machine themselves; under
/// the host script, the host does it.
/// </summary>
public sealed class RunOptions
{
    #region Properties
    public string Root { get; private set; } = @"C:\BastionE2E";

    public bool IsWatching { get; private set; } = true;

    public bool IsSelfManaged { get; private set; }

    public IReadOnlySet<string> Areas { get; private set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Static Methods
    public static RunOptions Parse(IReadOnlyList<string> arguments)
    {
        RunOptions options = new RunOptions();

        for (int index = 0; index < arguments.Count; index++)
        {
            switch (arguments[index])
            {
                case "--root":
                    options.Root = arguments[++index];
                    break;
                case "--fast":
                    options.IsWatching = false;
                    break;
                case "--self-managed":
                    options.IsSelfManaged = true;
                    break;
                case "--only":
                    options.Areas = arguments[++index].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    break;
                default:
                    throw new ArgumentException($"Unknown option {arguments[index]}.");
            }
        }

        return options;
    }
    #endregion
}
