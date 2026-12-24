using Bastion.App.Services;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Bastion.App.Controls;

public sealed partial class AppRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(AppRowViewModel), typeof(AppRow), new PropertyMetadata(null, OnItemChanged));
    #endregion

    #region Fields
    private readonly ViewLifetime work;
    #endregion

    #region Properties
    public AppRowViewModel? Item
    {
        get
        {
            return (AppRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public AppRow()
    {
        InitializeComponent();
        work = PageWork.Attach(this, LoadIcon);
    }

    #region Private Methods
    /// <summary>
    /// Shows the app's own icon once it has loaded; until then, or when it has none, the
    /// generic glyph stays. A late icon for another item is dropped, and nothing loads
    /// while the row is off screen.
    /// </summary>
    private void LoadIcon()
    {
        AppIcon.Source = null;
        AppIcon.Visibility = Visibility.Collapsed;
        FallbackIcon.Visibility = Visibility.Visible;
        // Anything still loading for the row's last item is cancelled.
        work.Restart();
        AppRowViewModel? item = Item;

        if (item == null)
            return;

        if (!work.IsAlive)
            return;

        ExecutableIconLoader icons = App.GetService<ExecutableIconLoader>();
        _ = work.RunAsync(token => icons.LoadAsync(item.IconPath, token), ShowIcon);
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
        ((AppRow)sender).LoadIcon();
    }
    #endregion
}
