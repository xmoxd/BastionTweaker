using System.Text.Json;
using Bastion.Catalog;
using Bastion.Core.Models;
using Bastion.Windows.Gaming;
using Json.Schema;

namespace Bastion.Tests.Gaming;

/// <summary>
/// The gaming catalog is data: it must match its schema and name the programs a session must
/// never touch. The processor's efficiency cores are read from the CPU sets' efficiency class,
/// and a folder too broad to be one game's is never treated as a game.
/// </summary>
public sealed class GamingCatalogTests
{
    #region Static Fields
    private static readonly JsonSchema gamingSchema = JsonSchema.FromText(CatalogResources.ReadResourceText(EmbeddedGamingCatalogSource.SchemaResourceName));
    #endregion

    #region Public Methods
    [Fact]
    public void TheGamingCatalogMatchesItsSchema()
    {
        using JsonDocument document = JsonDocument.Parse(CatalogResources.ReadResourceText(EmbeddedGamingCatalogSource.ResourceName));

        EvaluationResults results = gamingSchema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        Assert.True(results.IsValid);
    }

    [Fact]
    public void TheSchemaRejectsADocumentWithoutTheProtectedLists()
    {
        using JsonDocument document = JsonDocument.Parse("""{ "schemaVersion": 1, "launchers": [ "steam.exe" ], "stoppableServices": [], "suggestions": [] }""");

        Assert.False(gamingSchema.Evaluate(document.RootElement).IsValid);
    }

    [Fact]
    public void TheCatalogNamesAntiCheatAntivirusAndWindowsProgramsASessionNeverTouches()
    {
        GamingCatalog catalog = new EmbeddedGamingCatalogSource().Load();

        Assert.Contains("MsMpEng.exe", catalog.Antivirus, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("EasyAntiCheat.exe", catalog.AntiCheat, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("BEService.exe", catalog.AntiCheat, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("dwm.exe", catalog.NeverTouch, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("audiodg.exe", catalog.NeverTouch, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("steam.exe", catalog.Launchers, StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain(catalog.StoppableServices, service => string.Equals(service, "WinDefend", StringComparison.OrdinalIgnoreCase));
        Assert.All(catalog.Suggestions, suggestion => Assert.False(string.IsNullOrWhiteSpace(suggestion.Text)));
    }

    [Fact]
    public void AHybridProcessorKeepsTheLowestEfficiencyClassAsEfficiencyCores()
    {
        List<(uint Id, byte Class, byte Core, ushort Group)> entries =
        [
            (256, 1, 0, 0), (257, 1, 0, 0), (258, 1, 1, 0), (259, 1, 1, 0),
            (260, 0, 2, 0), (261, 0, 3, 0), (262, 0, 4, 0), (263, 0, 5, 0)
        ];

        (List<uint> efficiency, int performance, int efficiencyCount) = WindowsCpuTopology.Classify(entries);

        Assert.Equal([260u, 261u, 262u, 263u], efficiency);
        Assert.Equal(2, performance);
        Assert.Equal(4, efficiencyCount);
    }

    [Fact]
    public void AProcessorWhoseCoresShareOneClassHasNoEfficiencyCores()
    {
        List<(uint Id, byte Class, byte Core, ushort Group)> entries = [(256, 0, 0, 0), (257, 0, 0, 0), (258, 0, 1, 0), (259, 0, 1, 0)];

        (List<uint> efficiency, int performance, int efficiencyCount) = WindowsCpuTopology.Classify(entries);

        Assert.Empty(efficiency);
        Assert.Equal(2, performance);
        Assert.Equal(0, efficiencyCount);
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Contoso Racer", true)]
    [InlineData(@"D:\Games\Contoso", true)]
    [InlineData(@"D:\", false)]
    [InlineData(@"D:\Games", false)]
    [InlineData(@"Games\Contoso", false)]
    public void OnlyAFolderNarrowEnoughForOneGameIsRecognised(string folder, bool expected)
    {
        Assert.Equal(expected, GameLibrary.IsNarrowEnough(folder));
    }

    [Fact]
    public void SharedProgramAndProfileFoldersAreNeverRecognisedAsAGame()
    {
        Assert.False(GameLibrary.IsNarrowEnough(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
        Assert.False(GameLibrary.IsNarrowEnough(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        Assert.False(GameLibrary.IsNarrowEnough(Environment.SystemDirectory));
    }
    #endregion
}
