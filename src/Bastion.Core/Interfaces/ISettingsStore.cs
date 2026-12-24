using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps the app's settings between runs.
/// </summary>
public interface ISettingsStore
{
    public AppSettings Load();

    public void Save(AppSettings settings);
}
