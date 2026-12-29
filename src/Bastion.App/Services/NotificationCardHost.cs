using System.ComponentModel;
using Bastion.App.Views;
using Bastion.Core.Models;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Bastion.App.Services;

/// <summary>
/// Shows the cards the notification center asks for, one at a time and in order, and
/// counts an Important card's ten seconds. It runs on the UI thread, where the center's
/// notifications are posted.
/// </summary>
public sealed class NotificationCardHost
{
    #region Static Fields
    private static readonly TimeSpan tickInterval = TimeSpan.FromMilliseconds(200);
    #endregion

    #region Fields
    private readonly NotificationCenter center;
    private readonly INotificationActionRunner runner;
    private readonly ILocalizedStrings strings;
    private readonly Queue<NotificationRecord> queue = new Queue<NotificationRecord>();
    private DispatcherQueueTimer? timer;
    private Func<ElementTheme>? theme;
    private Func<double>? scale;
    private NotificationCardWindow? current;
    #endregion

    public NotificationCardHost(NotificationCenter center, INotificationActionRunner runner, ILocalizedStrings strings)
    {
        this.center = center;
        this.runner = runner;
        this.strings = strings;
    }

    #region Public Methods
    /// <summary>
    /// Starts showing cards on <paramref name="dispatcher"/>'s thread, in the theme and at
    /// the scale of the main window.
    /// </summary>
    public void Attach(DispatcherQueue dispatcher, Func<ElementTheme> theme, Func<double> scale)
    {
        this.theme = theme;
        this.scale = scale;
        timer = dispatcher.CreateTimer();
        timer.Interval = tickInterval;
        timer.Tick += OnTick;
        center.CardRequested += OnCardRequested;
    }

    /// <summary>
    /// Closes the card shown and forgets the rest, as Bastion quits.
    /// </summary>
    public void CloseAll()
    {
        center.CardRequested -= OnCardRequested;
        queue.Clear();
        timer?.Stop();
        CloseCurrent(false);
    }
    #endregion

    #region Private Methods
    private void ShowNext()
    {
        if (current != null || queue.Count == 0 || theme == null || scale == null)
            return;

        NotificationCardViewModel card = new NotificationCardViewModel(queue.Dequeue(), center, runner, strings);
        card.PropertyChanged += OnCardChanged;
        current = new NotificationCardWindow(card, theme(), scale());
        current.ShowQuietly();
        timer?.Start();
    }

    private void CloseCurrent(bool showNext)
    {
        NotificationCardWindow? window = current;
        current = null;

        if (window != null)
        {
            window.ViewModel.PropertyChanged -= OnCardChanged;
            window.Close();
        }

        if (!showNext)
            return;

        if (queue.Count > 0)
            ShowNext();
        else
            timer?.Stop();
    }
    #endregion

    #region Event Handlers
    private void OnCardRequested(object? sender, NotificationRecord record)
    {
        queue.Enqueue(record);
        ShowNext();
    }

    private void OnTick(DispatcherQueueTimer sender, object args)
    {
        if (current != null && current.ViewModel.Advance(tickInterval))
            CloseCurrent(true);
    }

    private void OnCardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NotificationCardViewModel.IsClosed) && current != null && ReferenceEquals(sender, current.ViewModel) && current.ViewModel.IsClosed)
            CloseCurrent(true);
    }
    #endregion
}
