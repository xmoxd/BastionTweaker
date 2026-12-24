namespace Bastion.Vault.Interfaces;

/// <summary>
/// The Windows clipboard, as the vault uses it. <see cref="SetSecret"/> puts text there
/// marked so it stays out of clipboard history and is not synced to other devices.
/// <see cref="SequenceNumber"/> changes every time anything is copied.
/// </summary>
public interface IClipboardAccess
{
    public void SetSecret(string text);

    public uint SequenceNumber();

    public void Clear();
}
