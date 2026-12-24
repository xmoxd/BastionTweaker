namespace Bastion.Core.Enums;

/// <summary>
/// The condition a graphics recommendation applies under. The catalog names one per rule;
/// the advisor decides from the hardware and settings read whether it holds.
/// </summary>
public enum GraphicsCondition
{
    DisplayBelowHighestRefresh,
    VariableRefreshWithoutVerticalSync,
    NoFrameLimitWithVariableRefresh,
    LowLatencyOff,
    MaximumPerformanceForAllPrograms,
    HardwareSchedulingOff,
    DriverOlderThan,
    WindowedOptimizationsOff,
    VariableRefreshOff,
    GameModeOff
}
