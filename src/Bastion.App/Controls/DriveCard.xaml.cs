using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class DriveCard : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(DriveCardViewModel), typeof(DriveCard), new PropertyMetadata(null));
    #endregion

    #region Properties
    public DriveCardViewModel? Item
    {
        get
        {
            return (DriveCardViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public DriveCard()
    {
        InitializeComponent();
    }
}
