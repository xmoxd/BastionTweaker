using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One group on the Startup page: a heading with a caption, then its rows or a line
/// saying there are none.
/// </summary>
public sealed partial class StartupGroupViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool HasEntries { get; set; }

    [ObservableProperty]
    public partial string EmptyText { get; set; }
    #endregion

    #region Properties
    public StartupGroup Group { get; }

    public string Heading { get; }

    public string Detail { get; }

    public ObservableCollection<StartupEntryViewModel> Entries { get; } = [];

    public bool IsEmpty
    {
        get
        {
            return !HasEntries;
        }
    }
    #endregion

    public StartupGroupViewModel(StartupGroup group, string heading, string detail, string emptyText)
    {
        Group = group;
        Heading = heading;
        Detail = detail;
        EmptyText = emptyText;
    }
}
