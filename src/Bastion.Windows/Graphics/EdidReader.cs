using Bastion.Core.Enums;

namespace Bastion.Windows.Graphics;

/// <summary>
/// Reads what a display's EDID says about variable refresh. The signs looked for, in order:
/// an AMD FreeSync or HDMI Forum block with a refresh range, a DisplayID Adaptive-Sync
/// block, or a range-limits descriptor wide enough to be a variable refresh range (from
/// 48 Hz or lower up to 90 Hz or higher). A narrow range means no variable refresh; with no
/// sign at all the support is unknown.
/// </summary>
public static class EdidReader
{
    #region Constants
    private const int BlockSize = 128;
    private const byte RangeLimitsTag = 0xFD;
    private const byte CtaExtensionTag = 0x02;
    private const byte DisplayIdExtensionTag = 0x70;
    private const byte VendorSpecificTag = 3;
    private const byte AdaptiveSyncBlockTag = 0x2B;
    private const int WideRangeLowestMinimum = 48;
    private const int WideRangeLowestMaximum = 90;
    private const int NarrowRangeSpan = 30;
    #endregion

    #region Static Methods
    public static (VariableRefreshSupport Support, int? Minimum, int? Maximum) ReadVariableRefresh(byte[]? edid)
    {
        if (edid == null || edid.Length < BlockSize)
            return (VariableRefreshSupport.Unknown, null, null);

        (int Minimum, int Maximum)? range = ReadRangeLimits(edid);

        for (int block = 1; (block + 1) * BlockSize <= edid.Length; block++)
        {
            int start = block * BlockSize;
            if (edid[start] == CtaExtensionTag)
            {
                (int Minimum, int Maximum)? vendor = ReadCtaVariableRange(edid, start);
                if (vendor != null)
                    return (VariableRefreshSupport.Supported, vendor.Value.Minimum, vendor.Value.Maximum);
            }
            else if (edid[start] == DisplayIdExtensionTag && HasAdaptiveSyncBlock(edid, start))
            {
                return (VariableRefreshSupport.Supported, range?.Minimum, range?.Maximum);
            }
        }

        if (range == null)
            return (VariableRefreshSupport.Unknown, null, null);

        if (range.Value.Minimum <= WideRangeLowestMinimum && range.Value.Maximum >= WideRangeLowestMaximum)
            return (VariableRefreshSupport.Supported, range.Value.Minimum, range.Value.Maximum);

        return range.Value.Maximum - range.Value.Minimum < NarrowRangeSpan ? (VariableRefreshSupport.NotSupported, null, null) : (VariableRefreshSupport.Unknown, null, null);
    }

    private static (int Minimum, int Maximum)? ReadRangeLimits(byte[] edid)
    {
        for (int offset = 54; offset <= 108; offset += 18)
        {
            if (edid[offset] != 0 || edid[offset + 1] != 0 || edid[offset + 3] != RangeLimitsTag)
                continue;

            byte flags = edid[offset + 4];
            int minimum = edid[offset + 5] + ((flags & 0x01) != 0 && (flags & 0x02) != 0 ? 255 : 0);
            int maximum = edid[offset + 6] + ((flags & 0x02) != 0 ? 255 : 0);
            if (maximum > 0 && minimum <= maximum)
                return (minimum, maximum);
        }

        return null;
    }

    private static (int Minimum, int Maximum)? ReadCtaVariableRange(byte[] edid, int start)
    {
        int end = start + edid[start + 2];
        int offset = start + 4;
        while (offset < end && offset < start + BlockSize - 1)
        {
            int tag = edid[offset] >> 5;
            int length = edid[offset] & 0x1F;
            if (tag == VendorSpecificTag && length >= 3 && offset + length < edid.Length)
            {
                int oui = edid[offset + 1] | (edid[offset + 2] << 8) | (edid[offset + 3] << 16);
                // AMD FreeSync: OUI 00-00-1A, minimum and maximum refresh at bytes 6 and 7.
                if (oui == 0x00001A && length >= 7 && edid[offset + 6] > 0 && edid[offset + 7] > edid[offset + 6])
                    return (edid[offset + 6], edid[offset + 7]);
                // HDMI Forum: OUI C4-5D-D8, VRRmin in byte 9 and VRRmax in bytes 9 and 10.
                if (oui == 0xC45DD8 && length >= 10)
                {
                    int vrrMinimum = edid[offset + 9] & 0x3F;
                    int vrrMaximum = ((edid[offset + 9] & 0xC0) << 2) | edid[offset + 10];
                    if (vrrMinimum > 0 && vrrMaximum > vrrMinimum)
                        return (vrrMinimum, vrrMaximum);
                }
            }

            offset += length + 1;
        }

        return null;
    }

    private static bool HasAdaptiveSyncBlock(byte[] edid, int start)
    {
        int length = edid[start + 2];
        int offset = start + 5;
        int end = Math.Min(start + 5 + length, start + BlockSize - 1);
        while (offset + 2 < end)
        {
            if (edid[offset] == AdaptiveSyncBlockTag)
                return true;
            offset += 3 + edid[offset + 2];
        }

        return false;
    }
    #endregion
}
