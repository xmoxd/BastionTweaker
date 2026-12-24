using Bastion.Core.Enums;

namespace Bastion.Core.Services;

/// <summary>
/// Reads Bastion.Background's command line. It accepts exactly one of four fixed words,
/// spelled exactly, and nothing else: no paths, no options and no second argument, so
/// nothing a scheduled task or another program passes can point it somewhere.
/// </summary>
public static class BackgroundCommandLine
{
    #region Constants
    public const string SignIn = "sign-in";
    public const string Weekly = "weekly";
    public const string Notify = "notify";
    public const string GameWatch = "game-watch";
    #endregion

    #region Static Methods
    public static BackgroundCommand? Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count != 1)
            return null;

        return arguments[0] switch
        {
            SignIn => BackgroundCommand.SignIn,
            Weekly => BackgroundCommand.Weekly,
            Notify => BackgroundCommand.Notify,
            GameWatch => BackgroundCommand.GameWatch,
            _ => null
        };
    }

    public static string Format(BackgroundCommand command)
    {
        return command switch
        {
            BackgroundCommand.SignIn => SignIn,
            BackgroundCommand.Weekly => Weekly,
            BackgroundCommand.GameWatch => GameWatch,
            _ => Notify
        };
    }
    #endregion
}
