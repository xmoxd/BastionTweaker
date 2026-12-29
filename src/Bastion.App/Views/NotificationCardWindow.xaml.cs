using Bastion.Presentation.ViewModels;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;

namespace Bastion.App.Views;

/// <summary>
/// One notification card, shown without taking the focus from what the person is doing,
/// above the clock: 12 pixels in from the corner of the screen's work area, on top of
/// other windows and out of Alt+Tab.
/// </summary>
public sealed partial class NotificationCardWindow : Window
{
    #region Constants
    private const double CardWidth = 360;
    private const double ScreenMargin = 12;
    private const string AccentButtonStyleKey = "AccentButtonStyle";
    #endregion

    #region Properties
    public NotificationCardViewModel ViewModel { get; }
    #endregion

    public NotificationCardWindow(NotificationCardViewModel viewModel, ElementTheme theme, double scale)
    {
        ViewModel = viewModel;
        InitializeComponent();
        // Before the first measure, so the card is sized with its texts in it.
        Bindings.Update();
        CardRoot.RequestedTheme = theme;
        Title = viewModel.AppName;
        AddButtons();

        OverlappedPresenter presenter = OverlappedPresenter.Create();
        presenter.IsAlwaysOnTop = true;
        presenter.IsResizable = false;
        presenter.IsMaximizable = false;
        presenter.IsMinimizable = false;
        presenter.SetBorderAndTitleBar(true, false);
        AppWindow.SetPresenter(presenter);
        AppWindow.IsShownInSwitchers = false;
        Place(scale);
        CardRoot.Loaded += OnCardLoaded;
    }

    #region Public Methods
    /// <summary>
    /// Shows the card without activating it, so typing elsewhere goes on undisturbed.
    /// </summary>
    public void ShowQuietly()
    {
        AppWindow.Show(false);
    }
    #endregion

    #region Private Methods
    private void AddButtons()
    {
        for (int i = 0; i < ViewModel.Buttons.Count; i++)
        {
            NotificationButtonViewModel model = ViewModel.Buttons[i];
            ButtonRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button button = new Button { Content = model.Text, Command = model.RunCommand, HorizontalAlignment = HorizontalAlignment.Stretch };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetAutomationId(button, "NotificationCardButton" + i);

            if (model.IsPrimary)
                button.Style = (Style)Application.Current.Resources[AccentButtonStyleKey];

            Grid.SetColumn(button, i);
            ButtonRow.Children.Add(button);
        }
    }

    /// <summary>
    /// Sizes the window to the card's height at <paramref name="scale"/> and puts it in the
    /// bottom right corner of the main screen's work area, which is above the taskbar.
    /// </summary>
    private void Place(double scale)
    {
        CardContent.Measure(new Size(CardWidth - 4, double.PositiveInfinity));
        Place(scale, CardContent.DesiredSize.Height);
    }

    private void Place(double scale, double contentHeight)
    {
        double height = Math.Max(contentHeight, 80);
        int width = (int)Math.Round(CardWidth * scale);
        int pixels = (int)Math.Round(height * scale);
        int margin = (int)Math.Round(ScreenMargin * scale);
        RectInt32 area = DisplayArea.Primary.WorkArea;
        AppWindow.MoveAndResize(new RectInt32(area.X + area.Width - width - margin, area.Y + area.Height - pixels - margin, width, pixels));
    }
    #endregion

    #region Event Handlers
    /// <summary>
    /// Placed again with the screen's real scale and the card's laid out height.
    /// </summary>
    private void OnCardLoaded(object sender, RoutedEventArgs e)
    {
        CardRoot.Loaded -= OnCardLoaded;
        Place(CardRoot.XamlRoot?.RasterizationScale ?? 1d);
    }

    /// <summary>
    /// Show details and wrapping change the card's height; the window follows it.
    /// </summary>
    private void OnContentSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(e.NewSize.Height - e.PreviousSize.Height) >= 1)
            Place(CardRoot.XamlRoot?.RasterizationScale ?? 1d, e.NewSize.Height);
    }

    private void OnCardPointerEntered(object sender, PointerRoutedEventArgs e)
    {
        ViewModel.PointerEntered();
    }

    private void OnCardPointerExited(object sender, PointerRoutedEventArgs e)
    {
        ViewModel.PointerExited();
    }
    #endregion
}
