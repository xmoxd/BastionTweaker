using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The Services page: third-party services with their recommendation, start type and a
/// Start or Stop button; groups of services that belong together; and Windows services,
/// shown but never changed.
///
/// Start type changes collect in the Changes bar until Apply. Start and Stop act at once.
/// Both go through <see cref="ServiceManager"/>, which journals them for History. A
/// service whose badge is Keep asks for confirmation first, with Cancel as the default.
/// Off is refused at once while a running service depends on the service, naming it.
/// </summary>
public sealed partial class ServicesViewModel : ObservableObject
{
    #region Fields
    private readonly ServiceManager manager;
    private readonly RecommendationEngine engine;
    private readonly IDialogService dialogs;
    private readonly DisplayFormatter formatter;
    private readonly RecommendationTexts recommendationTexts;
    private readonly ServiceRowTexts rowTexts;
    private readonly List<ServiceRowViewModel> allRows = [];
    private readonly List<ServiceRowViewModel> windowsRows = [];
    private readonly Dictionary<string, (ServiceRowViewModel Row, ServiceStartType StartType)> pending = new Dictionary<string, (ServiceRowViewModel Row, ServiceStartType StartType)>(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ServiceInfo> services = [];
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CountText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MessageText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsMessageOpen { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DiscardCommand))]
    public partial bool HasChanges { get; set; }

    [ObservableProperty]
    public partial string ChangesText { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand), nameof(DiscardCommand))]
    public partial bool IsApplying { get; set; }

    [ObservableProperty]
    public partial string WindowsDetailText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasGroups { get; set; }

    [ObservableProperty]
    public partial string ThirdPartyEmptyText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsThirdPartyEmpty { get; set; }
    #endregion

    #region Properties
    public ObservableCollection<ServiceRowViewModel> ThirdParty { get; } = [];

    public ObservableCollection<ServiceGroupViewModel> Groups { get; } = [];

    public ObservableCollection<ServiceRowViewModel> WindowsServices { get; } = [];
    #endregion

    public ServicesViewModel(ServiceManager manager, RecommendationEngine engine, IDialogService dialogs, ILocalizedStrings strings)
    {
        this.manager = manager;
        this.engine = engine;
        this.dialogs = dialogs;
        formatter = new DisplayFormatter(strings);
        recommendationTexts = new RecommendationTexts(formatter);
        string[] startTypes = [formatter.GetString(StringKeys.ServicesStartTypeAutomatic), formatter.GetString(StringKeys.ServicesStartTypeManual), formatter.GetString(StringKeys.ServicesStartTypeOff)];
        rowTexts = new ServiceRowTexts(formatter.GetString(StringKeys.ServicesStateRunning), formatter.GetString(StringKeys.ServicesStateStopped), formatter.GetString(StringKeys.ServicesStateChanging), formatter.GetString(StringKeys.ServicesStart), formatter.GetString(StringKeys.ServicesStop), startTypes);
    }

    #region Public Methods
    /// <summary>
    /// Reads every service again, off the UI thread, and forgets pending changes.
    /// </summary>
    public async Task LoadAsync()
    {
        IsLoading = true;
        CloseMessage();

        try
        {
            services = await Task.Run(() => Classify(manager.ReadAll()));
        }
        catch (InvalidOperationException exception)
        {
            ShowMessage(formatter.GetString(StringKeys.ServicesLoadFailedTitle), exception.Message);
            IsLoading = false;
            return;
        }

        pending.Clear();
        allRows.Clear();
        windowsRows.Clear();

        foreach (ServiceInfo service in services)
        {
            ServiceRowViewModel row = CreateRow(service);

            if (service.IsWindowsService)
                windowsRows.Add(row);
            else
                allRows.Add(row);
        }

        BuildGroups();
        ApplyFilter();
        UpdateCounts();
        UpdateChanges();
        IsLoading = false;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Reads the recommendations while still off the UI thread: the first one loads the
    /// catalog and asks WMI for the hardware.
    /// </summary>
    private IReadOnlyList<ServiceInfo> Classify(IReadOnlyList<ServiceInfo> read)
    {
        foreach (ServiceInfo service in read)
            engine.ForService(service, read);

        return read;
    }

    private ServiceRowViewModel CreateRow(ServiceInfo service)
    {
        RecommendationResult recommendation = engine.ForService(service, services);
        string publisher = string.IsNullOrWhiteSpace(service.Publisher) ? formatter.GetString(StringKeys.ServicesUnknownPublisher) : service.Publisher;
        string badge = recommendationTexts.Label(recommendation.Recommendation);
        string reason = recommendationTexts.Reason(recommendation, CatalogTarget.Service);
        return new ServiceRowViewModel(service, publisher, recommendation.Recommendation, badge, reason, engine.GroupOf(service), rowTexts, ChangeStartTypeAsync, StartOrStopAsync);
    }

    private void BuildGroups()
    {
        Groups.Clear();

        foreach (IGrouping<string, ServiceRowViewModel> rows in allRows.Where(row => row.Group != null).GroupBy(row => row.Group!, StringComparer.Ordinal))
        {
            if (rows.Count() < 2)
                continue;

            ServiceGroupViewModel group = new ServiceGroupViewModel(rows.Key, StartOrStopAllAsync);
            group.Rows.AddRange(rows);
            Groups.Add(group);
        }

        HasGroups = Groups.Count > 0;
    }

    private async Task ChangeStartTypeAsync(ServiceRowViewModel row, ServiceStartType startType)
    {
        ServiceStartType shown = pending.TryGetValue(row.Service.Name, out (ServiceRowViewModel Row, ServiceStartType StartType) earlier) ? earlier.StartType : row.Service.StartType;

        if (startType == row.Service.StartType)
        {
            pending.Remove(row.Service.Name);
            row.HasPendingChange = false;
            UpdateChanges();
            return;
        }

        if (startType == ServiceStartType.Disabled)
        {
            ServiceInfo? dependent = RecommendationEngine.FindRunningDependent(row.Service, services);

            if (dependent != null)
            {
                row.PutBack(shown);
                ShowMessage(formatter.Format(StringKeys.ServicesNeededTurnOffTitle, row.Name), formatter.Format(StringKeys.ServicesNeededMessage, dependent.DisplayName));
                return;
            }
        }

        if (row.Recommendation == Recommendation.Keep)
        {
            string title = formatter.Format(StringKeys.ServicesKeepStartTypeTitle, row.Name, row.StartTypeOptions[(int)startType]);
            string message = formatter.Format(StringKeys.ServicesKeepStartTypeMessage, row.ReasonText);
            bool confirmed = await dialogs.ConfirmAgainstAdviceAsync(title, message, formatter.GetString(StringKeys.ServicesKeepStartTypeConfirm), formatter.GetString(StringKeys.ServicesKeepCancel));

            if (!confirmed)
            {
                row.PutBack(shown);
                return;
            }
        }

        pending[row.Service.Name] = (row, startType);
        row.HasPendingChange = true;
        UpdateChanges();
    }

    private async Task StartOrStopAsync(ServiceRowViewModel row)
    {
        bool stopping = row.Service.State != ServiceState.Stopped;

        if (stopping && row.Recommendation == Recommendation.Keep && !await ConfirmStopAsync(row.Name, row.ReasonText))
            return;

        row.IsBusy = true;
        CloseMessage();
        ServiceChangeOutcome outcome = await Task.Run(() => stopping ? manager.StopAsync(row.Service.Name, CancellationToken.None) : manager.StartAsync(row.Service.Name, CancellationToken.None));
        ShowOutcome(row.Name, outcome, false);
        await RefreshAsync();
        row.IsBusy = false;
    }

    /// <summary>
    /// Starts every stopped service of the group, or stops every running one. Stopping
    /// goes round until nothing more can stop, so a service stops after the ones that
    /// depend on it.
    /// </summary>
    private async Task StartOrStopAllAsync(ServiceGroupViewModel group, bool start)
    {
        ServiceRowViewModel? kept = group.Rows.FirstOrDefault(row => row.Recommendation == Recommendation.Keep && row.IsRunning);

        if (!start && kept != null && !await ConfirmStopAsync(group.Name, kept.ReasonText))
            return;

        group.IsBusy = true;
        CloseMessage();
        bool changed = true;

        while (changed)
        {
            changed = false;

            foreach (ServiceRowViewModel row in group.Rows)
            {
                ServiceInfo service = row.Service;
                bool needed = start ? service.State == ServiceState.Stopped && service.StartType != ServiceStartType.Disabled : service.State == ServiceState.Running;

                if (!needed || (!start && RecommendationEngine.FindRunningDependent(service, services) != null))
                    continue;

                ServiceChangeOutcome outcome = await Task.Run(() => start ? manager.StartAsync(service.Name, CancellationToken.None) : manager.StopAsync(service.Name, CancellationToken.None));
                ShowOutcome(row.Name, outcome, false);
                await RefreshAsync();
                if (!start && outcome.Result == ServiceChangeResult.Changed)
                    changed = true;
            }
        }

        group.IsBusy = false;
    }

    private Task<bool> ConfirmStopAsync(string name, string reason)
    {
        string title = formatter.Format(StringKeys.ServicesKeepStopTitle, name);
        string message = formatter.Format(StringKeys.ServicesKeepStopMessage, reason);
        return dialogs.ConfirmAgainstAdviceAsync(title, message, formatter.GetString(StringKeys.ServicesKeepStopConfirm), formatter.GetString(StringKeys.ServicesKeepCancel));
    }

    [RelayCommand(CanExecute = nameof(CanApplyOrDiscard))]
    private async Task ApplyAsync()
    {
        IsApplying = true;
        CloseMessage();
        List<(ServiceRowViewModel Row, ServiceStartType StartType)> changes = pending.Values.ToList();

        foreach ((ServiceRowViewModel row, ServiceStartType startType) in changes)
        {
            ServiceChangeOutcome outcome = await manager.SetStartTypeAsync(row.Service.Name, startType, CancellationToken.None);
            ShowOutcome(row.Name, outcome, startType == ServiceStartType.Disabled);
            pending.Remove(row.Service.Name);
            row.HasPendingChange = false;
        }

        await RefreshAsync();
        UpdateChanges();
        IsApplying = false;
    }

    [RelayCommand(CanExecute = nameof(CanApplyOrDiscard))]
    private void Discard()
    {
        foreach ((ServiceRowViewModel row, ServiceStartType _) in pending.Values.ToList())
        {
            row.HasPendingChange = false;
            row.Restore(row.Service.StartType);
        }

        pending.Clear();
        UpdateChanges();
    }

    private bool CanApplyOrDiscard()
    {
        return HasChanges && !IsApplying;
    }

    [RelayCommand]
    private void CloseMessage()
    {
        IsMessageOpen = false;
        MessageTitle = string.Empty;
        MessageText = string.Empty;
    }

    /// <summary>
    /// Reads the services again and updates the rows in place, so pending changes and the
    /// scroll position stay.
    /// </summary>
    private async Task RefreshAsync()
    {
        try
        {
            services = await Task.Run(manager.ReadAll);
        }
        catch (InvalidOperationException exception)
        {
            ShowMessage(formatter.GetString(StringKeys.ServicesLoadFailedTitle), exception.Message);
            return;
        }

        Dictionary<string, ServiceInfo> byName = services.ToDictionary(service => service.Name, StringComparer.OrdinalIgnoreCase);

        foreach (ServiceRowViewModel row in allRows.Concat(windowsRows))
        {
            if (byName.TryGetValue(row.Service.Name, out ServiceInfo? service))
                row.Update(service);
        }

        UpdateCounts();
    }

    private void ShowOutcome(string name, ServiceChangeOutcome outcome, bool turnsOff)
    {
        switch (outcome.Result)
        {
            case ServiceChangeResult.NeededByRunningService:
                ShowMessage(formatter.Format(turnsOff ? StringKeys.ServicesNeededTurnOffTitle : StringKeys.ServicesNeededStopTitle, name), formatter.Format(StringKeys.ServicesNeededMessage, outcome.Detail ?? string.Empty));
                break;
            case ServiceChangeResult.TurnedOff:
                ShowMessage(formatter.Format(StringKeys.ServicesTurnedOffTitle, name), formatter.GetString(StringKeys.ServicesTurnedOffMessage));
                break;
            case ServiceChangeResult.WindowsService:
                ShowMessage(formatter.Format(StringKeys.ServicesWindowsTitle, name), formatter.GetString(StringKeys.ServicesWindowsMessage));
                break;
            case ServiceChangeResult.NotFound:
                ShowMessage(formatter.Format(StringKeys.ServicesNotFoundTitle, name), formatter.GetString(StringKeys.ServicesNotFoundMessage));
                break;
            case ServiceChangeResult.Failed:
                ShowMessage(formatter.Format(StringKeys.ServicesFailedTitle, name), outcome.Detail ?? string.Empty);
                break;
        }
    }

    private void ShowMessage(string title, string message)
    {
        MessageTitle = title;
        MessageText = message;
        IsMessageOpen = true;
    }

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        ThirdParty.Clear();
        WindowsServices.Clear();

        foreach (ServiceRowViewModel row in allRows.Where(row => Matches(row, search)))
            ThirdParty.Add(row);

        foreach (ServiceRowViewModel row in windowsRows.Where(row => Matches(row, search)))
            WindowsServices.Add(row);

        IsThirdPartyEmpty = ThirdParty.Count == 0;
        ThirdPartyEmptyText = formatter.GetString(allRows.Count == 0 ? StringKeys.ServicesThirdPartyEmpty : StringKeys.ServicesNoMatches);
    }

    private void UpdateCounts()
    {
        CountText = formatter.Format(StringKeys.ServicesCount, allRows.Count(row => row.IsRunning), allRows.Count);
        WindowsDetailText = formatter.Format(StringKeys.ServicesWindowsDetail, ServiceCount(windowsRows.Count));

        foreach (ServiceGroupViewModel group in Groups)
            group.SummaryText = formatter.Format(StringKeys.ServicesGroupSummary, ServiceCount(group.Rows.Count), group.Rows.Count(row => row.IsRunning));
    }

    private void UpdateChanges()
    {
        HasChanges = pending.Count > 0;
        ChangesText = formatter.FormatCount(pending.Count, StringKeys.ServicesChangesOne, StringKeys.ServicesChangesOther);
    }

    private string ServiceCount(int count)
    {
        return formatter.FormatCount(count, StringKeys.ServicesServiceCountOne, StringKeys.ServicesServiceCountOther);
    }
    #endregion

    #region Partial Methods
    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
    }
    #endregion

    #region Static Methods
    private static bool Matches(ServiceRowViewModel row, string search)
    {
        if (search.Length == 0)
            return true;

        return row.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Service.Name.Contains(search, StringComparison.CurrentCultureIgnoreCase)
            || row.Publisher.Contains(search, StringComparison.CurrentCultureIgnoreCase);
    }
    #endregion
}
