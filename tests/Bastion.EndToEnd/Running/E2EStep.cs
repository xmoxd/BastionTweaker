using Bastion.EndToEnd.Enums;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// One thing a person would do in the app, checked on the machine afterwards. A step that
/// changes something undoes it and checks again, unless a later step depends on it.
/// </summary>
public sealed class E2EStep
{
    #region Constants
    private static readonly TimeSpan DefaultLimit = TimeSpan.FromMinutes(5);
    #endregion

    #region Properties
    public string Id { get; }

    public string Area { get; }

    public string Title { get; }

    public Func<StepContext, Task> Body { get; }

    public StepBreak Break { get; init; } = StepBreak.None;

    public TimeSpan Limit { get; init; } = DefaultLimit;
    #endregion

    public E2EStep(string id, string area, string title, Func<StepContext, Task> body)
    {
        Id = id;
        Area = area;
        Title = title;
        Body = body;
    }
}
