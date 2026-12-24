using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// A dialog Bastion shows over its window: its texts and its three buttons, which WinUI
/// names PrimaryButton, SecondaryButton and CloseButton.
/// </summary>
public sealed class AppDialog
{
    #region Fields
    private readonly BastionApp app;
    #endregion

    #region Properties
    public AutomationElement Element { get; }

    public IReadOnlyList<string> Texts
    {
        get
        {
            return Element.FindAllDescendants(condition => condition.ByControlType(ControlType.Text)).Select(text => text.Properties.Name.ValueOrDefault ?? string.Empty).Where(text => text.Length > 0).ToList();
        }
    }
    #endregion

    public AppDialog(BastionApp app, AutomationElement element)
    {
        this.app = app;
        Element = element;
    }

    #region Public Methods
    public bool Shows(string text)
    {
        return Texts.Any(shown => shown.Contains(text, StringComparison.Ordinal));
    }

    public string ButtonText(string buttonId)
    {
        AutomationElement? button = Element.FindFirstDescendant(condition => condition.ByAutomationId(buttonId));
        return button?.Properties.Name.ValueOrDefault ?? string.Empty;
    }

    public void Press(string buttonId)
    {
        AutomationElement button = app.WaitFor(() => Element.FindFirstDescendant(condition => condition.ByAutomationId(buttonId)), null, $"the dialog button {buttonId}");
        app.Click(button);
        app.WaitUntil(() => !app.HasDialog(), TimeSpan.FromSeconds(20), "the dialog to close");
    }

    public void Confirm()
    {
        Press("PrimaryButton");
    }

    public void Cancel()
    {
        Press("CloseButton");
    }
    #endregion
}
