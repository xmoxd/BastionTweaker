using System.Xml.Linq;
using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// Reads the app's English strings straight from Resources.resw, so view model tests see
/// the same text the app shows without a running app.
/// </summary>
public sealed class ResourceFileStrings : ILocalizedStrings
{
    #region Constants
    private const string SolutionFileName = "Bastion.sln";
    private const string ResourcesPath = @"src\Bastion.App\Strings\en-US\Resources.resw";
    #endregion

    #region Fields
    private readonly Dictionary<string, string> texts;
    #endregion

    public ResourceFileStrings()
    {
        XDocument resources = XDocument.Load(Path.Join(FindRepositoryRoot(), ResourcesPath));
        texts = resources.Root!.Elements("data").ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty, StringComparer.Ordinal);
    }

    #region Properties
    public IReadOnlyDictionary<string, string> Texts
    {
        get
        {
            return texts;
        }
    }
    #endregion

    #region Public Methods
    public string GetString(string key)
    {
        return texts.TryGetValue(key, out string? text) ? text : key;
    }
    #endregion

    #region Static Methods
    public static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null && !File.Exists(Path.Join(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        if (directory == null)
            throw new InvalidOperationException($"No {SolutionFileName} above {AppContext.BaseDirectory}.");

        return directory.FullName;
    }
    #endregion
}
