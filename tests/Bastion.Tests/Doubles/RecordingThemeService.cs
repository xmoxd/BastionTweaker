using Bastion.Core.Enums;
using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

public sealed class RecordingThemeService : IThemeService
{
    #region Properties
    public List<AppTheme> Applied { get; } = [];
    #endregion

    #region Public Methods
    public void Apply(AppTheme theme)
    {
        Applied.Add(theme);
    }
    #endregion
}
