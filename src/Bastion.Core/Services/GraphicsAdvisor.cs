using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Matches the catalog's graphics recommendations against what was read. Recommendations
/// only: nothing here changes a setting.
///
/// A rule about an Nvidia driver setting applies only with an Nvidia card. When the
/// driver's settings could not be read it still applies, saying "Not read", so the person
/// can check it; when they were read it applies only if the setting differs from the
/// suggestion. The driver is judged old by its date alone, since Bastion does not go online.
/// </summary>
public sealed class GraphicsAdvisor
{
    #region Constants
    public const string BuiltInKey = "builtIn";
    private const int DefaultDriverAgeDays = 180;
    #endregion

    #region Fields
    private readonly IGraphicsCatalogSource catalogSource;
    private readonly TimeProvider timeProvider;
    #endregion

    public GraphicsAdvisor(IGraphicsCatalogSource catalogSource, TimeProvider timeProvider)
    {
        this.catalogSource = catalogSource;
        this.timeProvider = timeProvider;
    }

    #region Public Methods
    public IReadOnlyList<GraphicsAdvice> Advise(GraphicsInventory inventory)
    {
        List<GraphicsAdvice> advice = [];
        GraphicsCard? nvidia = inventory.Cards.FirstOrDefault(card => card.Vendor == GpuVendor.Nvidia);
        bool frameGeneration = nvidia != null && nvidia.SupportsFrameGeneration;

        foreach (GraphicsRule rule in catalogSource.Load().Rules)
        {
            if (rule.RequiresNvidia && nvidia == null)
                continue;

            Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
            bool? applies = Evaluate(rule, inventory, nvidia, values);
            if (applies == false)
                continue;

            bool withFrameGeneration = frameGeneration && rule.ConfidenceWithFrameGeneration != null;
            string reason = withFrameGeneration && rule.ReasonWithFrameGeneration != null ? rule.ReasonWithFrameGeneration : rule.Reason;
            if (rule.BuiltInNote != null && values.ContainsKey(BuiltInKey))
                reason += " " + rule.BuiltInNote;

            advice.Add(new GraphicsAdvice
            {
                Rule = rule,
                Confidence = withFrameGeneration ? rule.ConfidenceWithFrameGeneration!.Value : rule.Confidence,
                Reason = Fill(reason, values),
                NowNotRead = applies == null,
                Values = values
            });
        }

        return advice;
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// True when the rule applies, false when it does not, null when it may apply but the
    /// setting it is about could not be read.
    /// </summary>
    private bool? Evaluate(GraphicsRule rule, GraphicsInventory inventory, GraphicsCard? nvidia, Dictionary<string, string> values)
    {
        NvidiaGlobalSettings? settings = inventory.NvidiaState == NvidiaSettingsState.Read ? inventory.Nvidia : null;
        DisplayInfo? variable = inventory.Displays.Where(d => d.VariableRefresh == VariableRefreshSupport.Supported).OrderByDescending(d => d.IsPrimary).FirstOrDefault();

        switch (rule.Condition)
        {
            case GraphicsCondition.DisplayBelowHighestRefresh:
            {
                DisplayInfo? display = inventory.Displays.Where(d => d.HighestRefreshHz > d.RefreshHz).OrderByDescending(d => d.IsPrimary).FirstOrDefault();
                if (display == null)
                    return false;
                values["display"] = display.Name;
                values["refresh"] = Number(display.RefreshHz);
                values["highest"] = Number(display.HighestRefreshHz);
                if (display.IsBuiltIn)
                    values[BuiltInKey] = "true";
                return true;
            }

            case GraphicsCondition.VariableRefreshWithoutVerticalSync:
                if (variable == null && settings?.GSync != true)
                    return false;
                if (settings == null)
                    return null;
                if (settings.GSync == false || settings.VerticalSync == VerticalSyncMode.On)
                    return false;
                values["vsync"] = settings.VerticalSync.ToString();
                return true;

            case GraphicsCondition.NoFrameLimitWithVariableRefresh:
            {
                if (variable == null && settings?.GSync != true)
                    return false;
                int highest = variable?.HighestRefreshHz ?? inventory.Displays.Select(d => d.HighestRefreshHz).DefaultIfEmpty(0).Max();
                values["highest"] = Number(highest);
                if (settings == null)
                    return null;
                if (settings.GSync == false || (settings.MaxFrameRate > 0 && settings.MaxFrameRate < highest))
                    return false;
                values["limit"] = Number(settings.MaxFrameRate);
                return true;
            }

            case GraphicsCondition.LowLatencyOff:
                if (settings == null)
                    return null;
                values["lowLatency"] = settings.LowLatency.ToString();
                return settings.LowLatency == LowLatencyMode.Off;

            case GraphicsCondition.MaximumPerformanceForAllPrograms:
                if (settings == null)
                    return null;
                values["power"] = settings.PowerManagement.ToString();
                return settings.PowerManagement == PowerManagementMode.PreferMaximumPerformance;

            case GraphicsCondition.HardwareSchedulingOff:
                return inventory.Windows.HardwareScheduling == false;

            case GraphicsCondition.DriverOlderThan:
            {
                if (nvidia?.DriverDate == null)
                    return false;
                DateOnly today = DateOnly.FromDateTime(timeProvider.GetLocalNow().DateTime);
                int age = today.DayNumber - nvidia.DriverDate.Value.DayNumber;
                values["days"] = Number(age);
                values["date"] = nvidia.DriverDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                return age > (rule.Days ?? DefaultDriverAgeDays);
            }

            case GraphicsCondition.WindowedOptimizationsOff:
                return inventory.Windows.WindowedOptimizations == false;

            case GraphicsCondition.VariableRefreshOff:
                if (variable == null)
                    return false;
                values["display"] = variable.Name;
                return inventory.Windows.VariableRefresh == false;

            case GraphicsCondition.GameModeOff:
                return inventory.Windows.GameMode == false;

            default:
                return false;
        }
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// Replaces each {name} in the text with its value; unknown names stay as they are.
    /// </summary>
    public static string Fill(string text, IReadOnlyDictionary<string, string> values)
    {
        string result = text;
        foreach (KeyValuePair<string, string> value in values)
            result = result.Replace("{" + value.Key + "}", value.Value, StringComparison.Ordinal);
        return result;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
    #endregion
}
