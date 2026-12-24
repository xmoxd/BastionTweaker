using System.Collections.ObjectModel;
using Bastion.Core.Enums;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One group on the Tweaks page: a heading with a caption, then its rows. A group with no
/// tweak for this Windows build is hidden.
/// </summary>
public sealed partial class TweakGroupViewModel : ObservableObject
{
    #region Bindable Properties
    [ObservableProperty]
    public partial bool HasRows { get; set; }
    #endregion

    #region Properties
    public TweakGroup Group { get; }

    public string Heading { get; }

    public string Detail { get; }

    public ObservableCollection<TweakRowViewModel> Rows { get; } = [];
    #endregion

    public TweakGroupViewModel(TweakGroup group, string heading, string detail)
    {
        Group = group;
        Heading = heading;
        Detail = detail;
    }
}
