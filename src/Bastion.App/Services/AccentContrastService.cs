using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI.ViewManagement;
using WindowsColor = Windows.UI.Color;

namespace Bastion.App.Services;

/// <summary>
/// Keeps every accent colour pair readable. It puts one set of brushes under WinUI's
/// accent resource keys at the top of the application's resources, where they win over
/// WinUI's theme dictionaries, and colours them from <see cref="AccentContrastSelector"/>
/// for the theme the window shows: at start, when the theme changes and when Windows'
/// accent colour changes. Colours come from Windows and from WinUI's own theme resources;
/// none is written here. With high contrast on at start nothing is added, so Windows'
/// colours stay; if it is turned on later, the brushes take Windows' high contrast colours.
///
/// The brushes cannot live in the Light and Dark theme dictionaries: WinUI copies brushes
/// from there, so changing them in place does not reach the controls.
/// </summary>
public sealed class AccentContrastService : IDisposable
{
    #region Constants
    private const string LightKey = "Light";
    private const string DarkKey = "Dark";
    private const string DefaultKey = "Default";
    private const string PageBackgroundKey = "SolidBackgroundFillColorBase";
    private const string CardBackgroundKey = "SolidBackgroundFillColorQuarternary";
    private const string HighContrastFillKey = "SystemColorHighlightColor";
    private const string HighContrastTextKey = "SystemColorHighlightTextColor";
    private const string HighContrastLinkKey = "SystemColorHotlightColor";
    private const double Opaque = 1.0;
    #endregion

    #region Static Fields
    private static readonly string[] buttonFillKeys = ["AccentFillColorDefaultBrush", "AccentButtonBackground", "RadioButtonOuterEllipseCheckedFill", "RadioButtonOuterEllipseCheckedStroke", "CheckBoxCheckBackgroundFillChecked", "CheckBoxCheckBackgroundStrokeChecked"];
    private static readonly string[] buttonHoverKeys = ["AccentFillColorSecondaryBrush", "AccentButtonBackgroundPointerOver", "RadioButtonOuterEllipseCheckedFillPointerOver", "RadioButtonOuterEllipseCheckedStrokePointerOver", "CheckBoxCheckBackgroundFillCheckedPointerOver", "CheckBoxCheckBackgroundStrokeCheckedPointerOver"];
    private static readonly string[] buttonPressedKeys = ["AccentFillColorTertiaryBrush", "AccentButtonBackgroundPressed", "RadioButtonOuterEllipseCheckedFillPressed", "RadioButtonOuterEllipseCheckedStrokePressed", "CheckBoxCheckBackgroundFillCheckedPressed", "CheckBoxCheckBackgroundStrokeCheckedPressed"];
    private static readonly string[] textOnAccentKeys = ["TextOnAccentFillColorPrimaryBrush", "AccentButtonForeground", "AccentButtonForegroundPointerOver", "AccentButtonForegroundPressed", "CheckBoxCheckGlyphForegroundChecked", "CheckBoxCheckGlyphForegroundCheckedPointerOver", "CheckBoxCheckGlyphForegroundCheckedPressed", "RadioButtonCheckGlyphFill", "RadioButtonCheckGlyphFillPointerOver", "RadioButtonCheckGlyphFillPressed"];
    private static readonly string[] toggleFillKeys = ["ToggleSwitchFillOn", "ToggleSwitchStrokeOn", "ToggleSwitchFillOnPointerOver", "ToggleSwitchStrokeOnPointerOver", "ToggleSwitchFillOnPressed", "ToggleSwitchStrokeOnPressed"];
    private static readonly string[] toggleKnobKeys = ["ToggleSwitchKnobFillOn", "ToggleSwitchKnobFillOnPointerOver", "ToggleSwitchKnobFillOnPressed"];
    private static readonly string[] indicatorKeys = ["NavigationViewSelectionIndicatorForeground"];

    // WinUI points these at the accent fill inside its own theme dictionaries, so they do
    // not follow the fill set here and are set themselves.
    private static readonly string[] progressKeys = ["ProgressBarForeground", "ProgressRingForegroundThemeBrush"];
    private static readonly string[] badgeFillKeys = ["InfoBadgeBackground"];
    private static readonly string[] badgeTextKeys = ["InfoBadgeForeground"];
    private static readonly string[] linkKeys = ["AccentTextFillColorPrimaryBrush", "AccentTextFillColorSecondaryBrush", "AccentTextFillColorTertiaryBrush", "HyperlinkButtonForeground", "HyperlinkButtonForegroundPointerOver", "HyperlinkButtonForegroundPressed", "HyperlinkForeground"];
    #endregion

