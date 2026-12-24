using Bastion.App.Services;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Bastion.App.Controls;

public sealed partial class StartupEntryRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(StartupEntryViewModel), typeof(StartupEntryRow), new PropertyMetadata(null, OnItemChanged));
    #endregion

    #region Fields
    private readonly ViewLifetime work;
    #endregion

    #region Properties
    public StartupEntryViewModel? Item
    {
        get
        {
            return (StartupEntryViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public StartupEntryRow()
    {
        InitializeComponent();
        work = PageWork.Attach(this, LoadIcon);
    }

    #region Private Methods
    /// <summary>
    /// Shows the program's own icon once it loads; until then, and when there is none,
    /// the generic glyph stays. Rows are recycled, so a late icon for another entry is
    /// dropped, and nothing loads while the row is off screen.
    /// </summary>
    private void LoadIcon()
    {
        AppIcon.Source = null;
        AppIcon.Visibility = Visibility.Collapsed;
        FallbackIcon.Visibility = Visibility.Visible;
        // Anything still loading for the row's last item is cancelled.
        work.Restart();
        StartupEntryViewModel? item = Item;

        if (item == null)
            return;

        if (!work.IsAlive)
            return;

        ExecutableIconLoader icons = App.GetService<ExecutableIconLoader>();
        _ = work.RunAsync(token => icons.LoadAsync(item.ExecutablePath, token), ShowIcon);
    }

    private void ShowIcon(ImageSource? icon)
    {
        if (icon == null)
            return;

        AppIcon.Source = icon;
        AppIcon.Visibility = Visibility.Visible;
        FallbackIcon.Visibility = Visibility.Collapsed;
    }
    #endregion

    #region Static Methods
    private static void OnItemChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((StartupEntryRow)sender).LoadIcon();
    }
    #endregion
}
