namespace Bastion.Tests.Doubles;

/// <summary>
/// Collects progress reports on the reporting thread, without a synchronization context.
/// </summary>
public sealed class CollectingProgress<T> : IProgress<T>
{
    #region Fields
    private readonly List<T> reports = [];
    #endregion

    #region Properties
    public IReadOnlyList<T> Reports
    {
        get
        {
            lock (reports)
            {
                return reports.ToList();
            }
        }
    }
    #endregion

    #region Public Methods
    public void Report(T value)
    {
        lock (reports)
        {
            reports.Add(value);
        }
    }
    #endregion
}
