using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

public interface IWindowsVersionSource
{
    public WindowsVersion Read();
}
