using Bastion.Presentation.Interfaces;
using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// An earlier value of a secret in the item's history, masked until "Show" is held.
/// </summary>
public sealed partial class VaultEarlierValueViewModel : ObservableObject, IRevealable
{
    #region Fields
    private readonly SecretText value;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string DisplayText { get; set; } = VaultFieldViewModel.Mask;
    #endregion

    #region Properties
    public string WhenText { get; }
    #endregion

    public VaultEarlierValueViewModel(SecretText value, string whenText)
    {
        this.value = value;
        WhenText = whenText;
    }

    #region Public Methods
    public void BeginReveal()
    {
        DisplayText = value.Reveal();
    }

    public void EndReveal()
    {
        DisplayText = VaultFieldViewModel.Mask;
    }
    #endregion
}
