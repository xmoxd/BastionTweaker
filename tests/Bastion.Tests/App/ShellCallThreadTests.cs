using Bastion.Tests.Fixtures;

namespace Bastion.Tests.App;

/// <summary>
/// The window's thread must never wait for the shell or the storage broker: a message
/// handled while it waits makes WinUI end the app with 0xc000027b. Program icons are read
/// through ProgramIconReader, which asks from a pool thread; the app's own code makes no
/// such call.
/// </summary>
public sealed class ShellCallThreadTests
{
    #region Static Fields
    private static readonly string[] ShellCalls = ["StorageFile.GetFileFromPathAsync", "GetThumbnailAsync", "StorageFolder.GetFolderFromPathAsync"];
    #endregion

    #region Public Methods
    [Fact]
    public void TheAppAsksTheShellForNothingOnTheWindowsThread()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        string app = Path.Join(root, "src", "Bastion.App");
        string separator = Path.DirectorySeparatorChar.ToString();

        List<string> offenders = [.. Directory.EnumerateFiles(app, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .Where(path => ShellCalls.Any(call => File.ReadAllText(path).Contains(call, StringComparison.Ordinal)))
            .Select(path => Path.GetRelativePath(root, path))];

        Assert.Empty(offenders);
    }
    #endregion
}
