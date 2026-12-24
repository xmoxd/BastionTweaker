using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface IUnlockJournal
{
    public void Write(UnlockChange change);

    public IReadOnlyList<UnlockChange> ReadAll();
}
