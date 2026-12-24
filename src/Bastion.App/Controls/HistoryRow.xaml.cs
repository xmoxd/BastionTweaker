using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class HistoryRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(HistoryRowViewModel), typeof(HistoryRow), new PropertyMetadata(null));
    #endregion

    #region Properties
    public HistoryRowViewModel? Item
    {
        get
        {
            return (HistoryRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public HistoryRow()
    {
        InitializeComponent();
    }
}
