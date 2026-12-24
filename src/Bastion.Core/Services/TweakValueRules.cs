using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// How a tweak's values are compared, filled in and checked. An applied value may name
/// measurements in braces; when detecting, each one matches any text on one line, so a
/// fixed page file still counts as on after its measured size changes.
/// </summary>
public static partial class TweakValueRules
{
    #region Constants
    public const string Enabled = "enabled";
    public const string Disabled = "disabled";
    private const int LongestPreviousText = 2048;
    #endregion

    #region Static Fields
    private static readonly TimeSpan matchTimeout = TimeSpan.FromMilliseconds(250);
    #endregion

    #region Static Methods
    /// <summary>
    /// The applied value with its measurements filled in; null when one is unknown.
    /// </summary>
    public static TweakValue? ResolveApplied(TweakOperation operation, ITweakMeasurements measurements)
    {
        bool isKnown = true;
        string text = MeasurementName().Replace(operation.Applied, match =>
        {
            string? value = measurements.Resolve(match.Groups[1].Value);
            isKnown &= value != null;
            return value ?? string.Empty;
        });

        return isKnown ? new TweakValue(TypeOf(operation), text) : null;
    }

    public static bool MatchesApplied(TweakOperation operation, TweakValue? current)
    {
        if (current == null || current.Type != TypeOf(operation))
            return false;

        if (!MeasurementName().IsMatch(operation.Applied))
            return string.Equals(Canonical(operation, current.Text), Canonical(operation, operation.Applied), StringComparison.OrdinalIgnoreCase);

        StringBuilder pattern = new StringBuilder("^");
        int position = 0;

        foreach (Match match in MeasurementName().Matches(operation.Applied))
        {
            pattern.Append(Regex.Escape(operation.Applied[position..match.Index])).Append(@"[^\n]+?");
            position = match.Index + match.Length;
        }

        pattern.Append(Regex.Escape(operation.Applied[position..])).Append('$');
        return Regex.IsMatch(current.Text, pattern.ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, matchTimeout);
    }

    /// <summary>
    /// What undo writes without a usable previous value. Null means removing the registry
    /// value.
    /// </summary>
    public static TweakValue? DefaultOf(TweakOperation operation)
    {
        return operation.Default == null ? null : new TweakValue(TypeOf(operation), operation.Default);
    }

    /// <summary>
    /// Whether a recorded previous value may be written back: it must have the
    /// operation's type, and lie in the operation's allowed range or match its pattern. A
    /// value the catalog says nothing about is allowed only when it is the default.
    /// </summary>
    public static bool IsAllowedPrevious(TweakOperation operation, TweakPreviousValue previous)
    {
        if (previous.Missing)
            return operation.Kind == TweakOperationKind.RegistryValue;

        if (previous.Type != TypeOf(operation) || previous.Text.Length > LongestPreviousText)
            return false;

        if (operation.Kind == TweakOperationKind.ScheduledTask || operation.Kind == TweakOperationKind.OptionalFeature)
            return string.Equals(previous.Text, Enabled, StringComparison.Ordinal) || string.Equals(previous.Text, Disabled, StringComparison.Ordinal);

        if (previous.Type == RegistryValueType.Dword)
        {
            if (!uint.TryParse(previous.Text, NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
                return false;

            if (operation.PreviousMinimum != null || operation.PreviousMaximum != null)
                return number >= (operation.PreviousMinimum ?? 0) && number <= (operation.PreviousMaximum ?? uint.MaxValue);
        }
        else if (operation.PreviousPattern != null)
        {
            return Regex.IsMatch(previous.Text, "^(?:" + operation.PreviousPattern + ")$", RegexOptions.CultureInvariant, matchTimeout);
        }

        return operation.Default != null && string.Equals(Canonical(operation, previous.Text), Canonical(operation, operation.Default), StringComparison.Ordinal);
    }

    public static TweakValue ToValue(TweakPreviousValue previous)
    {
        return new TweakValue(previous.Type, previous.Text);
    }

    public static TweakPreviousValue ToPrevious(int index, TweakValue? value)
    {
        return value == null ? new TweakPreviousValue { Index = index, Missing = true } : new TweakPreviousValue { Index = index, Type = value.Type, Text = value.Text };
    }

    /// <summary>
    /// Registry values carry their declared type; the other kinds are text.
    /// </summary>
    public static RegistryValueType TypeOf(TweakOperation operation)
    {
        return operation.Kind == TweakOperationKind.RegistryValue ? operation.ValueType : RegistryValueType.Text;
    }

    /// <summary>
    /// DWORDs compare as numbers, so 0 and 00 are the same.
    /// </summary>
    private static string Canonical(TweakOperation operation, string text)
    {
        if (TypeOf(operation) == RegistryValueType.Dword && uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out uint number))
            return number.ToString(CultureInfo.InvariantCulture);

        return text;
    }

    [GeneratedRegex(@"\{([A-Za-z]+)\}")]
    private static partial Regex MeasurementName();
    #endregion
}
