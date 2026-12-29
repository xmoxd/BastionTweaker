using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// Picks the vault list's template for a row: a folder or an item.
/// </summary>
public sealed partial class VaultRowTemplateSelector : DataTemplateSelector
{
    #region Properties
    public DataTemplate? FolderTemplate { get; set; }

    public DataTemplate? ItemTemplate { get; set; }
    #endregion

    #region Override Methods
    protected override DataTemplate? SelectTemplateCore(object item)
    {
        return item is VaultFolderRowViewModel ? FolderTemplate : ItemTemplate;
    }

    protected override DataTemplate? SelectTemplateCore(object item, DependencyObject container)
    {
        return SelectTemplateCore(item);
    }
    #endregion
}
