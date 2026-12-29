using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One backup code in the item view: masked until Show is held, with a tick for "used"
/// and a Copy button while it is unused. Figma: Backup code row.
/// </summary>
public sealed partial class VaultBackupCodeViewModel : ObservableObject
{
    #region Constants
    public const string Mask = "••••–••••";
    #endregion

    #region Fields
    private readonly Action<VaultBackupCodeViewModel> copy;
    private readonly Func<VaultBackupCodeViewModel, bool, Task> markUsed;
    private readonly bool isReady;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string DisplayText { get; set; } = Mask;

    [ObservableProperty]
    public partial bool IsUsed { get; set; }
    #endregion

    #region Properties
    public VaultField Field { get; }

    public int Number { get; }

    public string UsedText { get; }

    /// <summary>
    /// The save that ticking or unticking the code started.
    /// </summary>
    public Task LastSave { get; private set; } = Task.CompletedTask;

    public bool CanCopy
    {
        get
        {
            return !IsUsed;
        }
    }
    #endregion

    public VaultBackupCodeViewModel(VaultField field, int number, string usedText, Action<VaultBackupCodeViewModel> copy, Func<VaultBackupCodeViewModel, bool, Task> markUsed)
    {
        Field = field;
        Number = number;
        UsedText = usedText;
        this.copy = copy;
        this.markUsed = markUsed;
        IsUsed = field.UsedAt != null;
        isReady = true;
    }

    #region Public Methods
    public void SetRevealed(bool revealed)
    {
        DisplayText = revealed ? Field.Value.Reveal() : Mask;
    }
    #endregion

    #region Private Methods
    [RelayCommand]
    private void Copy()
    {
        copy(this);
    }
    #endregion

    #region Partial Methods
    partial void OnIsUsedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanCopy));

        if (isReady)
            LastSave = markUsed(this, value);
    }
    #endregion
}
