using System.Diagnostics;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Patterns;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// Reads the grouped lists of the Clean page: "CleanSafeGroups", "CleanReviewGroups" and
/// "CleanSkippedGroups", each a list of expandable groups named after their category or
/// reason. A group is opened, and "Show all" pressed, before its rows are read.
/// </summary>
public static class CategoryGroups
{
    #region Constants
    private const string GroupId = "CategoryGroup";
    private const int StableReads = 2;
    private static readonly TimeSpan ShowAllLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan ReadInterval = TimeSpan.FromMilliseconds(300);
    #endregion

    #region Static Methods
    public static IReadOnlyList<string> GroupNames(BastionApp app, string listId)
    {
        AutomationElement? list = app.TryFind(listId);

        if (list == null)
            return [];

        // Far down the page the list drops its first groups, so they are named from its top.
        app.ScrollPageToTop();
        return app.FindAllInside(listId, condition => condition.ByAutomationId(GroupId)).Select(group => group.Properties.Name.ValueOrDefault ?? string.Empty).ToList();
    }

    /// <summary>
    /// The named group of the list. A read far down the page can leave the list without its
    /// first groups, so a group not found where the page is gets looked for again from its top.
    /// </summary>
    private static AutomationElement? FindGroup(BastionApp app, string listId, string groupName)
    {
        AutomationElement? list = app.TryFind(listId);

        if (list == null)
            return null;

        AutomationElement? group = Named(app, listId, groupName);

        if (group != null)
            return group;

        app.ScrollPageToTop();
        return Named(app, listId, groupName);
    }

    private static AutomationElement? Named(BastionApp app, string listId, string groupName)
    {
        return app.FindAllInside(listId, condition => condition.ByAutomationId(GroupId)).FirstOrDefault(element => string.Equals(element.Properties.Name.ValueOrDefault, groupName, StringComparison.Ordinal));
    }

    /// <summary>
    /// Every text shown in the named group of the list: its rows' names, paths, reasons
    /// and sizes. Empty when the list has no such group.
    /// </summary>
    public static IReadOnlyList<string> Rows(BastionApp app, string listId, string groupName, string showAllStart)
    {
        AutomationElement? group = FindGroup(app, listId, groupName);

        if (group == null)
            return [];

        app.BringIntoView(group);

        if (group.Patterns.ExpandCollapse.TryGetPattern(out IExpandCollapsePattern? expander) && expander.ExpandCollapseState.Value != ExpandCollapseState.Expanded)
        {
            expander.Expand();
            app.Settle();
        }

        AutomationElement? showAll = group.FindAllDescendants(condition => condition.ByControlType(ControlType.Hyperlink).Or(condition.ByControlType(ControlType.Button))).FirstOrDefault(element => (element.Properties.Name.ValueOrDefault ?? string.Empty).StartsWith(showAllStart, StringComparison.Ordinal));

        if (showAll != null)
        {
            int shown = app.Texts(group).Count;
            app.Click(showAll);
            WaitUntilShown(app, group, shown);
        }

        return app.TextsOfGroup(group);
    }

    /// <summary>
    /// Waits until the rows "Show all" adds are on the screen: the count has grown and stays
    /// the same for a moment.
    /// </summary>
    private static void WaitUntilShown(BastionApp app, AutomationElement group, int shownBefore)
    {
        Stopwatch watch = Stopwatch.StartNew();
        IReadOnlyList<string> texts = app.Texts(group);
        int stableReads = 0;

        while (watch.Elapsed < ShowAllLimit && (texts.Count <= shownBefore || stableReads < StableReads))
        {
            Thread.Sleep(ReadInterval);
            IReadOnlyList<string> next = app.Texts(group);
            stableReads = next.Count == texts.Count ? stableReads + 1 : 0;
            texts = next;
        }
    }

    public static bool Shows(BastionApp app, string listId, string groupName, string showAllStart, string path)
    {
        return Rows(app, listId, groupName, showAllStart).Any(text => string.Equals(text.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The groups of the list whose rows show this path.
    /// </summary>
    public static IReadOnlyList<string> GroupsShowing(BastionApp app, string listId, string showAllStart, string path)
    {
        return GroupNames(app, listId).Distinct(StringComparer.Ordinal).Where(name => Shows(app, listId, name, showAllStart, path)).ToList();
    }
    #endregion
}
