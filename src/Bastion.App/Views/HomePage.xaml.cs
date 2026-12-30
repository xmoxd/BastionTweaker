using Bastion.Presentation.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Home's dashboard: four tiles (storage, memory, processes, startup apps), what Bastion
/// recommends, what is coming up in subscriptions and the vault, shortcuts and one health
/// trend chart, refreshed while the page is open. "Details" opens the full Health page.
/// </summary>
public sealed partial class HomePage : Page
{
    #region Static Fields
    private static readonly TimeSpan liveInterval = TimeSpan.FromSeconds(5);
    #endregion

    #region Fields
    private readonly DispatcherQueueTimer liveTimer;
    #endregion

    #region Properties
    public HomeViewModel ViewModel { get; }

    public PersonalSummaryViewModel Personal { get; }

    public HealthViewModel Health { get; }
    #endregion

    public HomePage()
    {
        ViewModel = App.GetService<HomeViewModel>();
        Personal = App.GetService<PersonalSummaryViewModel>();
        Health = App.GetService<HealthViewModel>();
        liveTimer = DispatcherQueue.GetForCurrentThread().CreateTimer();
        liveTimer.Interval = liveInterval;
        liveTimer.Tick += OnLiveTimerTick;
        InitializeComponent();
    }

    #region Override Methods
    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        ViewModel.Refresh();
        _ = ViewModel.RefreshSuggestionsAsync();
        _ = Personal.RefreshAsync();
        liveTimer.Start();
        _ = Health.LoadAsync(CancellationToken.None);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        base.OnNavigatedFrom(e);
        liveTimer.Stop();
    }
    #endregion

    #region Event Handlers
    private void OnLiveTimerTick(DispatcherQueueTimer sender, object args)
    {
        ViewModel.RefreshLiveData();
    }

    private void OnTrendSelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        int index = sender.Items.IndexOf(sender.SelectedItem);

        if (index >= 0)
            Health.TrendIndex = index;
    }
    #endregion
}
