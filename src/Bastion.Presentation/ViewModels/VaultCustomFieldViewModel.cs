using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// A custom field in the add and edit form: a name, a value, and whether the value is a
/// secret that is masked like a password.
/// </summary>
public sealed partial class VaultCustomFieldViewModel : ObservableObject
{
    #region Fields
    private readonly Action<VaultCustomFieldViewModel> remove;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Value { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsSecret { get; set; }
    #endregion

    public VaultCustomFieldViewModel(Action<VaultCustomFieldViewModel> remove)
    {
        this.remove = remove;
    }

    #region Private Methods
    [RelayCommand]
    private void Remove()
    {
        remove(this);
    }
    #endregion
}
