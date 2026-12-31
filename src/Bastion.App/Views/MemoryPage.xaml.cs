using Bastion.Presentation.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Optimize, Memory: memory and the apps using it are read each time the page opens, and
/// the card follows Windows every few seconds while the page shows.
/// </summary>
public sealed partial class MemoryPage : Page
{
    #region Static Fields
    private static readonly TimeSpan StatusInterval = TimeSpan.FromSeconds(3);
    #endregion

    #region Fields
    private readonly DispatcherQueueTimer statusTimer;
    #endregion

    #region Properties
    public MemoryViewModel ViewModel { get; }
    #endregion

    public MemoryPage()
    {
        ViewModel = App.GetService<MemoryViewModel>();
        InitializeComponent();
        statusTimer = DispatcherQueue.CreateTimer();
        statusTimer.Interval = StatusInterval;
        statusTimer.Tick += OnStatusTick;
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        statusTimer.Start();
        await ViewModel.LoadAsync(CancellationToken.None);
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e)
    {
        statusTimer.Stop();
        base.OnNavigatedFrom(e);
    }
    #endregion

    #region Event Handlers
    private void OnStatusTick(DispatcherQueueTimer sender, object args)
    {
        if (!ViewModel.IsFreeing)
            ViewModel.RefreshStatus();
    }
    #endregion
}
