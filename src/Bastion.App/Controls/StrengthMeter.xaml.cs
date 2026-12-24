using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// How strong a new password looks: up to four segments and a word.
/// </summary>
public sealed partial class StrengthMeter : UserControl
{
    #region Constants
    private const int MaximumLevel = 4;
    #endregion

    #region Static Fields
    public static readonly DependencyProperty LevelProperty = DependencyProperty.Register(nameof(Level), typeof(int), typeof(StrengthMeter), new PropertyMetadata(0, OnLevelChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(StrengthMeter), new PropertyMetadata(string.Empty));
    #endregion

    #region Properties
    public int Level
    {
        get
        {
            return (int)GetValue(LevelProperty);
        }
        set
        {
            SetValue(LevelProperty, value);
        }
    }

    public string Text
    {
        get
        {
            return (string)GetValue(TextProperty);
        }
        set
        {
            SetValue(TextProperty, value);
        }
    }
    #endregion

    public StrengthMeter()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    #region Event Handlers
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        GoToLevel(this, Level);
    }
    #endregion

    #region Static Methods
    private static void OnLevelChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        GoToLevel((StrengthMeter)sender, (int)e.NewValue);
    }

    private static void GoToLevel(StrengthMeter meter, int level)
    {
        VisualStateManager.GoToState(meter, "Level" + Math.Clamp(level, 0, MaximumLevel).ToString(System.Globalization.CultureInfo.InvariantCulture), false);
    }
    #endregion
}
