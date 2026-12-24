namespace Bastion.Presentation.Models;

/// <summary>
/// One display on the Graphics tab: its name, size, refresh rate, variable refresh and HDR.
/// </summary>
public sealed record DisplayLine(string Name, string Detail, string RefreshText, string VariableRefreshText, string HdrText);
