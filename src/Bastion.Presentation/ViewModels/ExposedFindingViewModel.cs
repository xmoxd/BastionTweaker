using Bastion.Vault.Model;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One exposed secret found by the scan: what kind of thing it is and where, never the
/// value, with "Ignore" and "Move to vault".
/// </summary>
public sealed partial class ExposedFindingViewModel : ObservableObject
{
    #region Fields
    private readonly Func<ExposedFindingViewModel, Task> move;
    private readonly Action<ExposedFindingViewModel> ignore;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsBusy { get; set; }
    #endregion

    #region Properties
    public ExposedSecretFinding Finding { get; }

    public string Glyph { get; }

    public string KindText { get; }

    public string PlaceText { get; }
    #endregion

    public ExposedFindingViewModel(ExposedSecretFinding finding, string glyph, string kindText, string placeText, Func<ExposedFindingViewModel, Task> move, Action<ExposedFindingViewModel> ignore)
    {
        Finding = finding;
        Glyph = glyph;
        KindText = kindText;
        PlaceText = placeText;
        this.move = move;
        this.ignore = ignore;
    }

    #region Private Methods
    [RelayCommand]
    private async Task MoveAsync()
    {
        IsBusy = true;
        await move(this);
        IsBusy = false;
    }

    [RelayCommand]
    private void Ignore()
    {
        ignore(this);
    }
    #endregion
}
