using System.ComponentModel;
using Bastion.App.Controls;
using Bastion.App.Views;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Services;

/// <summary>
/// Shows ContentDialogs over the shell window, in the window's current theme.
/// </summary>
public sealed class DialogService : IDialogService
{
    #region Constants
    private const string AccentButtonStyleKey = "AccentButtonStyle";
    private const string SecondaryTextXaml = "<TextBlock xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" Foreground=\"{ThemeResource TextFillColorSecondaryBrush}\" />";
    private const string BodyStrongStyleKey = "BodyStrongTextBlockStyle";
    private const string CaptionStyleKey = "CaptionTextBlockStyle";
    #endregion

    #region Fields
    private readonly ShellWindow window;
    private readonly ILocalizedStrings strings;
    #endregion

    public DialogService(ShellWindow window, ILocalizedStrings strings)
    {
        this.window = window;
        this.strings = strings;
    }

    #region Public Methods
    /// <summary>
    /// The confirm button is styled as the accent button, as designed, but is never the
    /// default button, so Enter never confirms by itself.
    /// </summary>
    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText)
    {
        return ShowAsync(title, message, confirmText, cancelText, ContentDialogButton.None);
    }

    public Task<bool> ConfirmAgainstAdviceAsync(string title, string message, string confirmText, string cancelText)
    {
        return ShowAsync(title, message, confirmText, cancelText, ContentDialogButton.Close);
    }

    /// <summary>
    /// Figma: Redesign - Remove a built-in app confirmation. The message, the detail in the
    /// secondary colour, then the unticked box with its note as a caption.
    /// </summary>
    public async Task<ConfirmChoice> ConfirmWithOptionAsync(string title, string message, string detail, string optionText, string optionNote, string confirmText, string cancelText)
    {
        StackPanel content = new StackPanel { Spacing = 12, MaxWidth = 440 };
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap });
        TextBlock detailText = SecondaryText();
        detailText.Text = detail;
        detailText.TextWrapping = TextWrapping.Wrap;
        content.Children.Add(detailText);
        CheckBox option = new CheckBox { Content = optionText, IsChecked = false };
        StackPanel optionPanel = new StackPanel { Spacing = 2 };
        optionPanel.Children.Add(option);
        TextBlock note = SecondaryText();
        note.Text = optionNote;
        note.TextWrapping = TextWrapping.Wrap;
        note.Style = (Style)Application.Current.Resources[CaptionStyleKey];
        optionPanel.Children.Add(note);
        content.Children.Add(optionPanel);
        bool confirmed = await ShowContentAsync(title, content, confirmText, cancelText, ContentDialogButton.Close);
        return new ConfirmChoice(confirmed, confirmed && option.IsChecked == true);
    }

    /// <summary>
    /// Figma: Clean - Custom confirmation. The intro, then one row per line (action, text,
    /// size), skipped lines in the secondary colour, then the footer.
    /// </summary>
    public Task<bool> ConfirmListAsync(string title, string intro, IReadOnlyList<ConfirmLine> lines, string footer, string confirmText, string cancelText)
    {
        StackPanel content = new StackPanel { Spacing = 12, MinWidth = 440 };
        content.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap });
        Grid table = new Grid { ColumnSpacing = 12, RowSpacing = 8 };
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        table.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        for (int index = 0; index < lines.Count; index++)
        {
            ConfirmLine line = lines[index];
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBlock action = line.IsSkipped ? SecondaryText() : new TextBlock();
            action.Text = line.Action;
            action.Style = (Style)Application.Current.Resources[BodyStrongStyleKey];
            TextBlock text = line.IsSkipped ? SecondaryText() : new TextBlock();
            text.Text = line.Text;
            text.TextWrapping = TextWrapping.Wrap;
            TextBlock size = new TextBlock { Text = line.SizeText, HorizontalAlignment = HorizontalAlignment.Right };

            Add(table, action, index, 0);
            Add(table, text, index, 1);
            Add(table, size, index, 2);
        }

        content.Children.Add(table);
        TextBlock footerText = SecondaryText();
        footerText.Text = footer;
        footerText.TextWrapping = TextWrapping.Wrap;
        footerText.Style = (Style)Application.Current.Resources[CaptionStyleKey];
        content.Children.Add(footerText);
        return ShowContentAsync(title, new ScrollViewer { Content = content, MaxHeight = 420 }, confirmText, cancelText, ContentDialogButton.None);
    }

    public async Task ShowMessageAsync(string title, string message, string closeText)
    {
        FrameworkElement root = (FrameworkElement)window.Content;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = title,
            Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = closeText
        };

        await dialog.ShowAsync();
    }

    /// <summary>
    /// The dialog stays open while a move runs: Move starts it, Cancel cancels it and waits
    /// for the partial copy to go, and Escape does the same as Cancel. The title and buttons
    /// follow the view model.
    /// </summary>
    public async Task<bool> ShowProgramListsAsync(ProgramListsViewModel lists)
    {
        FrameworkElement root = (FrameworkElement)window.Content;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = strings.GetString(StringKeys.GamingListsTitle),
            Content = new ProgramListsContent(lists),
            PrimaryButtonText = strings.GetString(StringKeys.GamingListsDone),
            CloseButtonText = strings.GetString(StringKeys.GamingCancel),
            DefaultButton = ContentDialogButton.Primary,
            PrimaryButtonStyle = (Style)Application.Current.Resources[AccentButtonStyleKey]
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    public async Task ShowMoveAsync(MoveDialogViewModel move)
    {
        FrameworkElement root = (FrameworkElement)window.Content;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Content = new MoveDialogContent(move),
            PrimaryButtonStyle = (Style)Application.Current.Resources[AccentButtonStyleKey]
        };
        bool canClose = false;

        void Update()
        {
            dialog.Title = move.Title;
            dialog.PrimaryButtonText = move.PrimaryText;
            dialog.IsPrimaryButtonEnabled = move.HasPrimary;
            dialog.CloseButtonText = move.CloseText;
        }

        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            Update();
        }

        async void OnPrimary(ContentDialog sender, ContentDialogButtonClickEventArgs args)
        {
            args.Cancel = true;

            if (!await move.PressPrimaryAsync())
                return;

            canClose = true;
            dialog.Hide();
        }

        void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
        {
            if (canClose)
                return;

            if (args.Result == ContentDialogResult.Primary || !move.PressClose())
                args.Cancel = true;
        }

        move.PropertyChanged += OnChanged;
        dialog.PrimaryButtonClick += OnPrimary;
        dialog.Closing += OnClosing;
        Update();

        try
        {
            await dialog.ShowAsync();
        }
        finally
        {
            move.PropertyChanged -= OnChanged;
            dialog.PrimaryButtonClick -= OnPrimary;
            dialog.Closing -= OnClosing;
        }
    }
    #endregion

    #region Private Methods
    private Task<bool> ShowAsync(string title, string message, string confirmText, string cancelText, ContentDialogButton defaultButton)
    {
        return ShowContentAsync(title, new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap }, confirmText, cancelText, defaultButton);
    }

    private async Task<bool> ShowContentAsync(string title, UIElement content, string confirmText, string cancelText, ContentDialogButton defaultButton)
    {
        FrameworkElement root = (FrameworkElement)window.Content;
        ContentDialog dialog = new ContentDialog
        {
            XamlRoot = root.XamlRoot,
            RequestedTheme = root.ActualTheme,
            Title = title,
            Content = content,
            PrimaryButtonText = confirmText,
            PrimaryButtonStyle = (Style)Application.Current.Resources[AccentButtonStyleKey],
            CloseButtonText = cancelText,
            DefaultButton = defaultButton
        };

        ContentDialogResult result = await dialog.ShowAsync();
        return result == ContentDialogResult.Primary;
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// A text block whose secondary colour follows the dialog's own theme.
    /// </summary>
    private static TextBlock SecondaryText()
    {
        return (TextBlock)Microsoft.UI.Xaml.Markup.XamlReader.Load(SecondaryTextXaml);
    }

    private static void Add(Grid grid, FrameworkElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
        grid.Children.Add(element);
    }
    #endregion
}
