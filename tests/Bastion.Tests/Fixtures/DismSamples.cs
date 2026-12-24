namespace Bastion.Tests.Fixtures;

/// <summary>
/// DISM output recorded on a real machine, used to test the component store analysis
/// without administrator rights.
/// </summary>
public static class DismSamples
{
    #region Constants
    public const string AnalyzeComponentStore = """
        Deployment Image Servicing and Management tool
        Version: 10.0.26100.10068

        Image Version: 10.0.26300.10253

        [==========================100.0%==========================]

        Component Store (WinSxS) information:

        Windows Explorer Reported Size of Component Store : 23.59 GB

        Actual Size of Component Store : 21.42 GB

            Shared with Windows : 8.56 GB
            Backups and Disabled Features : 12.85 GB
            Cache and Temporary Data :  0 bytes

        Date of Last Cleanup : 2026-12-10 22:07:08

        Number of Reclaimable Packages : 46
        Component Store Cleanup Recommended : Yes

        The operation completed successfully.
        """;

    public const string ElevationRequired = """
        Deployment Image Servicing and Management tool
        Version: 10.0.26100.10068

        Error: 740

        Elevated permissions are required to run DISM.
        Use an elevated command prompt to complete these tasks.
        """;
    #endregion
}
