using Bastion.Presentation.Constants;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Home: drives, running processes, the last clean, suggestions, and the subscriptions and
/// vault items that are due or expiring soon, refreshed while the page is open. The health
/// trends are shown below them, from the Health page.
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
    #endregion

    public HomePage()
    {
        ViewModel = App.GetService<HomeViewModel>();
        Personal = App.GetService<PersonalSummaryViewModel>();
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

        if (HealthTrendsFrame.Content is HealthPage health)
        {
            _ = health.ViewModel.LoadAsync(CancellationToken.None);
        }
        else
        {
            HealthTrendsFrame.Navigate(typeof(HealthPage), NavigationParameters.Embedded);
        }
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
    #endregion
}
