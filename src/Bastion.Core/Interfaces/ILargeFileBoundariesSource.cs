using Bastion.Core.Services;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Works out, from this machine as it is now, where Large files may look and what a move
/// may take.
/// </summary>
public interface ILargeFileBoundariesSource
{
    public LargeFileBoundaries GetBoundaries();
}
