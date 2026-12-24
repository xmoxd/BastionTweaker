using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// A throwaway self-signed certificate made in the guest for the vault steps, written as a
/// password-protected .pfx. It is never added to a certificate store.
/// </summary>
public static class TestCertificate
{
    #region Static Methods
    /// <summary>
    /// Writes the .pfx and returns its thumbprint.
    /// </summary>
    public static string WritePfx(string path, string subject, DateTimeOffset notAfter, string password)
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new CertificateRequest($"CN={subject}, O=Bastion E2E", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(notAfter.AddDays(-30), notAfter);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, certificate.Export(X509ContentType.Pkcs12, password));
        return certificate.Thumbprint;
    }

    /// <summary>
    /// True when a certificate with this thumbprint is in any of the user's or the
    /// machine's stores.
    /// </summary>
    public static bool IsInAnyStore(string thumbprint)
    {
        foreach (StoreLocation location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            foreach (StoreName name in Enum.GetValues<StoreName>())
            {
                try
                {
                    using X509Store store = new X509Store(name, location);
                    store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);

                    if (store.Certificates.Find(X509FindType.FindByThumbprint, thumbprint, false).Count > 0)
                        return true;
                }
                catch (CryptographicException)
                {
                    // A store that does not exist on this machine holds nothing.
                }
            }
        }

        return false;
    }
    #endregion
}
