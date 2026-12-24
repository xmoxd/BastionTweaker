using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class FindingRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(FindingRowViewModel), typeof(FindingRow), new PropertyMetadata(null));
    #endregion

    #region Properties
    public FindingRowViewModel? Item
    {
        get
        {
            return (FindingRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public FindingRow()
    {
        InitializeComponent();
    }
}
