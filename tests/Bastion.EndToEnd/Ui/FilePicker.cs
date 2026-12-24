using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// The Windows open and save pickers Bastion opens for files: the full path is typed into
/// the File name box and Enter is pressed, as a person would. A save target is removed
/// first by the step, so Windows never asks to replace it.
/// </summary>
public static class FilePicker
{
    #region Constants
    private const string DialogClass = "#32770";
    private const string OpenNameId = "1148";
    private const string SaveNameId = "1001";
    private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(60);
    #endregion

    #region Static Methods
    public static void Choose(BastionApp app, string path)
    {
        AutomationElement dialog = app.FindOwnedWindow(DialogClass, OpenLimit);
        AutomationElement box = app.WaitFor(() => NameBox(dialog), OpenLimit, "the picker's File name box");
        app.Type(box, path);
        app.PressEnter();
        app.WaitUntil(() => app.TryFindOwnedWindow(DialogClass) == null, OpenLimit, "the file picker to close");
    }

    private static AutomationElement? NameBox(AutomationElement dialog)
    {
        foreach (string id in new[] { SaveNameId, OpenNameId })
        {
            AutomationElement? box = dialog.FindFirstDescendant(condition => condition.ByAutomationId(id).And(condition.ByControlType(ControlType.Edit)));

            if (box != null)
                return box;
        }

        return dialog.FindAllDescendants(condition => condition.ByControlType(ControlType.Edit)).FirstOrDefault(edit => (edit.Properties.Name.ValueOrDefault ?? string.Empty).StartsWith("File name", StringComparison.OrdinalIgnoreCase));
    }
    #endregion
}
