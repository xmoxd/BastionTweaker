using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The desktop user's own record of vault and subscription actions, kept in their
/// profile rather than in Bastion's machine-wide folder, since titles are personal.
/// </summary>
public interface IPersonalJournal
{
    public void Write(PersonalChange change);

    public IReadOnlyList<PersonalChange> ReadAll();
}
