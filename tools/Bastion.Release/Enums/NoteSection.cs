namespace Bastion.Release.Enums;

/// <summary>
/// The heading a commit is listed under in the release notes; Hidden commits are not listed.
/// </summary>
public enum NoteSection
{
    Hidden,
    New,
    Improved,
    Fixed
}
