using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// The Windows folder picker Bastion opens from "Add folder" or "Browse folder": the path
/// is typed into its Folder box and "Select Folder" is clicked, as a person would.
/// </summary>
public static class FolderPicker
{
    #region Constants
    private const string DialogClass = "#32770";
    private const string FolderBoxId = "1152";
    private const string SelectButtonId = "1";
    private static readonly TimeSpan OpenLimit = TimeSpan.FromSeconds(60);
    #endregion

    #region Static Methods
    public static void Choose(BastionApp app, string folder)
    {
        AutomationElement dialog = app.FindOwnedWindow(DialogClass, OpenLimit);
        AutomationElement box = app.WaitFor(() => dialog.FindFirstDescendant(condition => condition.ByAutomationId(FolderBoxId).And(condition.ByControlType(ControlType.Edit))), OpenLimit, "the picker's Folder box");
        app.Type(box, folder);

        // Typing a whole path and selecting picks that folder; a picker that opened the folder
        // instead needs a second click.
        for (int attempt = 0; attempt < 3 && IsOpen(app); attempt++)
        {
            AutomationElement? select = dialog.FindFirstDescendant(condition => condition.ByAutomationId(SelectButtonId).And(condition.ByControlType(ControlType.Button)));

            if (select == null)
                break;

            app.Click(select);
            Thread.Sleep(1000);
        }

        app.WaitUntil(() => !IsOpen(app), OpenLimit, "the folder picker to close");
    }

    private static bool IsOpen(BastionApp app)
    {
        return app.TryFindOwnedWindow(DialogClass) != null;
    }
    #endregion
}
