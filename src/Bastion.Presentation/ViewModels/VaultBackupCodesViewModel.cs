using System.Collections.ObjectModel;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Backup codes box in a password's item view: how many are left, Show held down to
/// see them all, Copy next code, which skips used ones, and a warning when few are left.
/// Figma: Vault - Password item, backup codes; Vault - Backup codes running low.
/// </summary>
public sealed partial class VaultBackupCodesViewModel : ObservableObject, IRevealable
{
    #region Fields
    private readonly DisplayFormatter formatter;
    private readonly string siteName;
    private readonly Action<VaultField> copy;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string LeftText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsLow { get; set; }

    [ObservableProperty]
    public partial string LowText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsRevealed { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<VaultBackupCodeViewModel> Codes { get; } = [];

    public int Left
    {
        get
        {
            return Codes.Count(code => !code.IsUsed);
        }
    }

    public bool HasHint
    {
        get
        {
            return !IsLow;
        }
    }
    #endregion

    public VaultBackupCodesViewModel(IReadOnlyList<VaultField> fields, string siteName, DisplayFormatter formatter, Action<VaultField> copy, Func<VaultField, bool, Task> markUsed)
    {
        this.formatter = formatter;
        this.siteName = siteName;
        this.copy = copy;
        string usedText = formatter.GetString(StringKeys.VaultBackupCodeUsed);

        for (int index = 0; index < fields.Count; index++)
            Codes.Add(new VaultBackupCodeViewModel(fields[index], index + 1, usedText, code => copy(code.Field), (code, used) => OnMarkedAsync(code, used, markUsed)));

        UpdateCounts();
    }

    #region Public Methods
    public void BeginReveal()
    {
        IsRevealed = true;

        foreach (VaultBackupCodeViewModel code in Codes)
            code.SetRevealed(true);
    }

    public void EndReveal()
    {
        IsRevealed = false;

        foreach (VaultBackupCodeViewModel code in Codes)
            code.SetRevealed(false);
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Copies the first code that is not ticked as used.
    /// </summary>
    [RelayCommand]
    private void CopyNext()
    {
        VaultBackupCodeViewModel? next = Codes.FirstOrDefault(code => !code.IsUsed);

        if (next != null)
            copy(next.Field);
    }

    private async Task OnMarkedAsync(VaultBackupCodeViewModel code, bool used, Func<VaultField, bool, Task> markUsed)
    {
        UpdateCounts();
        await markUsed(code.Field, used);
    }

    private void UpdateCounts()
    {
        int left = Left;
        LeftText = formatter.Format(StringKeys.VaultBackupCodesLeft, left, Codes.Count);
        IsLow = VaultBackupCodes.IsLow(left, Codes.Count);
        LowText = left == 0 ? formatter.Format(StringKeys.VaultBackupCodesNoneLeft, siteName) : formatter.Format(StringKeys.VaultBackupCodesLow, left, siteName);
        CopyNextCommand.NotifyCanExecuteChanged();
    }
    #endregion

    #region Partial Methods
    partial void OnIsLowChanged(bool value)
    {
        OnPropertyChanged(nameof(HasHint));
    }
    #endregion
}
