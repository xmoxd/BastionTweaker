using System.Globalization;
using System.Text;
using Bastion.Agent.Enums;

namespace Bastion.Agent.Commands;

/// <summary>
/// The options "scan storage" and "clean storage" share, each followed by a path and each
/// repeatable: "--build-root &lt;folder&gt;" and "--exclude &lt;path&gt;".
/// </summary>
public sealed class StorageOptions
{
    #region Constants
    public const string BuildRootOption = "--build-root";
    public const string ExcludeOption = "--exclude";
    private const string OptionPrefix = "--";
    #endregion

    #region Static Fields
    private static readonly CompositeFormat missingValueFormat = CompositeFormat.Parse("The option '{0}' needs a path after it.");
    private static readonly CompositeFormat invalidPathFormat = CompositeFormat.Parse("'{0}' given to '{1}' is not a valid path.");
    #endregion

    #region Properties
    public List<string> BuildRoots { get; } = [];

    public List<string> Exclusions { get; } = [];
    #endregion

    #region Public Methods
    /// <summary>
    /// Reads the option at <paramref name="index"/> and its value when it is one of the
    /// storage options, moving <paramref name="index"/> to the value.
    /// </summary>
    public OptionReadResult TryRead(IReadOnlyList<string> options, ref int index, TextWriter errorOutput)
    {
        string option = options[index];
        List<string>? target = null;

        if (string.Equals(option, BuildRootOption, StringComparison.OrdinalIgnoreCase))
            target = BuildRoots;

        if (string.Equals(option, ExcludeOption, StringComparison.OrdinalIgnoreCase))
            target = Exclusions;

        if (target == null)
            return OptionReadResult.NotRecognized;

        if (index + 1 >= options.Count || options[index + 1].StartsWith(OptionPrefix, StringComparison.Ordinal))
        {
            errorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, missingValueFormat, option));
            return OptionReadResult.Invalid;
        }

        string value = options[index + 1];

        if (!IsValidPath(value))
        {
            errorOutput.WriteLine(string.Format(CultureInfo.InvariantCulture, invalidPathFormat, value, option));
            return OptionReadResult.Invalid;
        }

        index++;
        target.Add(value);
        return OptionReadResult.Read;
    }
    #endregion

    #region Static Methods
    public static bool IsValidPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        try
        {
            Path.GetFullPath(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
        catch (NotSupportedException)
        {
            return false;
        }
        catch (PathTooLongException)
        {
            return false;
        }
    }
    #endregion
}