    #region Fields
    private readonly UISettings settings = new UISettings();
    private readonly AccessibilitySettings accessibility = new AccessibilitySettings();
    private readonly SolidColorBrush buttonFill = new SolidColorBrush();
    private readonly SolidColorBrush buttonHover = new SolidColorBrush();
    private readonly SolidColorBrush buttonPressed = new SolidColorBrush();
    private readonly SolidColorBrush textOnAccent = new SolidColorBrush();
    private readonly SolidColorBrush toggleFill = new SolidColorBrush();
    private readonly SolidColorBrush toggleKnob = new SolidColorBrush();
    private readonly SolidColorBrush indicator = new SolidColorBrush();
    private readonly SolidColorBrush progressIndicator = new SolidColorBrush();
    private readonly SolidColorBrush link = new SolidColorBrush();
    private ResourceDictionary? resources;
    private FrameworkElement? root;
    private DispatcherQueue? dispatcher;
    private List<RgbColor> lightBackgrounds = [];
    private List<RgbColor> darkBackgrounds = [];
    #endregion

    #region Public Methods
    /// <summary>
    /// Adds the brushes to the application's resources. Call it on the UI thread before the
    /// first window is created.
    /// </summary>
    public void Start(ResourceDictionary resources)
    {
        if (accessibility.HighContrast)
            return;

        lightBackgrounds = ReadBackgrounds(resources, LightKey);
        darkBackgrounds = ReadBackgrounds(resources, DarkKey, DefaultKey);

        // Without WinUI's own page and card colours there is nothing to check against;
        // the accent stays as WinUI draws it.
        if (lightBackgrounds.Count == 0 || darkBackgrounds.Count == 0)
            return;

        this.resources = resources;
        dispatcher = DispatcherQueue.GetForCurrentThread();
        Add(buttonFillKeys, buttonFill);
        Add(buttonHoverKeys, buttonHover);
        Add(buttonPressedKeys, buttonPressed);
        Add(textOnAccentKeys, textOnAccent);
        Add(toggleFillKeys, toggleFill);
        Add(toggleKnobKeys, toggleKnob);
        Add(indicatorKeys, indicator);
        Add(progressKeys, progressIndicator);
        Add(badgeFillKeys, buttonFill);
        Add(badgeTextKeys, textOnAccent);
        Add(linkKeys, link);
        Update();
        // Windows raises this one for high contrast too; AccessibilitySettings' own event
        // is not available to desktop apps.
        settings.ColorValuesChanged += OnColorValuesChanged;
    }

    /// <summary>
    /// Follows the theme of the window's content, so the colours suit the theme it shows.
    /// </summary>
    public void Attach(FrameworkElement root)
    {
        if (resources == null)
            return;

        this.root = root;
        root.ActualThemeChanged += OnActualThemeChanged;
        Update();
    }
    #endregion

    #region Private Methods
    private void Add(string[] keys, SolidColorBrush brush)
    {
        foreach (string key in keys)
            resources![key] = brush;
    }

    private void Update()
    {
        if (accessibility.HighContrast)
        {
            ApplyHighContrast();
            return;
        }

        bool isDark = root?.ActualTheme == ElementTheme.Dark || (root == null && Application.Current.RequestedTheme == ApplicationTheme.Dark);
        AccentPalette palette = AccentContrastSelector.Select(ReadShades(), isDark, isDark ? darkBackgrounds : lightBackgrounds);

        Set(buttonFill, palette.ButtonFill, Opaque);
        Set(buttonHover, palette.ButtonFill, palette.ButtonHoverOpacity);
        Set(buttonPressed, palette.ButtonFill, palette.ButtonPressedOpacity);
        Set(textOnAccent, palette.TextOnAccent, Opaque);
        Set(toggleFill, palette.ToggleFill, Opaque);
        Set(toggleKnob, palette.ToggleKnob, Opaque);
        Set(indicator, palette.SelectionIndicator, Opaque);
        Set(progressIndicator, palette.ProgressIndicator, Opaque);
        Set(link, palette.Link, Opaque);
    }

