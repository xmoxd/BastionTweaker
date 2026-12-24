using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

public sealed partial class ServiceRow : UserControl
{
    #region Static Fields
    public static readonly DependencyProperty ItemProperty = DependencyProperty.Register(nameof(Item), typeof(ServiceRowViewModel), typeof(ServiceRow), new PropertyMetadata(null));

    public static readonly DependencyProperty IsEditableProperty = DependencyProperty.Register(nameof(IsEditable), typeof(bool), typeof(ServiceRow), new PropertyMetadata(true, OnIsEditableChanged));
    #endregion

    #region Properties
    public ServiceRowViewModel? Item
    {
        get
        {
            return (ServiceRowViewModel?)GetValue(ItemProperty);
        }
        set
        {
            SetValue(ItemProperty, value);
        }
    }

    /// <summary>
    /// False for Windows services: the start type shows as text, with no badge or button.
    /// </summary>
    public bool IsEditable
    {
        get
        {
            return (bool)GetValue(IsEditableProperty);
        }
        set
        {
            SetValue(IsEditableProperty, value);
        }
    }

    public bool IsReadOnly
    {
        get
        {
            return !IsEditable;
        }
    }
    #endregion

    public ServiceRow()
    {
        InitializeComponent();
    }

    #region Static Methods
    private static void OnIsEditableChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        ServiceRow row = (ServiceRow)sender;
        row.Bindings.Update();
    }
    #endregion
}
