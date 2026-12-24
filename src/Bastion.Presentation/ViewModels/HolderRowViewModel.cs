using System.Globalization;
using System.Windows.Input;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One program holding the chosen file or folder: its name, where it runs from, its
/// process number and kind, with the actions its kind allows. Apps can be asked to close
/// and ended; background processes ended; services only stopped through Windows.
/// </summary>
public sealed class HolderRowViewModel
{
    #region Properties
    public IHeldProcess Holder { get; }

    public string Name { get; }

    public string Detail { get; }

    public string ProcessText { get; }

    public string KindText { get; }

    public string? ExecutablePath { get; }

    /// <summary>
    /// The page's actions; each takes this row as its parameter.
    /// </summary>
    public ICommand? CloseAppCommand { get; init; }

    public ICommand? EndProcessCommand { get; init; }

    public ICommand? StopServiceCommand { get; init; }

    public bool IsService
    {
        get
        {
            return Holder.Kind == HolderKind.Service;
        }
    }

    public bool CanCloseApp
    {
        get
        {
            return Holder.Kind == HolderKind.App;
        }
    }

    public bool CanEndProcess
    {
        get
        {
            return Holder.Kind != HolderKind.Service;
        }
    }

    public string ProcessNumber
    {
        get
        {
            return Holder.ProcessId.ToString(CultureInfo.CurrentCulture);
        }
    }
    #endregion

    public HolderRowViewModel(IHeldProcess holder, string processText, string kindText)
    {
        Holder = holder;
        Name = holder.Name;
        Detail = holder.Kind == HolderKind.Service ? holder.ServiceName ?? string.Empty : holder.ImagePath ?? string.Empty;
        ProcessText = processText;
        KindText = kindText;
        ExecutablePath = holder.ImagePath;
    }
}
