using Bastion.App.Enums;
using Bastion.Core.Enums;
using Bastion.Presentation.Enums;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// A small coloured pill with a word or two: a vault item's expiry, a subscription's
/// status, or how a payment is known.
/// </summary>
public sealed partial class StatusPill : UserControl
{
    #region Constants
    private const string ClockGlyph = "\uE823";
    private const string WarningGlyph = "\uE7BA";
    #endregion

    #region Static Fields
    public static readonly DependencyProperty ToneProperty = DependencyProperty.Register(nameof(Tone), typeof(PillTone), typeof(StatusPill), new PropertyMetadata(PillTone.Neutral, OnToneChanged));

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(StatusPill), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(nameof(Glyph), typeof(string), typeof(StatusPill), new PropertyMetadata(string.Empty));
    #endregion

    #region Properties
    public PillTone Tone
    {
        get
        {
            return (PillTone)GetValue(ToneProperty);
        }
        set
        {
            SetValue(ToneProperty, value);
        }
    }

    public string Text
    {
        get
        {
            return (string)GetValue(TextProperty);
        }
        set
        {
            SetValue(TextProperty, value);
        }
    }

    public string Glyph
    {
        get
        {
            return (string)GetValue(GlyphProperty);
        }
        set
        {
            SetValue(GlyphProperty, value);
        }
    }
    #endregion

    public StatusPill()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    #region Event Handlers
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        VisualStateManager.GoToState(this, Tone.ToString(), false);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Expired is red, within 7 days amber, within 30 days blue.
    /// </summary>
    public static PillTone ToneOfBadge(ExpiryBadge badge)
    {
        return badge switch
        {
            ExpiryBadge.Expired => PillTone.Critical,
            ExpiryBadge.Within7Days => PillTone.Caution,
            ExpiryBadge.Within30Days => PillTone.Informational,
            _ => PillTone.Neutral
        };
    }

    public static string GlyphOf(ExpiryBadge badge)
    {
        return badge == ExpiryBadge.Expired ? WarningGlyph : ClockGlyph;
    }

    /// <summary>
    /// Active is green, a free trial blue, cancelled amber, expired red and paused grey.
    /// </summary>
    public static PillTone ToneOfStatus(SubscriptionStatus status)
    {
        return status switch
        {
            SubscriptionStatus.Active => PillTone.Success,
            SubscriptionStatus.FreeTrial => PillTone.Informational,
            SubscriptionStatus.Cancelled => PillTone.Caution,
            SubscriptionStatus.Expired => PillTone.Critical,
            _ => PillTone.Neutral
        };
    }

    /// <summary>
    /// Paid and renewed are green, one that renews today blue, an estimate amber and a
    /// skipped one grey.
    /// </summary>
    public static PillTone ToneOfPayment(PaymentOrigin origin)
    {
        return origin switch
        {
            PaymentOrigin.Paid or PaymentOrigin.Renewed => PillTone.Success,
            PaymentOrigin.Today => PillTone.Informational,
            PaymentOrigin.Estimated => PillTone.Caution,
            _ => PillTone.Neutral
        };
    }

    private static void OnToneChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        StatusPill pill = (StatusPill)sender;
        VisualStateManager.GoToState(pill, ((PillTone)e.NewValue).ToString(), false);
    }
    #endregion
}
