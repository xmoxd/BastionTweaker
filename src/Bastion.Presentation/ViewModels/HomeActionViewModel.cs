using System.Windows.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One line on Home's "Recommended" card: what can be done, why, and the button that does it.
/// </summary>
public sealed class HomeActionViewModel
{
    #region Properties
    public string Glyph { get; }

    public string Title { get; }

    public string Detail { get; }

    public string ButtonText { get; }

    public ICommand Command { get; }

    public string AutomationId { get; }
    #endregion

    public HomeActionViewModel(string glyph, string title, string detail, string buttonText, ICommand command, string automationId)
    {
        Glyph = glyph;
        Title = title;
        Detail = detail;
        ButtonText = buttonText;
        Command = command;
        AutomationId = automationId;
    }
}
