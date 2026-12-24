namespace Bastion.Release.Services;

/// <summary>
/// The one shape release notes may take: a title line, then at most six bullet points of
/// one short sentence each, under New, Improved or Fixed, in that order. No paragraphs.
/// The release stops when its notes take any other shape.
/// </summary>
public static class ReleaseNotesShape
{
    #region Constants
    public const int MaxBullets = 6;
    public const int MaxLineLength = 100;
    private const string BulletPrefix = "- ";
    #endregion

    #region Static Fields
    private static readonly string[] Headings = ["### New", "### Improved", "### Fixed"];
    private static readonly string[] SentenceBreaks = [". ", "! ", "? ", "; "];
    #endregion

    #region Public Methods
    /// <summary>
    /// What keeps the notes from the shape, one line per problem. Empty when they fit.
    /// </summary>
    public static IReadOnlyList<string> Problems(string notes)
    {
        List<string> problems = [];
        List<string> lines = notes.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Select(line => line.TrimEnd()).Where(line => line.Length > 0).ToList();

        if (lines.Count == 0)
        {
            problems.Add("The notes are empty.");
            return problems;
        }

        string title = lines[0];
        bool hasTitle = !title.StartsWith('#') && !title.StartsWith(BulletPrefix, StringComparison.Ordinal);

        if (!hasTitle)
            problems.Add($"The first line is not a title: {title}");
        else if (title.Length > MaxLineLength)
            problems.Add($"The title is longer than {MaxLineLength} characters.");

        int lastHeading = -1;
        int bullets = 0;
        bool bulletsUnderHeading = true;

        foreach (string line in lines.Skip(hasTitle ? 1 : 0))
        {
            int heading = Array.IndexOf(Headings, line);

            if (heading >= 0)
            {
                if (heading <= lastHeading)
                    problems.Add($"{line} is out of order or repeated: use New, Improved, Fixed.");

                if (!bulletsUnderHeading)
                    problems.Add($"{Headings[lastHeading]} has no bullet points.");

                lastHeading = heading;
                bulletsUnderHeading = false;
                continue;
            }

            if (!line.StartsWith(BulletPrefix, StringComparison.Ordinal))
            {
                problems.Add($"Only a title, headings and bullet points are allowed: {line}");
                continue;
            }

            bullets++;
            bulletsUnderHeading = true;
            string text = line[BulletPrefix.Length..].Trim();

            if (lastHeading < 0)
                problems.Add($"A bullet point comes before New, Improved or Fixed: {line}");

            if (text.Length > MaxLineLength)
                problems.Add($"A bullet point is longer than {MaxLineLength} characters: {line}");

            if (SentenceBreaks.Any(mark => text.Contains(mark, StringComparison.Ordinal)))
                problems.Add($"A bullet point holds more than one sentence: {line}");
        }

        if (lastHeading < 0)
            problems.Add("The notes have no New, Improved or Fixed section.");
        else if (!bulletsUnderHeading)
            problems.Add($"{Headings[lastHeading]} has no bullet points.");

        if (bullets > MaxBullets)
            problems.Add($"The notes have {bullets} bullet points; at most {MaxBullets} are allowed.");

        return problems;
    }
    #endregion
}
