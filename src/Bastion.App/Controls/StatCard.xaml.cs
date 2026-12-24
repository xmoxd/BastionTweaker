using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class StatCard : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(StatCardViewModel), typeof(StatCard), new PropertyMetadata(null));
    #endregion

    #region Properties
    public StatCardViewModel? Item
    {
        get
        {
            return (StatCardViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public StatCard()
    {
        InitializeComponent();
    }
}
