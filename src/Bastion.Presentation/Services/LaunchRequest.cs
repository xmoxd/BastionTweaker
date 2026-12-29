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
        ["settings"] = AppPage.Settings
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

    public static IReadOnlyCollection<string> PageNames
    {
        get
        {
            return pages.Keys;
        }
    }
    #endregion

    private LaunchRequest(bool isLink, AppPage? page)
    {
        IsLink = isLink;
        Page = page;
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
            return new LaunchRequest(false, null);

        // Windows passes exactly the switch and the quoted link. More arguments mean the
        // link broke out of its quotes, so none of it is trusted.
        if (index != 0 || arguments.Count != 2)
            return new LaunchRequest(true, null);

        return new LaunchRequest(true, ReadPage(arguments[1]));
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
