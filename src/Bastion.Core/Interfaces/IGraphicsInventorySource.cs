using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Reads the graphics cards, displays and graphics settings without changing any of them.
/// </summary>
public interface IGraphicsInventorySource
{
    public GraphicsInventory Read();
}
