using System.Globalization;
using System.Windows.Input;
using Bastion.Core.Models;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One app in Close to free more: its name, how much memory its processes use, whether it
/// has a window, and the button that closes it (with a window) or ends it (without).
/// </summary>
public sealed class MemoryAppRowViewModel
{
    #region Properties
    public MemoryApp App { get; }

    public string Name { get; }

    public string Detail { get; }

    public string ButtonText { get; }

    public string ButtonName { get; }

    public string AutomationId { get; }

    public ICommand Command { get; }

    public string Initial
    {
        get
        {
            return Name.Length == 0 ? string.Empty : Name[..1].ToUpper(CultureInfo.CurrentCulture);
        }
    }
    #endregion

    public MemoryAppRowViewModel(MemoryApp app, string name, string detail, string buttonText, string buttonName, string automationId, ICommand command)
    {
        App = app;
        Name = name;
        Detail = detail;
        ButtonText = buttonText;
        ButtonName = buttonName;
        AutomationId = automationId;
        Command = command;
    }
}
