using Bastion.Presentation.Interfaces;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Bastion.App.Controls;

/// <summary>
/// "Show": the value behind <see cref="Target"/> is shown only while the button is held
/// down with the mouse, a finger, Space or Enter, and is masked again on release.
/// </summary>
public sealed partial class HoldToRevealButton : Button
{
    #region Static Fields
    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(nameof(Target), typeof(IRevealable), typeof(HoldToRevealButton), new PropertyMetadata(null));
    #endregion

    #region Fields
    private bool isHeld;
    #endregion

    #region Properties
    public IRevealable? Target
    {
        get
        {
            return (IRevealable?)GetValue(TargetProperty);
        }
        set
        {
            SetValue(TargetProperty, value);
        }
    }
    #endregion

    public HoldToRevealButton()
    {
        // A button handles pointer presses itself, so these listen to handled ones too.
        AddHandler(PointerPressedEvent, new PointerEventHandler(OnHoldPointerPressed), true);
        AddHandler(PointerReleasedEvent, new PointerEventHandler(OnHoldPointerEnded), true);
        AddHandler(PointerCanceledEvent, new PointerEventHandler(OnHoldPointerEnded), true);
        AddHandler(PointerCaptureLostEvent, new PointerEventHandler(OnHoldPointerEnded), true);
        AddHandler(KeyDownEvent, new KeyEventHandler(OnHoldKeyDown), true);
        AddHandler(KeyUpEvent, new KeyEventHandler(OnHoldKeyUp), true);
        LostFocus += OnHoldLostFocus;
        Unloaded += OnHoldUnloaded;
    }

    #region Private Methods
    private void Begin()
    {
        if (isHeld)
            return;

        isHeld = true;
        Target?.BeginReveal();
    }

    private void End()
    {
        if (!isHeld)
            return;

        isHeld = false;
        Target?.EndReveal();
    }
    #endregion

    #region Event Handlers
    private void OnHoldPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        Begin();
    }

    private void OnHoldPointerEnded(object sender, PointerRoutedEventArgs e)
    {
        End();
    }

    private void OnHoldKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Space or VirtualKey.Enter)
            Begin();
    }

    private void OnHoldKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Space or VirtualKey.Enter)
            End();
    }

    private void OnHoldLostFocus(object sender, RoutedEventArgs e)
    {
        End();
    }

    private void OnHoldUnloaded(object sender, RoutedEventArgs e)
    {
        End();
    }
    #endregion
}
