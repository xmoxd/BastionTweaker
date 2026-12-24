namespace Bastion.Release.Enums;

/// <summary>
/// How far a set of commits moves the version: not at all, the patch number, the minor
/// number or the major number.
/// </summary>
public enum ReleaseBump
{
    None,
    Patch,
    Minor,
    Major
}
