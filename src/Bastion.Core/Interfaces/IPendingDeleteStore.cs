using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface IPendingDeleteStore
{
    public IReadOnlyList<PendingDelete> ReadAll();

    public void Add(PendingDelete request);

    public void Remove(string id);
}
