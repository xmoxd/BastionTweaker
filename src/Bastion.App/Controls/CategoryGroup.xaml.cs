using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class CategoryGroup : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(CategoryGroupViewModel), typeof(CategoryGroup), new PropertyMetadata(null));
    #endregion

    #region Properties
    public CategoryGroupViewModel? Item
    {
        get
        {
            return (CategoryGroupViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }
    #endregion

    public CategoryGroup()
    {
        InitializeComponent();
    }
}
