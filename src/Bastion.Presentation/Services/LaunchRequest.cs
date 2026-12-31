using System.Collections.Frozen;
using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Services;

/// <summary>
/// What a bastion-tweaker: link asks for. Windows starts "BastionTweaker.exe --link &lt;link&gt;" for
/// one, and a link can come from anywhere: a web page, a document, another program. So when
/// --link is among the arguments, every other argument is ignored, and from the link only
/// a page name from a fixed list is taken: bastion-tweaker:startup, with or without "//"
/// and a closing "/". Anything else, such as a path, a switch, an unknown name, odd
/// characters or a long text, opens Bastion at Home as usual and is not reported. Nothing
/// from a link reaches a file path, a command or a setting.
/// </summary>
public sealed class LaunchRequest
{
    #region Constants
    public const string LinkSwitch = "--link";

    /// <summary>
    /// The sign-in task's one word: start in the notification area without the window.
    /// </summary>
    public const string BackgroundSwitch = "--background";
    public const string Scheme = "bastion-tweaker:";
    public const int MaxLinkLength = 64;
    private const string Authority = "//";
    #endregion

    #region Static Fields
    private static readonly FrozenDictionary<string, AppPage> pages = new Dictionary<string, AppPage>(StringComparer.OrdinalIgnoreCase)
    {
        ["open"] = AppPage.Home,
        ["home"] = AppPage.Home,
        ["clean"] = AppPage.Clean,
        ["startup"] = AppPage.Startup,
        ["services"] = AppPage.Services,
        ["apps"] = AppPage.Apps,
        ["tweaks"] = AppPage.Tweaks,
        ["gaming"] = AppPage.Gaming,
        ["health"] = AppPage.Health,
        ["unlock"] = AppPage.Unlock,
        ["history"] = AppPage.History,
        ["vault"] = AppPage.Vault,
        ["subscriptions"] = AppPage.Subscriptions,
        ["settings"] = AppPage.Settings,
        ["builtinapps"] = AppPage.BuiltInApps,
        ["memory"] = AppPage.Memory
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    #endregion

    #region Properties
    /// <summary>
    /// True when Bastion was started from a link; then no other argument counts.
    /// </summary>
    public bool IsLink { get; }

    /// <summary>
    /// The page the link names, or null to open at Home.
    /// </summary>
    public AppPage? Page { get; }

    /// <summary>
    /// True when started with --background alone, as the sign-in task starts Bastion.
    /// </summary>
    public bool StartsHidden { get; }

    public static IReadOnlyCollection<string> PageNames
    {
        get
        {
            return pages.Keys;
        }
    }
    #endregion

    private LaunchRequest(bool isLink, AppPage? page, bool startsHidden)
    {
        IsLink = isLink;
        Page = page;
        StartsHidden = startsHidden;
    }

    #region Static Methods
    /// <summary>
    /// Reads the arguments after the program's own path.
    /// </summary>
    public static LaunchRequest Parse(IReadOnlyList<string> arguments)
    {
        int index = -1;

        for (int i = 0; i < arguments.Count; i++)
        {
            if (string.Equals(arguments[i], LinkSwitch, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
            return new LaunchRequest(false, null, arguments.Count == 1 && string.Equals(arguments[0], BackgroundSwitch, StringComparison.OrdinalIgnoreCase));

        // Windows passes exactly the switch and the quoted link. More arguments mean the
        // link broke out of its quotes, so none of it is trusted.
        if (index != 0 || arguments.Count != 2)
            return new LaunchRequest(true, null, false);

        return new LaunchRequest(true, ReadPage(arguments[1]), false);
    }

    /// <summary>
    /// Reads a whole command line, as a second copy of Bastion passes it to the one already
    /// running. A first word that is not a switch is the program's own path and is left
    /// out; the rest is read as <see cref="Parse"/> reads it.
    /// </summary>
    public static LaunchRequest ParseCommandLine(string? commandLine)
    {
        List<string> words = SplitCommandLine(commandLine ?? string.Empty);

        if (words.Count > 0 && !words[0].StartsWith("--", StringComparison.Ordinal))
            words.RemoveAt(0);

        return Parse(words);
    }

    /// <summary>
    /// Splits at spaces outside double quotes and drops the quotes. Nothing Bastion reads
    /// needs more of Windows' rules than that: a link with a quote in it is refused anyway.
    /// </summary>
    public static List<string> SplitCommandLine(string commandLine)
    {
        List<string> words = [];
        System.Text.StringBuilder word = new System.Text.StringBuilder();
        bool isQuoted = false;
        bool hasWord = false;

        foreach (char character in commandLine)
        {
            if (character == '"')
            {
                isQuoted = !isQuoted;
                hasWord = true;
                continue;
            }

            if (char.IsWhiteSpace(character) && !isQuoted)
            {
                if (hasWord)
                    words.Add(word.ToString());

                word.Clear();
                hasWord = false;
                continue;
            }

            word.Append(character);
            hasWord = true;
        }

        if (hasWord)
            words.Add(word.ToString());

        return words;
    }

    /// <summary>
    /// The page a link names, or null for anything that is not exactly a known name.
    /// </summary>
    public static AppPage? ReadPage(string? link)
    {
        if (string.IsNullOrEmpty(link) || link.Length > MaxLinkLength || !link.StartsWith(Scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        string name = link[Scheme.Length..];

        if (name.StartsWith(Authority, StringComparison.Ordinal))
            name = name[Authority.Length..];

        if (name.EndsWith('/'))
            name = name[..^1];

        if (name.Length == 0 || !name.All(char.IsAsciiLetter))
            return null;

        return pages.TryGetValue(name, out AppPage page) ? page : null;
    }
    #endregion
}
