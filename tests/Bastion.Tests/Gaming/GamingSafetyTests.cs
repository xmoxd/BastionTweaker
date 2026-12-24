using System.Reflection;
using System.Text.RegularExpressions;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Gaming;

namespace Bastion.Tests.Gaming;

/// <summary>
/// The promises game sessions make about other programs, checked against the source and the
/// built assembly so a change that breaks one fails the build's tests: the foreground watcher
/// only uses the out-of-process form of the Windows event hook, nothing of Bastion's is ever
/// loaded into another program, and other programs are opened with limited query and the two
/// set-information rights only, never memory, thread, termination or handle rights.
/// </summary>
public sealed partial class GamingSafetyTests
{
    #region Constants
    private const uint OutOfContext = 0x0000;
    private const uint SkipOwnProcess = 0x0002;
    private const uint InContext = 0x0004;
    private const uint QueryLimitedInformation = 0x1000;
    private const uint SetInformation = 0x0200;
    private const uint SetLimitedInformation = 0x2000;
    private const string GamingFolder = @"src\Bastion.Windows\Gaming";
    private const string NativeMethodsPath = @"src\Bastion.Windows\NativeMethods.txt";
    private const string AccessClassFile = "GameProcessAccess.cs";
    #endregion

    #region Public Methods
    [Fact]
    public void TheForegroundWatcherHooksOutOfProcessOnly()
    {
        Assert.Equal(OutOfContext | SkipOwnProcess, WindowsForegroundWatcher.HookFlags);
        Assert.Equal(0u, WindowsForegroundWatcher.HookFlags & InContext);
    }

    [Fact]
    public void EveryEventHookInTheSourceUsesTheOutOfProcessFlags()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        List<string> sources = Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories).Where(IsSourceFile).ToList();

        List<string> inContext = sources.Where(file => File.ReadAllText(file).Contains("WINEVENT_INCONTEXT", StringComparison.Ordinal)).ToList();
        Assert.Empty(inContext);

        List<string> calls = sources.SelectMany(file => HookCall().Matches(File.ReadAllText(file)).Select(match => match.Value)).ToList();
        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.EndsWith("HookFlags)", call, StringComparison.Ordinal));
    }

    [Fact]
    public void BastionImportsNoWayToPutCodeOrHooksIntoAnotherProgram()
    {
        string[] names = File.ReadAllLines(Path.Join(ResourceFileStrings.FindRepositoryRoot(), NativeMethodsPath)).Select(line => line.Trim()).ToArray();

        string[] forbidden = ["WINEVENT_INCONTEXT", "SetWindowsHookEx", "SetWindowsHookExW", "ReadProcessMemory", "WriteProcessMemory", "VirtualAllocEx", "CreateRemoteThread", "CreateRemoteThreadEx", "QueueUserAPC", "NtCreateThreadEx"];
        Assert.Empty(names.Intersect(forbidden, StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void GameSessionsAskForLimitedQueryAndSetInformationOnly()
    {
        Type access = typeof(WindowsForegroundWatcher).Assembly.GetType("Bastion.Windows.Gaming.GameProcessAccess", throwOnError: true)!;

        Assert.Equal(QueryLimitedInformation, ReadRights(access, "QueryRights"));
        Assert.Equal(QueryLimitedInformation | SetInformation | SetLimitedInformation, ReadRights(access, "ChangeRights"));
    }

    [Fact]
    public void OnlyTheAccessClassOpensProcessesAndNoGamingFileAsksForMoreRights()
    {
        string folder = Path.Join(ResourceFileStrings.FindRepositoryRoot(), GamingFolder);
        string[] broader = ["PROCESS_VM_READ", "PROCESS_VM_WRITE", "PROCESS_VM_OPERATION", "PROCESS_ALL_ACCESS", "PROCESS_TERMINATE", "PROCESS_CREATE_THREAD", "PROCESS_DUP_HANDLE", "PROCESS_SUSPEND_RESUME", "PROCESS_QUERY_INFORMATION |", "PROCESS_QUERY_INFORMATION,"];

        foreach (string file in Directory.EnumerateFiles(folder, "*.cs"))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain(broader, right => text.Contains(right, StringComparison.Ordinal));
            if (!string.Equals(Path.GetFileName(file), AccessClassFile, StringComparison.Ordinal))
            {
                Assert.DoesNotContain("OpenProcess", text, StringComparison.Ordinal);
                Assert.DoesNotContain("Process.GetProcess", text, StringComparison.Ordinal);
            }
        }
    }
    #endregion

    #region Private Methods
    private static uint ReadRights(Type access, string name)
    {
        FieldInfo field = access.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
        return Convert.ToUInt32(field.GetRawConstantValue(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static bool IsSourceFile(string file)
    {
        string separator = Path.DirectorySeparatorChar.ToString();
        return !file.Contains(separator + "obj" + separator, StringComparison.OrdinalIgnoreCase) && !file.Contains(separator + "bin" + separator, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"SetWinEventHook\([^;]*\)", RegexOptions.CultureInvariant)]
    private static partial Regex HookCall();
    #endregion
}
