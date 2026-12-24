using System.Globalization;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// The English words of the automatic scan notification, matching the Figma Notification
/// frame: "Bastion found 12.4 GB you can clean", then what is safe, what needs
/// review and whether anything was deleted.
/// </summary>
public static class AutoScanNotificationText
{
    #region Static Methods
    public static string Title(AutoScanSummary summary)
    {
        long found = summary.SafeBytes + summary.ReviewBytes;

        if (summary.Cleaned)
            return string.Create(CultureInfo.InvariantCulture, $"Bastion cleaned {SizeText.FormatBrief(summary.CleanedBytes)}");

        if (found == 0)
            return "Bastion found nothing to clean";

        return string.Create(CultureInfo.InvariantCulture, $"Bastion found {SizeText.FormatBrief(found)} you can clean");
    }

    public static string Body(AutoScanSummary summary)
    {
        List<string> sentences = [];

        if (summary.Cleaned)
        {
            sentences.Add("Only items marked safe were cleaned.");

            if (summary.ReviewBytes > 0)
                sentences.Add(string.Create(CultureInfo.InvariantCulture, $"{SizeText.FormatBrief(summary.ReviewBytes)} needs your review."));
        }
        else if (summary.SafeBytes + summary.ReviewBytes > 0)
        {
            if (summary.SafeBytes > 0)
                sentences.Add(string.Create(CultureInfo.InvariantCulture, $"{SizeText.FormatBrief(summary.SafeBytes)} is safe to clean."));

            if (summary.ReviewBytes > 0)
                sentences.Add(string.Create(CultureInfo.InvariantCulture, $"{SizeText.FormatBrief(summary.ReviewBytes)} needs your review."));

            sentences.Add("Nothing was deleted.");
        }

        if (summary.ResetTweakCount == 1)
            sentences.Add("1 tweak was reset by Windows.");
        else if (summary.ResetTweakCount > 1)
            sentences.Add(string.Create(CultureInfo.InvariantCulture, $"{summary.ResetTweakCount} tweaks were reset by Windows."));

        return string.Join(' ', sentences);
    }
    #endregion
}
