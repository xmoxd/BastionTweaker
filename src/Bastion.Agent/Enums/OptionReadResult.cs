namespace Bastion.Agent.Enums;

/// <summary>
/// The outcome of offering one command-line option to <c>StorageOptions</c>.
/// </summary>
public enum OptionReadResult
{
    /// <summary>
    /// The option is not one of the storage options; the command handles it.
    /// </summary>
    NotRecognized,

    /// <summary>
    /// The option and its value were read.
    /// </summary>
    Read,

    /// <summary>
    /// The option is a storage option but its value is missing or not a path. The
    /// reason has been written to standard error.
    /// </summary>
    Invalid
}
