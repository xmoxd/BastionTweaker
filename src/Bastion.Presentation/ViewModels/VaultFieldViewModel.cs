using Bastion.Presentation.Interfaces;
using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One value in the item view. A secret shows a fixed row of dots, so its length is not
/// given away, and shows its value only while "Show" is held down. The value is turned
/// into text only for that moment and for copying; it stays in its byte buffer otherwise.
/// </summary>
public sealed partial class VaultFieldViewModel : ObservableObject, IRevealable
{
    #region Constants
    public const string Mask = "••••••••••••••••••••••••";
    #endregion

    #region Fields
    private readonly SecretText value;
    private readonly Action<VaultFieldViewModel> copy;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsRevealed { get; set; }

    [ObservableProperty]
    public partial string DisplayText { get; set; }
    #endregion

    #region Properties
    public string Label { get; }

    public bool IsSecret { get; }

    public bool IsMultiline { get; }

    public bool CanCopy { get; }

    public bool IsWide { get; }

    public IReadOnlyList<string> Chips { get; }

    public bool HasChips
    {
        get
        {
            return Chips.Count > 0;
        }
    }

    public SecretText Value
    {
        get
        {
            return value;
        }
    }
    #endregion

    public VaultFieldViewModel(string label, SecretText value, bool isSecret, bool isMultiline, bool canCopy, bool isWide, IReadOnlyList<string> chips, Action<VaultFieldViewModel> copy)
    {
        Label = label;
        this.value = value;
        IsSecret = isSecret;
        IsMultiline = isMultiline;
        CanCopy = canCopy;
        IsWide = isWide;
        Chips = chips;
        this.copy = copy;
        DisplayText = isSecret ? Mask : (chips.Count > 0 ? string.Empty : value.Reveal());
    }

    #region Public Methods
    /// <summary>
    /// Shows the value while "Show" is held down.
    /// </summary>
    public void BeginReveal()
    {
        if (!IsSecret || IsRevealed)
            return;

        DisplayText = value.Reveal();
        IsRevealed = true;
    }

    public void EndReveal()
    {
        if (!IsSecret || !IsRevealed)
            return;

        DisplayText = Mask;
        IsRevealed = false;
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private void Copy()
    {
        copy(this);
    }
    #endregion
}
