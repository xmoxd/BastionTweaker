using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class ResultSummary : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(ResultSummary), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SummaryProperty = DependencyProperty.Register(nameof(Summary), typeof(string), typeof(ResultSummary), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DetailProperty = DependencyProperty.Register(nameof(Detail), typeof(string), typeof(ResultSummary), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsSuccessProperty = DependencyProperty.Register(nameof(IsSuccess), typeof(bool), typeof(ResultSummary), new PropertyMetadata(true, OnIsSuccessChanged));

    public static readonly DependencyProperty IsWarningProperty = DependencyProperty.Register(nameof(IsWarning), typeof(bool), typeof(ResultSummary), new PropertyMetadata(false));
    #endregion

    #region Properties
    public string Title
    {
        get
        {
            return (string)GetValue(TitleProperty);
        }
        set
        {
            SetValue(TitleProperty, value);
        }
    }

    public string Summary
    {
        get
        {
            return (string)GetValue(SummaryProperty);
        }
        set
        {
            SetValue(SummaryProperty, value);
        }
    }

    public string Detail
    {
        get
        {
            return (string)GetValue(DetailProperty);
        }
        set
        {
            SetValue(DetailProperty, value);
        }
    }

    /// <summary>
    /// True shows the success check mark; false shows the caution sign.
    /// </summary>
    public bool IsSuccess
    {
        get
        {
            return (bool)GetValue(IsSuccessProperty);
        }
        set
        {
            SetValue(IsSuccessProperty, value);
        }
    }

    public bool IsWarning
    {
        get
        {
            return (bool)GetValue(IsWarningProperty);
        }
        private set
        {
            SetValue(IsWarningProperty, value);
        }
    }
    #endregion

    public ResultSummary()
    {
        InitializeComponent();
    }

    #region Static Methods
    private static void OnIsSuccessChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ((ResultSummary)sender).IsWarning = !(bool)e.NewValue;
    }
    #endregion
}
