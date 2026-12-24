namespace Bastion.Tests.Fixtures;

/// <summary>
/// Tests run in parallel and each one makes and removes its own folder under a shared
/// parent, which the last one out removes. Starting and finishing at the same moment must
/// never fail a test.
/// </summary>
public sealed class TemporaryFolderTests
{
    #region Constants
    private const int Workers = 8;
    private const int RoundsPerWorker = 150;
    #endregion

    #region Public Methods
    [Fact]
    public void FoldersMadeAndRemovedAtTheSameMomentNeverFail()
    {
        List<Exception> failures = [];
        Lock gate = new Lock();
        List<Thread> threads = [];

        for (int worker = 0; worker < Workers; worker++)
        {
            Thread thread = new Thread(() =>
            {
                try
                {
                    for (int round = 0; round < RoundsPerWorker; round++)
                    {
                        using TemporaryFolder folder = new TemporaryFolder();
                        Assert.True(Directory.Exists(folder.Root));
                    }
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    lock (gate)
                    {
                        failures.Add(exception);
                    }
                }
            });
            threads.Add(thread);
            thread.Start();
        }

        foreach (Thread thread in threads)
        {
            thread.Join();
        }

        Assert.Empty(failures);
    }
    #endregion
}
