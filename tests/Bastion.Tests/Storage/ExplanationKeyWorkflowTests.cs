using System.Reflection;
using System.Xml.Linq;
using Bastion.Core.Constants;

namespace Bastion.Tests.Storage;

/// <summary>
/// Every explanation key a finding can carry must have English text in the app
/// resources, or the app would show a key instead of an explanation.
/// </summary>
public sealed class ExplanationKeyWorkflowTests
{
    #region Constants
    private const string SolutionFileName = "Bastion.sln";
    private const string ResourcesPath = @"src\Bastion.App\Strings\en-US\Resources.resw";
    #endregion

    #region Public Methods
    [Fact]
    public void EveryStorageExplanationKeyHasEnglishTextInTheAppResources()
    {
        XDocument resources = XDocument.Load(Path.Join(FindRepositoryRoot(), ResourcesPath));
        Dictionary<string, string> texts = resources.Root!.Elements("data").ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty, StringComparer.Ordinal);
        List<string> keys = typeof(StorageExplanationKeys).GetFields(BindingFlags.Public | BindingFlags.Static).Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).ToList();

        Assert.NotEmpty(keys);
        Assert.All(keys, key => Assert.True(texts.TryGetValue(key, out string? text) && !string.IsNullOrWhiteSpace(text), $"Resources.resw has no text for '{key}'."));
    }
    #endregion

    #region Static Methods
    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory != null && !File.Exists(Path.Join(directory.FullName, SolutionFileName)))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return directory.FullName;
    }
    #endregion
}
