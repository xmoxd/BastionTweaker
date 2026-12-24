using Bastion.Core.Enums;
using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One tweak: its name, one-line explanation, risk, whether a restart is needed, and the
/// toggle. Flipping the toggle asks the page to apply or undo the tweak; when that does
/// not happen, the toggle goes back without asking again.
/// </summary>
public sealed partial class TweakRowViewModel : ObservableObject
{
    #region Fields
    private readonly Func<TweakRowViewModel, bool, Task> changeState;
    private bool isRestoring;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsOn { get; set; }

    [ObservableProperty]
    public partial bool CanToggle { get; set; } = true;
    #endregion

    #region Properties
    public TweakDefinition Definition { get; }

    public string Name { get; }

    public string Explanation { get; }

    public string RiskText { get; }

    public bool IsSafe
    {
        get
        {
            return Definition.Risk == TweakRisk.Safe;
        }
    }

    public Recommendation RiskBadge
    {
        get
        {
            return IsSafe ? Recommendation.Keep : Recommendation.YourChoice;
        }
    }

    public bool RestartNeeded
    {
        get
        {
            return Definition.RequiresRestart;
        }
    }

    public string RestartText { get; }
    #endregion

    public TweakRowViewModel(TweakStatus status, string name, string explanation, string riskText, string restartText, Func<TweakRowViewModel, bool, Task> changeState)
    {
        Definition = status.Definition;
        Name = name;
        Explanation = explanation;
        RiskText = riskText;
        RestartText = restartText;
        this.changeState = changeState;
        Restore(status.State == TweakState.On);
    }

    #region Public Methods
    /// <summary>
    /// Puts the toggle to the given state without changing the tweak.
    /// </summary>
    public void Restore(bool on)
    {
        isRestoring = true;
        IsOn = on;
        isRestoring = false;
    }
    #endregion

    #region Partial Methods
    partial void OnIsOnChanged(bool value)
    {
        if (isRestoring)
            return;

        _ = changeState(this, value);
    }
    #endregion
}
