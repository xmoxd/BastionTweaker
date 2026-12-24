using Bastion.Vault.Enums;

namespace Bastion.Vault.Model;

/// <summary>
/// What a certificate or key file says about itself. <see cref="NeedsPassword"/> is true
/// for a protected .pfx or .p12 opened without its password.
/// </summary>
public sealed record CertificateDetails(CertificateFileKind Kind, string Subject, string Issuer, DateTimeOffset? NotBefore, DateTimeOffset? NotAfter, string Thumbprint, bool HasPrivateKey, bool NeedsPassword)
{
    #region Static Methods
    public static CertificateDetails Unknown(bool needsPassword)
    {
        return new CertificateDetails(CertificateFileKind.NotRecognised, string.Empty, string.Empty, null, null, string.Empty, false, needsPassword);
    }
    #endregion
}
