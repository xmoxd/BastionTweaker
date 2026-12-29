using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Presentation.Enums;
using Bastion.Presentation.ViewModels;
using Bastion.Vault.Enums;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using Windows.System;

namespace Bastion.App.Views;

/// <summary>
/// The Vault page. The window is kept out of screen capture while it is shown. Dialogs
/// are opened from here and closed again if the vault locks while one is open.
/// </summary>
public sealed partial class VaultPage : Page
{
    #region Constants
    /// <summary>
    /// Below this width the list and the open item no longer fit side by side.
    /// </summary>
    private const double NarrowWidth = 840;
    #endregion

    #region Fields
    private ContentDialog? openDialog;
    #endregion

    #region Properties
    public VaultViewModel ViewModel { get; }
    #endregion

    public VaultPage()
    {
        ViewModel = App.GetService<VaultViewModel>();
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    #region Private Methods
    /// <summary>
    /// Shows a dialog over the page. Only one dialog can be open; a second one is ignored.
    /// </summary>
    private async Task<ContentDialogResult> ShowDialogAsync(ContentDialog dialog)
    {
        if (openDialog != null)
            return ContentDialogResult.None;

        dialog.XamlRoot = XamlRoot;
        openDialog = dialog;

        try
        {
            return await dialog.ShowAsync();
        }
        catch (COMException)
        {
            return ContentDialogResult.None;
        }
        finally
        {
            openDialog = null;
        }
    }

    private bool IsExportChoice()
    {
        return ViewModel.Settings.RestoreIndex == ViewModel.Settings.RestoreChoices.Count - 1;
    }
    #endregion

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.SetVisible(true);
        await ViewModel.LoadAsync();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        ViewModel.SetVisible(false);
        openDialog?.Hide();
    }
    #endregion

    #region Event Handlers
    private async void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(VaultViewModel.Screen))
            return;

        // Locking closes whatever dialog was open over the vault.
        if (openDialog != null && openDialog != RecoveryDialog)
            openDialog.Hide();

        if (ViewModel.Screen == VaultScreen.RecoveryUnlock && openDialog == null)
            await ShowDialogAsync(RecoveryDialog);
    }

    private void OnItemsSizeChanged(object sender, SizeChangedEventArgs e)
    {
        ViewModel.IsNarrow = e.NewSize.Width < NarrowWidth;
    }

    private void OnUnlockKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter)
            return;

        e.Handled = true;
        ViewModel.UnlockCommand.Execute(null);
    }

    private void OnAddItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem item && Enum.TryParse(item.Tag as string, out VaultItemType type))
            ViewModel.AddItemCommand.Execute(type);
    }

    private async void OnQuickAddClick(object sender, RoutedEventArgs e)
    {
        ViewModel.OpenQuickAddCommand.Execute(null);
        await ShowDialogAsync(QuickAddDialog);
    }

    private void OnQuickAddContinue(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        if (ViewModel.QuickAddText.Trim().Length == 0)
        {
            args.Cancel = true;
            return;
        }

        ViewModel.ContinueQuickAddCommand.Execute(null);
    }

    /// <summary>
    /// Selecting an item opens it. Selecting a folder opens or closes the folder and leaves
    /// the open item selected.
    /// </summary>
    private void OnItemSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ListView list = (ListView)sender;

        if (list.SelectedItem is VaultFolderRowViewModel folder)
        {
            list.SelectedItem = ViewModel.SelectedRow;
            ViewModel.ToggleFolder(folder);
            return;
        }

        VaultItemRowViewModel? row = list.SelectedItem as VaultItemRowViewModel;

        if (row != null && row != ViewModel.SelectedRow)
            ViewModel.SelectedRow = row;
    }

    private async void OnNewFolderClick(object sender, RoutedEventArgs e)
    {
        ViewModel.PrepareNewFolder(string.Empty);
        await ShowDialogAsync(FolderDialog);
    }

    private async void OnFolderPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.SaveFolderAsync();
        deferral.Complete();
    }

    private async void OnExportPlainClick(object sender, RoutedEventArgs e)
    {
        ViewModel.PreparePlainExport();

        if (await ShowDialogAsync(PlainExportDialog) == ContentDialogResult.Primary)
            await ViewModel.ExportPlainAsync();
    }

    private void OnGeneratePasswordClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Editor != null && ViewModel.Editor.GeneratedPassword.Length == 0)
            ViewModel.Editor.RegeneratePasswordCommand.Execute(null);
    }

    private void OnUseGeneratedPasswordClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Editor?.UseGeneratedPasswordCommand.Execute(null);
        PasswordGeneratorFlyout.Hide();
    }

    private void OnGenerateTokenClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Editor != null && ViewModel.Editor.GeneratedToken.Length == 0)
            ViewModel.Editor.RegenerateTokenCommand.Execute(null);
    }

    private void OnUseGeneratedTokenClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Editor?.UseGeneratedTokenCommand.Execute(null);
        TokenGeneratorFlyout.Hide();
    }

    private async void OnRecoveryNext(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        await ViewModel.UnlockWithRecoveryKeyCommand.ExecuteAsync(null);
        args.Cancel = ViewModel.Screen == VaultScreen.RecoveryUnlock;
        deferral.Complete();
    }

    private void OnRecoveryClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        if (ViewModel.Screen == VaultScreen.RecoveryUnlock)
            ViewModel.CancelRecoveryUnlockCommand.Execute(null);
    }

    private async void OnChangePasswordClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Settings.ClearDialog();
        await ShowDialogAsync(ChangePasswordDialog);
        ViewModel.Settings.ClearDialog();
    }

    private async void OnChangePasswordPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.Settings.ChangePasswordAsync();
        deferral.Complete();
    }

    private async void OnBackUpNowClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.Settings.BackUpNowAsync();
    }

    private async void OnRestoreClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Settings.ClearDialog();
        await ViewModel.Settings.PrepareRestoreAsync();
        await ShowDialogAsync(RestoreDialog);
        ViewModel.Settings.ClearDialog();
    }

    /// <summary>
    /// A backup is restored at once. "From an exported file" first asks for the file, then
    /// the dialog stays open for the export's password.
    /// </summary>
    private async void OnRestorePrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();

        if (IsExportChoice() && ViewModel.Settings.ImportFileName.Length > 0)
        {
            args.Cancel = !await ViewModel.Settings.ImportAsync();
        }
        else
        {
            bool done = await ViewModel.Settings.RestoreAsync();
            args.Cancel = !done || IsExportChoice();
        }

        deferral.Complete();
    }

    private async void OnExportClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Settings.ClearDialog();
        await ShowDialogAsync(ExportDialog);
        ViewModel.Settings.ClearDialog();
    }

    private async void OnExportPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        string? path = await ViewModel.Settings.ChooseExportFileAsync();
        args.Cancel = path == null || !await ViewModel.Settings.ExportAsync(path);
        deferral.Complete();
    }

    private async void OnImportClick(object sender, RoutedEventArgs e)
    {
        ViewModel.Settings.ClearDialog();

        if (await ViewModel.Settings.ChooseImportFileAsync())
            await ShowDialogAsync(ImportDialog);

        ViewModel.Settings.ClearDialog();
    }

    private async void OnImportPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.Settings.ImportAsync();
        deferral.Complete();
    }
    #endregion
}