    /// <summary>
    /// High contrast turned on while Bastion runs: the brushes take Windows' own high
    /// contrast colours, as WinUI's do.
    /// </summary>
    private void ApplyHighContrast()
    {
        WindowsColor? fill = FindSystemColor(HighContrastFillKey);
        WindowsColor? text = FindSystemColor(HighContrastTextKey);
        WindowsColor? hotlight = FindSystemColor(HighContrastLinkKey);

        if (fill == null || text == null || hotlight == null)
            return;

        foreach (SolidColorBrush brush in new[] { buttonFill, buttonHover, buttonPressed, toggleFill, indicator, progressIndicator })
            SetColor(brush, fill.Value);

        SetColor(textOnAccent, text.Value);
        SetColor(toggleKnob, text.Value);
        SetColor(link, hotlight.Value);
    }

    private WindowsColor? FindSystemColor(string key)
    {
        if (resources != null && resources.TryGetValue(key, out object? value) && value is WindowsColor color)
            return color;

        return null;
    }

    private AccentShades ReadShades()
    {
        RgbColor dark3 = ToRgb(settings.GetColorValue(UIColorType.AccentDark3));
        RgbColor dark2 = ToRgb(settings.GetColorValue(UIColorType.AccentDark2));
        RgbColor dark1 = ToRgb(settings.GetColorValue(UIColorType.AccentDark1));
        RgbColor accent = ToRgb(settings.GetColorValue(UIColorType.Accent));
        RgbColor light1 = ToRgb(settings.GetColorValue(UIColorType.AccentLight1));
        RgbColor light2 = ToRgb(settings.GetColorValue(UIColorType.AccentLight2));
        RgbColor light3 = ToRgb(settings.GetColorValue(UIColorType.AccentLight3));
        return new AccentShades(dark3, dark2, dark1, accent, light1, light2, light3);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        settings.ColorValuesChanged -= OnColorValuesChanged;

        if (root != null)
            root.ActualThemeChanged -= OnActualThemeChanged;
    }
    #endregion

    #region Event Handlers
    private void OnColorValuesChanged(UISettings sender, object args)
    {
        dispatcher?.TryEnqueue(Update);
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        Update();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The page and card colours of a theme, read from WinUI's own theme resources.
    /// </summary>
    private static List<RgbColor> ReadBackgrounds(ResourceDictionary resources, params string[] themeKeys)
    {
        List<RgbColor> backgrounds = [];

        foreach (string key in new[] { PageBackgroundKey, CardBackgroundKey })
        {
            WindowsColor? color = FindThemeColor(resources, themeKeys, key);

            if (color != null)
                backgrounds.Add(ToRgb(color.Value));
        }

        return backgrounds.Count == 2 ? backgrounds : [];
    }

    /// <summary>
    /// Looks a colour up in the theme dictionaries of the given dictionary and of every
    /// dictionary merged into it.
    /// </summary>
    private static WindowsColor? FindThemeColor(ResourceDictionary dictionary, string[] themeKeys, string key)
    {
        foreach (string themeKey in themeKeys)
        {
            if (dictionary.ThemeDictionaries.TryGetValue(themeKey, out object? theme) && theme is ResourceDictionary themeDictionary && themeDictionary.TryGetValue(key, out object? value) && value is WindowsColor color)
                return color;
        }

        foreach (ResourceDictionary merged in dictionary.MergedDictionaries)
        {
            WindowsColor? found = FindThemeColor(merged, themeKeys, key);

            if (found != null)
                return found;
        }

        return null;
    }

    private static void Set(SolidColorBrush brush, RgbColor color, double opacity)
    {
        brush.Color = WindowsColor.FromArgb(byte.MaxValue, color.R, color.G, color.B);
        brush.Opacity = opacity;
    }

    private static void SetColor(SolidColorBrush brush, WindowsColor color)
    {
        brush.Color = color;
        brush.Opacity = Opaque;
    }

    private static RgbColor ToRgb(WindowsColor color)
    {
        return new RgbColor(color.R, color.G, color.B);
    }
    #endregion
}
