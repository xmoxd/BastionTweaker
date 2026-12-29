using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The built-in Windows apps Bastion offers to remove, and the packages it never removes.
///
/// The removable list is the app list of winutil (config/appx.json, github.com/ChrisTitusTech/winutil),
/// MIT licence, copyright (c) 2022 CT Tech Group LLC; see THIRD-PARTY-NOTICES.md. Apps that
/// list holds but Windows or other apps depend on (Photos, Notepad, Paint, Calculator,
/// Snipping Tool and the Xbox Identity Provider) are never offered. Every entry is an exact
/// package name; nothing is matched by a pattern.
/// </summary>
public static class BuiltInAppCatalog
{
    #region Static Fields
    private static readonly List<BuiltInAppDefinition> removable =
    [
        new BuiltInAppDefinition("Clipchamp.Clipchamp", "Clipchamp", BuiltInAppGroup.SuggestedToRemove, "9P1J8S7CCWWT"),
        new BuiltInAppDefinition("Microsoft.BingNews", "Microsoft News", BuiltInAppGroup.SuggestedToRemove, "9WZDNCRFHVFW"),
        new BuiltInAppDefinition("Microsoft.MicrosoftSolitaireCollection", "Solitaire Collection", BuiltInAppGroup.SuggestedToRemove, null),
        new BuiltInAppDefinition("Microsoft.WindowsFeedbackHub", "Feedback Hub", BuiltInAppGroup.SuggestedToRemove, "9NBLGGH4R32N"),
        new BuiltInAppDefinition("Microsoft.GamingApp", "Xbox", BuiltInAppGroup.YourChoice, "9MV0B5HZVK9Z"),
        new BuiltInAppDefinition("Microsoft.YourPhone", "Phone Link", BuiltInAppGroup.YourChoice, "9NMPJ99VJBWV"),
        new BuiltInAppDefinition("Microsoft.GetHelp", "Get Help", BuiltInAppGroup.Other, "9PKDZBMV1H3T"),
        new BuiltInAppDefinition("Microsoft.OutlookForWindows", "Outlook for Windows", BuiltInAppGroup.Other, "9NRX63209R7B"),
        new BuiltInAppDefinition("MSTeams", "Microsoft Teams", BuiltInAppGroup.Other, "XP8BT8DW290MPQ"),
        new BuiltInAppDefinition("Microsoft.MicrosoftOfficeHub", "Microsoft 365", BuiltInAppGroup.Other, "9WZDNCRD29V9"),
        new BuiltInAppDefinition("Microsoft.ZuneMusic", "Media Player", BuiltInAppGroup.Other, "9WZDNCRFJ3PT"),
        new BuiltInAppDefinition("Microsoft.BingSearch", "Bing Search", BuiltInAppGroup.Other, "9NZBF4GT040C"),
        new BuiltInAppDefinition("MicrosoftCorporationII.QuickAssist", "Quick Assist", BuiltInAppGroup.Other, "9P7BP5VNWKX5"),
        new BuiltInAppDefinition("Microsoft.Windows.DevHome", "Dev Home", BuiltInAppGroup.Other, "9N8MHTPHNGVV"),
        new BuiltInAppDefinition("MicrosoftWindows.CrossDevice", "Mobile Devices", BuiltInAppGroup.Other, "9NTXGKQ8P7N0"),
        new BuiltInAppDefinition("Microsoft.Todos", "To Do", BuiltInAppGroup.Other, "9NBLGGH5R558"),
        new BuiltInAppDefinition("Microsoft.PowerAutomateDesktop", "Power Automate", BuiltInAppGroup.Other, "9NFTCH6J7FHV"),
        new BuiltInAppDefinition("Microsoft.MicrosoftStickyNotes", "Sticky Notes", BuiltInAppGroup.Other, "9NBLGGH4QGHW"),
        new BuiltInAppDefinition("Microsoft.WindowsSoundRecorder", "Sound Recorder", BuiltInAppGroup.Other, "9WZDNCRFHWKN"),
        new BuiltInAppDefinition("Microsoft.WindowsAlarms", "Clock", BuiltInAppGroup.Other, "9WZDNCRFJ3PR"),
        new BuiltInAppDefinition("Microsoft.Copilot", "Copilot", BuiltInAppGroup.Other, "9NHT9RB2F4HD"),
        new BuiltInAppDefinition("Microsoft.WindowsCamera", "Camera", BuiltInAppGroup.Other, "9WZDNCRFJBBG"),
        new BuiltInAppDefinition("Microsoft.BingWeather", "Weather", BuiltInAppGroup.Other, "9WZDNCRFJ3Q2"),
        new BuiltInAppDefinition("Microsoft.XboxGamingOverlay", "Xbox Game Bar", BuiltInAppGroup.Other, "9NZKPSTSNW4P"),
        new BuiltInAppDefinition("Microsoft.XboxSpeechToTextOverlay", "Xbox Speech To Text Overlay", BuiltInAppGroup.Other, null),
        new BuiltInAppDefinition("Microsoft.Xbox.TCUI", "Xbox TCUI", BuiltInAppGroup.Other, null),
        new BuiltInAppDefinition("Microsoft.StartExperiencesApp", "Start Experiences App", BuiltInAppGroup.Other, "9PC1H9VN18CM"),
        new BuiltInAppDefinition("Microsoft.ZuneVideo", "Movies & TV", BuiltInAppGroup.Other, "9WZDNCRFJ3P2")
    ];

