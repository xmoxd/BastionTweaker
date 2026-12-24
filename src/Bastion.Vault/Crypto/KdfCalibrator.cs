using System.Diagnostics;
using Bastion.Vault.Format;

namespace Bastion.Vault.Crypto;

/// <summary>
/// Picks Argon2id settings on first run: starting at the floor (64 MiB, 3 passes), memory
/// doubles up to 512 MiB while a derivation takes under the target, then passes rise until
/// it takes about the target. The result never goes below the floor or above the limits.
/// </summary>
public static class KdfCalibrator
{
    #region Constants
    private const uint MemoryCeilingKiB = 512 * 1024;
    #endregion

    #region Static Fields
    private static readonly TimeSpan target = TimeSpan.FromMilliseconds(500);
    #endregion

    #region Static Methods
    public static KdfParameters Calibrate()
    {
        byte[] salt = VaultCrypto.RandomBytes(VaultLimits.SaltLength);
        return Calibrate(parameters => Measure(parameters, salt), target);
    }

    /// <summary>
    /// The calibration itself, with the timing passed in so it can be tested.
    /// </summary>
    public static KdfParameters Calibrate(Func<KdfParameters, TimeSpan> measure, TimeSpan goal)
    {
        KdfParameters current = KdfParameters.Minimum;
        TimeSpan time = measure(current);

        while (time * 2 <= goal && current.MemoryKiB * 2 <= MemoryCeilingKiB)
        {
            current = current with { MemoryKiB = current.MemoryKiB * 2 };
            time = measure(current);
        }

        if (time >= goal)
            return current;

        TimeSpan perPass = time / current.Passes;
        uint passes = perPass <= TimeSpan.Zero ? VaultLimits.MaximumPasses : (uint)Math.Clamp(Math.Round(goal / perPass), VaultLimits.MinimumPasses, VaultLimits.MaximumPasses);
        return current with { Passes = passes };
    }

    private static TimeSpan Measure(KdfParameters parameters, byte[] salt)
    {
        Stopwatch watch = Stopwatch.StartNew();
        using (VaultCrypto.DeriveFromPassword("calibration", salt, parameters))
        {
        }

        return watch.Elapsed;
    }
    #endregion
}
