using Bastion.Core.Interfaces;

namespace Bastion.Tests.Doubles;

public sealed class FakePowerSettings : IPowerSettings
{
    #region Properties
    public bool HibernationEnabled { get; set; } = true;

    public bool HibernationAvailable { get; set; } = true;

    public string FileType { get; set; } = "full";
    #endregion

    #region Public Methods
    public bool IsHibernationEnabled()
    {
        return HibernationEnabled;
    }

    public bool IsHibernationAvailable()
    {
        return HibernationAvailable;
    }

    public string? ReadHibernationFileType()
    {
        return FileType;
    }

    public void SetHibernationFileType(string type)
    {
        FileType = type;
    }
    #endregion
}
