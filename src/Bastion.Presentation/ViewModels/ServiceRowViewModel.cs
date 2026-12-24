using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One service row. Picking a start type asks the page to collect it as a pending change;
/// when the page refuses, the drop-down goes back without asking again. Start and Stop
/// ask the page to act at once.
/// </summary>
public sealed partial class ServiceRowViewModel : ObservableObject
{
    #region Fields
    private readonly ServiceRowTexts texts;
    private readonly Func<ServiceRowViewModel, ServiceStartType, Task> changeStartType;
    private readonly Func<ServiceRowViewModel, Task> startOrStop;
    private bool isRestoring;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRunning), nameof(StateText), nameof(StateGlyph), nameof(ActionText))]
    [NotifyCanExecuteChangedFor(nameof(StartOrStopCommand))]
    public partial ServiceInfo Service { get; private set; }

    [ObservableProperty]
    public partial int StartTypeIndex { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartOrStopCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasPendingChange { get; set; }
    #endregion

    #region Properties
    public string Name { get; }

    public string Publisher { get; }

    public Recommendation Recommendation { get; }

    public string BadgeText { get; }

    public string ReasonText { get; }

    public string? Group { get; }

    public IReadOnlyList<string> StartTypeOptions
    {
        get
        {
            return texts.StartTypes;
        }
    }

    public string StartTypeText
    {
        get
        {
            return texts.StartTypes[(int)Service.StartType];
        }
    }

    public bool IsRunning
    {
        get
        {
            return Service.State == ServiceState.Running;
        }
    }

    public string StateText
    {
        get
        {
            return Service.State switch
            {
                ServiceState.Running => texts.Running,
                ServiceState.Stopped => texts.Stopped,
                _ => texts.Changing
            };
        }
    }

    /// <summary>
    /// Play for running, a square for stopped and a sync arrow while changing.
    /// </summary>
    public string StateGlyph
    {
        get
        {
            return Service.State switch
            {
                ServiceState.Running => "\uE768",
                ServiceState.Stopped => "\uE71A",
                _ => "\uE895"
            };
        }
    }

    public string ActionText
    {
        get
        {
            return Service.State == ServiceState.Stopped ? texts.Start : texts.Stop;
        }
    }
    #endregion

    public ServiceRowViewModel(ServiceInfo service, string publisher, Recommendation recommendation, string badgeText, string reasonText, string? group, ServiceRowTexts texts, Func<ServiceRowViewModel, ServiceStartType, Task> changeStartType, Func<ServiceRowViewModel, Task> startOrStop)
    {
        Service = service;
        Name = service.DisplayName;
        Publisher = publisher;
        Recommendation = recommendation;
        BadgeText = badgeText;
        ReasonText = reasonText;
        Group = group;
        this.texts = texts;
        this.changeStartType = changeStartType;
        this.startOrStop = startOrStop;
        Restore(service.StartType);
    }

    #region Public Methods
    /// <summary>
    /// Shows the service as Windows reports it now, keeping a pending start type.
    /// </summary>
    public void Update(ServiceInfo service)
    {
        Service = service;
        OnPropertyChanged(nameof(StartTypeText));

        if (!HasPendingChange)
            Restore(service.StartType);
    }

    /// <summary>
    /// Puts back a choice the page refused while the drop-down is still handing it over.
    /// The drop-down ignores a value that changes back during its own update, so the
    /// change is posted to run after it; with no synchronization context it runs at once.
    /// </summary>
    public void PutBack(ServiceStartType startType)
    {
        SynchronizationContext? context = SynchronizationContext.Current;

        if (context == null)
        {
            Restore(startType);
            return;
        }

        context.Post(_ => Restore(startType), null);
    }

    /// <summary>
    /// Puts the drop-down on the given start type without asking the page.
    /// </summary>
    public void Restore(ServiceStartType startType)
    {
        isRestoring = true;
        StartTypeIndex = (int)startType;
        isRestoring = false;
    }
    #endregion

    #region Private Methods
    [RelayCommand(CanExecute = nameof(CanStartOrStop))]
    private Task StartOrStopAsync()
    {
        return startOrStop(this);
    }

    private bool CanStartOrStop()
    {
        if (IsBusy || Service.State == ServiceState.Changing)
            return false;

        return Service.State == ServiceState.Running || Service.StartType != ServiceStartType.Disabled;
    }
    #endregion

    #region Partial Methods
    partial void OnStartTypeIndexChanged(int value)
    {
        if (isRestoring || value < 0)
            return;

        _ = changeStartType(this, (ServiceStartType)value);
    }
    #endregion
}