    /// <summary>
    /// In the order the never-removed note names them: the first eight by name, the rest
    /// as a count.
    /// </summary>
    private static readonly List<ProtectedPackage> neverRemoved =
    [
        new ProtectedPackage("Microsoft.WindowsStore", "Microsoft Store"),
        new ProtectedPackage("Microsoft.MicrosoftEdge.Stable", "Edge"),
        new ProtectedPackage("Microsoft.Win32WebViewHost", "WebView2"),
        new ProtectedPackage("Microsoft.Windows.Photos", "Photos"),
        new ProtectedPackage("Microsoft.WindowsNotepad", "Notepad"),
        new ProtectedPackage("Microsoft.Paint", "Paint"),
        new ProtectedPackage("Microsoft.WindowsCalculator", "Calculator"),
        new ProtectedPackage("Microsoft.ScreenSketch", "Snipping Tool"),
        new ProtectedPackage("Microsoft.WindowsTerminal", "Windows Terminal"),
        new ProtectedPackage("Microsoft.DesktopAppInstaller", "App Installer"),
        new ProtectedPackage("Microsoft.StorePurchaseApp", "Store Purchase App"),
        new ProtectedPackage("Microsoft.VCLibs.140.00", "Visual C++ Runtime"),
        new ProtectedPackage("Microsoft.VCLibs.140.00.UWPDesktop", "Visual C++ Runtime for desktop apps"),
        new ProtectedPackage("Microsoft.UI.Xaml.2.8", "Windows UI Library"),
        new ProtectedPackage("Microsoft.NET.Native.Framework.2.2", ".NET Native Framework"),
        new ProtectedPackage("Microsoft.NET.Native.Runtime.2.2", ".NET Native Runtime"),
        new ProtectedPackage("Microsoft.Windows.ShellExperienceHost", "Windows Shell Experience"),
        new ProtectedPackage("Microsoft.Windows.StartMenuExperienceHost", "Start"),
        new ProtectedPackage("Microsoft.SecHealthUI", "Windows Security"),
        new ProtectedPackage("Microsoft.XboxIdentityProvider", "Xbox Identity Provider"),
        new ProtectedPackage("Microsoft.GamingServices", "Gaming Services"),
        new ProtectedPackage("Microsoft.Windows.CloudExperienceHost", "Windows sign-in and setup"),
        new ProtectedPackage("Microsoft.HEIFImageExtension", "HEIF Image Extensions"),
        new ProtectedPackage("Microsoft.WebMediaExtensions", "Web Media Extensions"),
        new ProtectedPackage("Microsoft.VP9VideoExtensions", "VP9 Video Extensions")
    ];
    #endregion

    #region Properties
    /// <summary>
    /// Every app offered, the suggested ones first, then the ones that are up to the person,
    /// then the rest.
    /// </summary>
    public static IReadOnlyList<BuiltInAppDefinition> Removable
    {
        get
        {
            return removable;
        }
    }

    public static IReadOnlyList<ProtectedPackage> NeverRemoved
    {
        get
        {
            return neverRemoved;
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// True for a package Bastion never removes. Names are compared exactly, ignoring case
    /// as Windows does.
    /// </summary>
    public static bool IsNeverRemoved(string packageName)
    {
        return neverRemoved.Any(package => string.Equals(package.PackageName, packageName, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The offered app with this exact package name, or null when Bastion does not offer it.
    /// </summary>
    public static BuiltInAppDefinition? Find(string packageName)
    {
        if (IsNeverRemoved(packageName))
            return null;

        return removable.FirstOrDefault(app => string.Equals(app.PackageName, packageName, StringComparison.OrdinalIgnoreCase));
    }
    #endregion
}
