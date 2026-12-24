namespace Bastion.Windows.UserFiles;

/// <summary>
/// Runs file work with the rights of the person signed in to the desktop, never with
/// Bastion's administrator rights, so a file Bastion writes or deletes is one that person
/// could have written or deleted themselves.
/// </summary>
public interface IDesktopUserRights
{
    public T Run<T>(Func<T> work);

    public void Run(Action work);

    /// <summary>
    /// Runs asynchronous work acting as that person; the rights flow into every task the
    /// work starts.
    /// </summary>
    public Task<T> RunAsync<T>(Func<Task<T>> work);

    /// <summary>
    /// One of the desktop user's own folders, such as their Documents or local application
    /// data, as Windows reports it for that user.
    /// </summary>
    public string KnownFolder(Guid folderId);
}
