using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;

namespace Bastion.Vault.Services;

/// <summary>
/// Reads the subject, issuer, dates and thumbprint of a certificate file without
/// installing anything: certificates are parsed in memory, and a .pfx or .p12 is opened
/// with an ephemeral key set, so no key container or certificate store entry is ever made.
/// Key-only files (.key, .ppk, a private-key PEM) are recognised as keys.
/// </summary>
public static class CertificateInspector
{
    #region Constants
    private const string PemCertificateHeader = "-----BEGIN CERTIFICATE-----";
    #endregion

    #region Static Methods
    public static CertificateDetails Inspect(ReadOnlySpan<byte> contents, string fileName, string? password)
    {
        string extension = Path.GetExtension(fileName);

        if (string.Equals(extension, ".pfx", StringComparison.OrdinalIgnoreCase) || string.Equals(extension, ".p12", StringComparison.OrdinalIgnoreCase))
            return InspectPkcs12(contents, password);

        string text = Encoding.UTF8.GetString(contents.Length > 1024 * 1024 ? contents[..(1024 * 1024)] : contents);

        if (text.Contains(PemCertificateHeader, StringComparison.Ordinal))
        {
            try
            {
                using X509Certificate2 certificate = X509Certificate2.CreateFromPem(text);
                return Describe(certificate, SecretPatterns.ContainsPrivateKeyHeader(text));
            }
            catch (CryptographicException)
            {
                return CertificateDetails.Unknown(false);
            }
        }

        if (SecretPatterns.ContainsPrivateKeyHeader(text))
            return new CertificateDetails(CertificateFileKind.PrivateKey, string.Empty, string.Empty, null, null, string.Empty, true, false);

        try
        {
            using X509Certificate2 certificate = X509CertificateLoader.LoadCertificate(contents);
            return Describe(certificate, false);
        }
        catch (CryptographicException)
        {
            return CertificateDetails.Unknown(false);
        }
    }

    private static CertificateDetails InspectPkcs12(ReadOnlySpan<byte> contents, string? password)
    {
        try
        {
            X509Certificate2Collection certificates = X509CertificateLoader.LoadPkcs12Collection(contents, password, X509KeyStorageFlags.EphemeralKeySet);

            try
            {
                X509Certificate2? leaf = certificates.FirstOrDefault(certificate => certificate.HasPrivateKey) ?? certificates.FirstOrDefault();
                return leaf == null ? CertificateDetails.Unknown(false) : Describe(leaf, leaf.HasPrivateKey);
            }
            finally
            {
                foreach (X509Certificate2 certificate in certificates)
                    certificate.Dispose();
            }
        }
        catch (CryptographicException)
        {
            return CertificateDetails.Unknown(true);
        }
    }

    private static CertificateDetails Describe(X509Certificate2 certificate, bool hasPrivateKey)
    {
        return new CertificateDetails(CertificateFileKind.Certificate, certificate.Subject, certificate.Issuer, new DateTimeOffset(certificate.NotBefore.ToUniversalTime(), TimeSpan.Zero), new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero), certificate.Thumbprint, hasPrivateKey, false);
    }
    #endregion
}
