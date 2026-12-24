using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class TweakRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(TweakRowViewModel), typeof(TweakRow), new PropertyMetadata(null));
    #endregion

    #region Properties
    public TweakRowViewModel? Item
    {
        get
        {
            return (TweakRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public TweakRow()
    {
        InitializeComponent();
    }
}
