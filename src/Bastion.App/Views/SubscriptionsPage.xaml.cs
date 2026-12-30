using System.Globalization;
using System.Runtime.InteropServices;
using Bastion.Presentation.Constants;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// The Subscriptions page: the overview with its three views, the form, the detail, and
/// the cancel, home currency and import dialogs.
/// </summary>
public sealed partial class SubscriptionsPage : Page
{
    #region Constants
    private const double OtherMonthOpacity = 0.45;
    private const double QuietChipOpacity = 0.6;
    private const int DaysInWeek = 7;

    /// <summary>
    /// Below this width the title, the view switch and the buttons no longer fit on one row.
    /// </summary>
    private const double NarrowWidth = 840;
    private const string NarrowState = "NarrowLayout";
    private const string WideState = "WideLayout";
    #endregion

    #region Fields
    private ContentDialog? openDialog;
    #endregion

    #region Properties
    public SubscriptionsViewModel ViewModel { get; }
    #endregion

    public SubscriptionsPage()
    {
        ViewModel = App.GetService<SubscriptionsViewModel>();
        InitializeComponent();
    }

    #region Private Methods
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
    #endregion

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        await ViewModel.LoadAsync();

        if (e.Parameter is Guid id)
            ViewModel.OpenSubscription(id);
        else if (e.Parameter is string request && string.Equals(request, NavigationParameters.AddSubscription, StringComparison.Ordinal))
            ViewModel.AddCommand.Execute(null);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        openDialog?.Hide();
    }
    #endregion

    #region Event Handlers
    private void OnOverviewSizeChanged(object sender, SizeChangedEventArgs e)
    {
        VisualStateManager.GoToState(this, e.NewSize.Width < NarrowWidth ? NarrowState : WideState, false);
    }

    private async void OnImportCsvClick(object sender, RoutedEventArgs e)
    {
        ViewModel.StartImport();
        await ShowDialogAsync(ImportDialog);
    }

    private async void OnImportChooseClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.ChooseImportFileAsync();
    }

    private async void OnImportPasteClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.PasteImportRowsAsync();
    }

    private async void OnImportTemplateClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.SaveTemplateAsync();
    }

    private async void OnImportPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.FinishImportAsync();
        deferral.Complete();
    }

    private async void OnExportCsvClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.ExportCsvAsync();
    }

    private async void OnHomeCurrencyClick(object sender, RoutedEventArgs e)
    {
        ViewModel.PrepareHomeCurrency();
        await ShowDialogAsync(HomeCurrencyDialog);
    }

    private async void OnHomeCurrencyPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        ContentDialogButtonClickDeferral deferral = args.GetDeferral();
        args.Cancel = !await ViewModel.SaveHomeCurrencyAsync();
        deferral.Complete();
    }

    private void OnRowClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: SubscriptionRowViewModel row })
            ViewModel.OpenCommand.Execute(row);
    }

    private void OnDayClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CalendarDayViewModel day })
            ViewModel.SelectDayCommand.Execute(day);
    }

    private void OnChargeOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CalendarChargeViewModel charge })
            ViewModel.OpenChargeCommand.Execute(charge);
    }

    private void OnChargeManageClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: CalendarChargeViewModel charge })
            ViewModel.OpenChargeManagePageCommand.Execute(charge);
    }

    private void OnTimelineClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: TimelineEntryViewModel entry })
            ViewModel.OpenTimelineEntryCommand.Execute(entry);
    }

    private async void OnCancelSubscriptionClick(object sender, RoutedEventArgs e)
    {
        ViewModel.PrepareCancel();

        if (await ShowDialogAsync(CancelDialog) == ContentDialogResult.Primary)
            await ViewModel.ConfirmCancelAsync();
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// The short weekday names over the calendar, Monday first.
    /// </summary>
    public static string Weekday(int column)
    {
        return CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames[(column + 1) % DaysInWeek];
    }

    public static string DayName(DateOnly date)
    {
        return date.ToString("D", CultureInfo.CurrentCulture);
    }

    public static double DayOpacity(bool isInMonth)
    {
        return isInMonth ? 1d : OtherMonthOpacity;
    }

    public static double ChipOpacity(bool isQuiet)
    {
        return isQuiet ? QuietChipOpacity : 1d;
    }
    #endregion
}
