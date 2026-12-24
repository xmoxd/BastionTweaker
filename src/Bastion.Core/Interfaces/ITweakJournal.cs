using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface ITweakJournal
{
    public void Write(TweakChange change);

    public IReadOnlyList<TweakChange> ReadAll();
}
