using System.Runtime.InteropServices;
using System.Text;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// Reads the manifest Windows uses when it starts an exe: the RT_MANIFEST resource built
/// into the file, which decides whether Windows asks for administrator rights.
/// </summary>
public static class ExeManifest
{
    #region Static Methods
    public static string? Read(string exePath)
    {
        IntPtr module = NativeMethods.LoadLibraryExW(exePath, IntPtr.Zero, NativeMethods.LoadAsDataFile);

        if (module == IntPtr.Zero)
            return null;

        try
        {
            IntPtr resource = NativeMethods.FindResourceW(module, 1, NativeMethods.ManifestResourceType);

            if (resource == IntPtr.Zero)
                return null;

            IntPtr loaded = NativeMethods.LoadResource(module, resource);
            IntPtr data = NativeMethods.LockResource(loaded);
            int size = (int)NativeMethods.SizeofResource(module, resource);
            byte[] bytes = new byte[size];
            Marshal.Copy(data, bytes, 0, size);
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            NativeMethods.FreeLibrary(module);
        }
    }
    #endregion
}
