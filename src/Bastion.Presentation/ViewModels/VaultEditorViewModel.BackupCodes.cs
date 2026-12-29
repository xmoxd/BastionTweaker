using Bastion.Presentation.Constants;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Backup codes in the password form: "Add backup codes", or "Replace codes" once it has
/// some, opens a dialog where the codes are pasted or read from the text file they were
/// saved in. The new set is written when the item is saved, and the old set, if any, is
/// kept in the item's history. Figma: Vault - Add backup codes.
/// </summary>
public sealed partial class VaultEditorViewModel
{
    #region Constants
    /// <summary>
    /// A saved codes file is a few hundred bytes; anything far larger is not one.
    /// </summary>
    public const int CodesFileReadLimit = 64 * 1024;
    #endregion

    #region Fields
    private List<string>? newCodes;
    private int savedCodeCount;
    private string? codesFilePath;
    private string? codesFileToDelete;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string CodesText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CodesFoundText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool DeleteCodesFile { get; set; }

    [ObservableProperty]
    public partial string CodesError { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CodesDialogTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CodesIntro { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CodesButtonText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CodesSummary { get; set; } = string.Empty;

    /// <summary>
    /// True when the codes dialog is used on its own, from "Backup codes" in Add item or the
    /// button in the open item, and the item is saved as soon as the dialog closes.
    /// </summary>
    [ObservableProperty]
    public partial bool IsCodesOnly { get; set; }
    #endregion

    #region Properties
    /// <summary>
    /// Backup codes belong to an account, so only passwords have them.
    /// </summary>
    public bool CanHaveBackupCodes
    {
        get
        {
            return Type == VaultItemType.Password;
        }
    }

    /// <summary>
    /// The dialog asks for the account's name only when it creates the item.
    /// </summary>
    public bool ShowsCodesName
    {
        get
        {
            return IsCodesOnly && IsNew;
        }
    }

    /// <summary>
    /// True when the item will have backup codes once saved. An account kept only for its
    /// codes needs no password.
    /// </summary>
    public bool HasBackupCodes
    {
        get
        {
            return (newCodes?.Count ?? savedCodeCount) > 0;
        }
    }

    public bool HasCodesFile
    {
        get
        {
            return codesFilePath != null;
        }
    }

    public bool HasCodesError
    {
        get
        {
            return CodesError.Length > 0;
        }
    }

    public bool HasCodesSummary
    {
        get
        {
            return CodesSummary.Length > 0;
        }
    }

    /// <summary>
    /// The text file to delete once the item is saved, when the person ticked "Delete the
    /// text file after saving the codes".
    /// </summary>
    public string? CodesFileToDelete
    {
        get
        {
            return codesFileToDelete;
        }
    }

    /// <summary>
    /// The codes the form will save, or null when it leaves the item's codes as they are.
    /// </summary>
    public IReadOnlyList<string>? NewCodes
    {
        get
        {
            return newCodes;
        }
    }
    #endregion

    #region Public Methods
    /// <summary>
    /// Empties the dialog before it opens.
    /// </summary>
    public void PrepareBackupCodes()
    {
        string site = Title.Trim();
        CodesDialogTitle = site.Length == 0 ? formatter.GetString(StringKeys.VaultCodesDialogTitlePlain) : formatter.Format(StringKeys.VaultCodesDialogTitle, site);
        CodesIntro = site.Length == 0 ? formatter.GetString(StringKeys.VaultCodesIntroPlain) : formatter.Format(StringKeys.VaultCodesIntro, site);
        codesFilePath = null;
        CodesText = newCodes == null ? string.Empty : string.Join(Environment.NewLine, newCodes);
        DeleteCodesFile = false;
        CodesError = string.Empty;
        UpdateCodesFound();
        OnPropertyChanged(nameof(HasCodesFile));
    }

    /// <summary>
    /// Keeps the codes from the dialog for when the item is saved. False, with
    /// <see cref="CodesError"/> set, when there were none and the dialog stays open.
    /// </summary>
    public bool SaveBackupCodes()
    {
        List<string> codes = VaultBackupCodes.Parse(CodesText);

        if (codes.Count == 0)
        {
            CodesError = formatter.GetString(StringKeys.VaultCodesNoneFound);
            return false;
        }

        if (ShowsCodesName && string.IsNullOrWhiteSpace(Title))
        {
            CodesError = formatter.GetString(StringKeys.VaultCodesNeedsName);
            return false;
        }

        newCodes = codes;
        codesFileToDelete = DeleteCodesFile ? codesFilePath : null;
        CodesError = string.Empty;
        UpdateCodesButton();
        return true;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Reads the codes from the text file they were saved in.
    /// </summary>
    [RelayCommand]
    private async Task OpenCodesFileAsync()
    {
        string? path = await files.PickFileAsync();

        if (path == null)
            return;

        try
        {
            CodesText = await Task.Run(() =>
            {
                using Stream source = store.Storage.OpenOutsideFile(path);

                if (source.Length > CodesFileReadLimit)
                    throw new InvalidDataException();

                using StreamReader reader = new StreamReader(source, System.Text.Encoding.UTF8, true);
                return reader.ReadToEnd();
            });
            codesFilePath = path;
            CodesError = string.Empty;
        }
        catch (InvalidDataException)
        {
            CodesError = formatter.GetString(StringKeys.VaultCodesFileTooLarge);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            CodesError = formatter.Format(StringKeys.VaultFileCouldNotRead, exception.Message);
        }

        UpdateCodesFound();
        OnPropertyChanged(nameof(HasCodesFile));
    }

    private void LoadBackupCodes(VaultItem? item)
    {
        savedCodeCount = item == null ? 0 : VaultBackupCodes.Codes(item).Count;
        UpdateCodesButton();
    }

    private void ApplyBackupCodes(VaultItem item, DateTimeOffset now)
    {
        if (newCodes != null && CanHaveBackupCodes)
            VaultBackupCodes.Replace(item, newCodes, now);
    }

    private void UpdateCodesFound()
    {
        int count = VaultBackupCodes.Parse(CodesText).Count;

        if (count == 0)
        {
            CodesFoundText = string.Empty;
            return;
        }

        string found = formatter.FormatCount(count, StringKeys.VaultCodesFoundOne, StringKeys.VaultCodesFound);
        CodesFoundText = codesFilePath == null ? found : formatter.Format(StringKeys.VaultCodesFoundInFile, found, Path.GetFileName(codesFilePath));
    }

    private void UpdateCodesButton()
    {
        int count = newCodes?.Count ?? savedCodeCount;
        CodesButtonText = formatter.GetString(count == 0 ? StringKeys.VaultAddBackupCodes : StringKeys.VaultReplaceBackupCodes);

        if (newCodes != null)
        {
            CodesSummary = formatter.FormatCount(newCodes.Count, StringKeys.VaultCodesReadyOne, StringKeys.VaultCodesReady);
        }
        else
        {
            CodesSummary = savedCodeCount == 0 ? string.Empty : formatter.FormatCount(savedCodeCount, StringKeys.VaultCodesSavedOne, StringKeys.VaultCodesSaved);
        }
    }
    #endregion

    #region Partial Methods
    partial void OnCodesTextChanged(string value)
    {
        UpdateCodesFound();
    }

    partial void OnIsCodesOnlyChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowsCodesName));
    }

    partial void OnCodesErrorChanged(string value)
    {
        OnPropertyChanged(nameof(HasCodesError));
    }

    partial void OnCodesSummaryChanged(string value)
    {
        OnPropertyChanged(nameof(HasCodesSummary));
    }
    #endregion
}
