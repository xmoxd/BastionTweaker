using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace Bastion.App.Views;

/// <summary>
/// Health: the PC's measures from the latest snapshot, their trends and the first snapshot
/// next to the latest. The snapshots are read again each time the page opens. Home shows
/// the page below its own cards, as "Health trends", without its own scrolling or margins.
/// </summary>
public sealed partial class HealthPage : Page
{
    #region Properties
    public HealthViewModel ViewModel { get; }
    #endregion

    public HealthPage()
    {
        ViewModel = App.GetService<HealthViewModel>();
        InitializeComponent();
    }

    #region Override Methods
    protected override async void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);

        if (string.Equals(e.Parameter as string, NavigationParameters.Embedded, StringComparison.Ordinal))
        {
            HealthScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            HealthScroll.VerticalScrollMode = ScrollMode.Disabled;
            HealthContent.Padding = new Thickness(0);
            HealthTitle.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
            HealthTitle.Text = App.GetService<ILocalizedStrings>().GetString(StringKeys.HealthTrendsTitle);
        }

        await ViewModel.LoadAsync(CancellationToken.None);
    }
    #endregion
}
