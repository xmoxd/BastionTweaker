using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Bastion.Windows.Signing;

/// <summary>
/// The organisation that signed a file, read only when Windows verifies the signature, so
/// a file carrying a copied or broken certificate never shows a trusted publisher.
///
/// The check runs offline (no revocation lookups, cached URLs only) and never shows UI.
/// </summary>
public static class AuthenticodeSigner
{
    #region Constants
    private const string OrganizationOid = "2.5.4.10";
    private const string CommonNameOid = "2.5.4.3";
    #endregion

    #region Static Methods
    /// <summary>
    /// The signer's organisation, or its common name when it has none; null when the file
    /// is unsigned or the signature does not verify.
    /// </summary>
    public static string? GetVerifiedPublisher(string path)
    {
        if (!IsTrusted(path))
            return null;

        try
        {
#pragma warning disable SYSLIB0057
            using X509Certificate2 certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
#pragma warning restore SYSLIB0057
            return NameOf(certificate.SubjectName, OrganizationOid) ?? NameOf(certificate.SubjectName, CommonNameOid);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static unsafe bool IsTrusted(string path)
    {
        Guid action = TrustNativeMethods.GenericVerifyV2;

        fixed (char* filePath = path)
        {
            TrustNativeMethods.WintrustFileInfo file = new TrustNativeMethods.WintrustFileInfo
            {
                Size = (uint)sizeof(TrustNativeMethods.WintrustFileInfo),
                FilePath = filePath
            };
            TrustNativeMethods.WintrustData data = new TrustNativeMethods.WintrustData
            {
                Size = (uint)sizeof(TrustNativeMethods.WintrustData),
                UiChoice = TrustNativeMethods.UiNone,
                RevocationChecks = TrustNativeMethods.RevokeNone,
                UnionChoice = TrustNativeMethods.ChoiceFile,
                File = &file,
                StateAction = TrustNativeMethods.StateActionVerify,
                ProviderFlags = TrustNativeMethods.CacheOnlyUrlRetrieval
            };

            int result = TrustNativeMethods.WinVerifyTrust(-1, &action, &data);
            data.StateAction = TrustNativeMethods.StateActionClose;
            _ = TrustNativeMethods.WinVerifyTrust(-1, &action, &data);
            return result == 0;
        }
    }

    private static string? NameOf(X500DistinguishedName name, string oid)
    {
        foreach (X500RelativeDistinguishedName part in name.EnumerateRelativeDistinguishedNames())
        {
            if (string.Equals(part.GetSingleElementType().Value, oid, StringComparison.Ordinal))
            {
                string? value = part.GetSingleElementValue()?.Trim();

                if (!string.IsNullOrEmpty(value))
                    return value;
            }
        }

        return null;
    }
    #endregion
}
