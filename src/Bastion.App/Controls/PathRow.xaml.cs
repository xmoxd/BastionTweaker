using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class PathRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(PathRowViewModel), typeof(PathRow), new PropertyMetadata(null));
    #endregion

    #region Properties
    public PathRowViewModel? Item
    {
        get
        {
            return (PathRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public PathRow()
    {
        InitializeComponent();
    }
}
