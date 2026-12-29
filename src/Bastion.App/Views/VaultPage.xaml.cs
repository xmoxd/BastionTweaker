using System.ComponentModel;
using System.Runtime.InteropServices;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using Bastion.Vault.Enums;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;
using DispatcherQueueTimer = Microsoft.UI.Dispatching.DispatcherQueueTimer;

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

    /// <summary>
    /// How long something dragged has to stay over a closed folder before it opens.
    /// </summary>
    private const int OpenWhileDraggingMilliseconds = 800;
    #endregion

    #region Fields
    private ContentDialog? openDialog;
    private object? draggedRow;
    private VaultFolderRowViewModel? dropFolder;
    private VaultFolderRowViewModel? folderToOpen;
    private DispatcherQueueTimer? openTimer;
    #endregion

    #region Properties
    public VaultViewModel ViewModel { get; }
    #endregion

    public VaultPage()
    {
        ViewModel = App.GetService<VaultViewModel>();
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.FolderDialogRequested += OnFolderDialogRequested;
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

    /// <summary>
    /// Turns a menu from the view model into a MenuFlyout. Figma: Context menu item.
    /// </summary>
    private MenuFlyout BuildMenu(IReadOnlyList<VaultMenuEntry> entries)
    {
        MenuFlyout menu = new MenuFlyout { MenuFlyoutPresenterStyle = (Style)Resources["VaultMenuPresenterStyle"], ShouldConstrainToRootBounds = true };

        foreach (MenuFlyoutItemBase item in BuildItems(entries))
            menu.Items.Add(item);

        return menu;
    }

    private bool IsExportChoice()
    {
        return ViewModel.Settings.RestoreIndex == ViewModel.Settings.RestoreChoices.Count - 1;
    }

    /// <summary>
    /// Outlines the folder a drop would go into, and only that one.
    /// </summary>
    private void ShowDropTarget(VaultFolderRowViewModel? folder)
    {
        if (dropFolder == folder)
            return;

        if (dropFolder != null)
            dropFolder.IsDropTarget = false;

        dropFolder = folder;

        if (folder != null)
            folder.IsDropTarget = true;
    }

    /// <summary>
    /// Opens a closed folder once something dragged has stayed over it for a moment, so a
    /// folder inside it can be reached.
    /// </summary>
    private void WaitToOpen(VaultFolderRowViewModel? folder)
    {
        if (folderToOpen == folder)
            return;

        folderToOpen = folder;
        openTimer?.Stop();

        if (folder == null || folder.IsOpen)
            return;

        if (openTimer == null)
        {
            openTimer = DispatcherQueue.CreateTimer();
            openTimer.Interval = TimeSpan.FromMilliseconds(OpenWhileDraggingMilliseconds);
            openTimer.IsRepeating = false;
            openTimer.Tick += OnOpenTimerTick;
        }

        openTimer.Start();
    }

    private void EndDrag()
    {
        draggedRow = null;
        ShowDropTarget(null);
        WaitToOpen(null);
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

    private async void OnFolderDialogRequested(object? sender, EventArgs e)
    {
        await ShowDialogAsync(FolderDialog);
    }

    /// <summary>
    /// Right-clicking, or Shift+F10, shows the folder menu, the item menu, or the list menu
    /// for the empty space. Figma: Folder, Item and List right-click menu.
    /// </summary>
    private void OnListContextRequested(UIElement sender, ContextRequestedEventArgs e)
    {
        ListView list = (ListView)sender;
        object? row = RowAt(list, e.OriginalSource as DependencyObject);
        IReadOnlyList<VaultMenuEntry> entries = row switch
        {
            VaultFolderRowViewModel folder => ViewModel.FolderMenu(folder),
            VaultItemRowViewModel item => ViewModel.ItemMenu(item),
            _ => ViewModel.ListMenu()
        };
        MenuFlyout menu = BuildMenu(entries);
        e.Handled = true;

        if (e.TryGetPosition(list, out Point point))
        {
            menu.ShowAt(list, new FlyoutShowOptions { Position = point });
        }
        else
        {
            menu.ShowAt(e.OriginalSource as FrameworkElement ?? list);
        }
    }

    /// <summary>
    /// The shortcuts the menus show run their command for the row that has the focus.
    /// </summary>
    private async void OnListKeyDown(object sender, KeyRoutedEventArgs e)
    {
        bool control = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        bool shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        VaultMenuShortcut shortcut = (e.Key, control, shift) switch
        {
            (VirtualKey.N, true, true) => VaultMenuShortcut.NewFolder,
            (VirtualKey.F2, false, false) => VaultMenuShortcut.Rename,
            (VirtualKey.Delete, false, false) => VaultMenuShortcut.Delete,
            (VirtualKey.C, true, true) => VaultMenuShortcut.CopySecret,
            (VirtualKey.E, true, false) => VaultMenuShortcut.Edit,
            _ => VaultMenuShortcut.None
        };

        if (shortcut == VaultMenuShortcut.None)
            return;

        ListView list = (ListView)sender;
        object? row = RowAt(list, FocusManager.GetFocusedElement(XamlRoot) as DependencyObject) ?? list.SelectedItem;
        VaultMenuEntry? command = ViewModel.ShortcutCommand(row, shortcut);

        if (command == null)
            return;

        e.Handled = true;
        await RunAsync(command);
    }

    private async void OnFolderPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.SaveFolderAsync();
        deferral.Complete();
    }

    /// <summary>
    /// The folder box takes only the person's choice. A two-way binding would write the
    /// previous form's choice into a new form before the new form's folder arrives.
    /// </summary>
    private void OnEditorFolderChanged(object sender, SelectionChangedEventArgs e)
    {
        ComboBox box = (ComboBox)sender;

        if (ViewModel.Editor != null && box.SelectedIndex >= 0 && box.FocusState != FocusState.Unfocused)
            ViewModel.Editor.FolderIndex = box.SelectedIndex;
    }

    private async void OnBackupCodesClick(object sender, RoutedEventArgs e)
    {
        if (ViewModel.Editor == null)
            return;

        ViewModel.Editor.PrepareBackupCodes();
        await ShowDialogAsync(BackupCodesDialog);
    }

    private async void OnAddBackupCodesItemClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.StartNewBackupCodes())
            return;

        await ViewModel.FinishBackupCodesAsync(await ShowDialogAsync(BackupCodesDialog) == ContentDialogResult.Primary);
    }

    private async void OnDetailBackupCodesClick(object sender, RoutedEventArgs e)
    {
        if (!ViewModel.StartBackupCodes())
            return;

        await ViewModel.FinishBackupCodesAsync(await ShowDialogAsync(BackupCodesDialog) == ContentDialogResult.Primary);
    }

    private void OnBackupCodesPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        args.Cancel = ViewModel.Editor == null || !ViewModel.Editor.SaveBackupCodes();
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

    /// <summary>
    /// Figma: Vault - Drag to a folder. One item or folder at a time is dragged.
    /// </summary>
    private void OnListDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        if (e.Items.Count != 1)
        {
            e.Cancel = true;
            return;
        }

        draggedRow = e.Items[0];
        e.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void OnListDragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        EndDrag();
    }

    /// <summary>
    /// A folder under the pointer, or the empty space below the rows, takes the drop when
    /// the dragged row may go there; the folder is outlined and the caption names it.
    /// </summary>
    private void OnListDragOver(object sender, DragEventArgs e)
    {
        ListView list = (ListView)sender;
        object? row = RowUnder(list, e);
        string? folder = VaultViewModel.DropFolder(row);
        bool allowed = draggedRow != null && ViewModel.CanDrop(draggedRow, folder);
        VaultFolderRowViewModel? target = allowed ? row as VaultFolderRowViewModel : null;

        ShowDropTarget(target);
        WaitToOpen(draggedRow == null ? null : row as VaultFolderRowViewModel);
        e.AcceptedOperation = allowed ? DataPackageOperation.Move : DataPackageOperation.None;
        e.DragUIOverride.IsCaptionVisible = allowed;
        e.DragUIOverride.IsGlyphVisible = allowed;

        if (allowed && folder != null)
            e.DragUIOverride.Caption = ViewModel.DropCaption(folder);
    }

    /// <summary>
    /// Leaving a row inside the list also raises this, so only leaving the list counts.
    /// </summary>
    private void OnListDragLeave(object sender, DragEventArgs e)
    {
        ListView list = (ListView)sender;
        Point point = e.GetPosition(list);

        if (point.X >= 0 && point.Y >= 0 && point.X < list.ActualWidth && point.Y < list.ActualHeight)
            return;

        ShowDropTarget(null);
        WaitToOpen(null);
    }

    private async void OnListDrop(object sender, DragEventArgs e)
    {
        ListView list = (ListView)sender;
        string? folder = VaultViewModel.DropFolder(RowUnder(list, e));
        object? dragged = draggedRow;

        EndDrag();
        await ViewModel.DropAsync(dragged, folder);
    }

    private void OnOpenTimerTick(DispatcherQueueTimer sender, object args)
    {
        VaultFolderRowViewModel? folder = folderToOpen;

        if (folder == null || folder.IsOpen || draggedRow == null)
            return;

        ViewModel.ToggleFolder(folder);
    }
    #endregion

    #region Static Methods
    private static List<MenuFlyoutItemBase> BuildItems(IReadOnlyList<VaultMenuEntry> entries)
    {
        List<MenuFlyoutItemBase> items = [];
        bool isChoice = entries.Any(entry => entry.IsChecked);

        foreach (VaultMenuEntry entry in entries)
        {
            if (entry.IsSeparator)
            {
                items.Add(new MenuFlyoutSeparator());
                continue;
            }

            if (entry.IsSubmenu)
            {
                MenuFlyoutSubItem sub = new MenuFlyoutSubItem { Text = entry.Text, IsEnabled = entry.IsEnabled, Icon = Glyph(entry) };

                foreach (MenuFlyoutItemBase child in BuildItems(entry.Children))
                    sub.Items.Add(child);

                items.Add(sub);
                continue;
            }

            MenuFlyoutItem item = isChoice ? new RadioMenuFlyoutItem { IsChecked = entry.IsChecked, GroupName = "VaultSort" } : new MenuFlyoutItem();
            item.Text = entry.Text;
            item.IsEnabled = entry.IsEnabled;
            item.Icon = Glyph(entry);
            item.KeyboardAcceleratorTextOverride = entry.KeyText;
            item.Click += async (sender, e) => await RunAsync(entry);
            items.Add(item);
        }

        return items;
    }

    /// <summary>
    /// The folder or item a list element shows, or null for the empty space below them.
    /// </summary>
    private static object? RowAt(ListView list, DependencyObject? element)
    {
        while (element != null && element != list)
        {
            if (element is ListViewItem container)
                return list.ItemFromContainer(container);

            element = VisualTreeHelper.GetParent(element);
        }

        return null;
    }

    /// <summary>
    /// The folder or item under the pointer while dragging, or null for the empty space.
    /// </summary>
    private static object? RowUnder(ListView list, DragEventArgs e)
    {
        Point point = e.GetPosition(null);

        foreach (UIElement element in VisualTreeHelper.FindElementsInHostCoordinates(point, list))
        {
            if (element is ListViewItem container)
                return list.ItemFromContainer(container);
        }

        return null;
    }

    private static FontIcon? Glyph(VaultMenuEntry entry)
    {
        return entry.Glyph.Trim().Length == 0 ? null : new FontIcon { Glyph = entry.Glyph };
    }

    private static async Task RunAsync(VaultMenuEntry entry)
    {
        if (entry.Run != null)
            await entry.Run();
    }
    #endregion
}
