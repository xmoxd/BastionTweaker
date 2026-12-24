namespace Bastion.Core.Models;

/// <summary>
/// What the Home page suggests: third-party services that are safe to turn off, apps that
/// have not been used for 90 days, and startup apps that can wait until they are needed.
/// </summary>
public sealed record SuggestionCounts(int Services, int Apps, int Startup)
{
    #region Properties
    public bool IsEmpty
    {
        get
        {
            return Services == 0 && Apps == 0 && Startup == 0;
        }
    }
    #endregion
}
