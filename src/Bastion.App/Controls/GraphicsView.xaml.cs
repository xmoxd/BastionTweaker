using Bastion.App.Enums;
using Bastion.Core.Enums;
using Bastion.Presentation.ViewModels;
using Microsoft.UI.Xaml.Controls;

namespace Bastion.App.Controls;

/// <summary>
/// The Gaming page's Graphics tab. It is read when the tab is chosen, not when the page
/// opens, since reading the driver settings takes a moment.
/// </summary>
public sealed partial class GraphicsView : UserControl
{
    #region Properties
    public GraphicsViewModel ViewModel { get; }
    #endregion

    public GraphicsView()
    {
        ViewModel = App.GetService<GraphicsViewModel>();
        InitializeComponent();
    }

    #region Static Methods
    /// <summary>
    /// High confidence is green, medium neutral and low amber, as in the Figma frame.
    /// </summary>
    public static PillTone ToneOf(AdviceConfidence confidence)
    {
        return confidence switch
        {
            AdviceConfidence.High => PillTone.Success,
            AdviceConfidence.Medium => PillTone.Neutral,
            _ => PillTone.Caution
        };
    }
    #endregion
}
