using System.Text.Json;
using System.Text.Json.Serialization;
using Bastion.Core.Enums;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// Loads a startup test machine from Startup\Fixtures\*.json next to the test assembly.
/// The registry values, commands and scheduled tasks live in data files read at run time,
/// so the compiled tests carry no startup-entry text of their own.
/// </summary>
public static class StartupFixtures
{
    #region Static Fields
    private static readonly JsonSerializerOptions options = new JsonSerializerOptions(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };
    #endregion

    #region Static Methods
    public static StartupFixture Load(string name)
    {
        string path = Path.Join(AppContext.BaseDirectory, "Startup", "Fixtures", $"{name}.json");
        return JsonSerializer.Deserialize<StartupFixture>(File.ReadAllText(path), options) ?? throw new InvalidDataException($"{path} is empty.");
    }
    #endregion
}

/// <summary>
/// One test machine: Run values, file descriptions, Startup folder items and sign-in tasks.
/// </summary>
public sealed record StartupFixture
{
    public required DateTimeOffset Now { get; init; }

    public required IReadOnlyList<FixtureRunValue> RunValues { get; init; }

    public required IReadOnlyList<FixtureDescription> Descriptions { get; init; }

    public required string UserStartupFolder { get; init; }

    public required string AllUsersStartupFolder { get; init; }

    public required IReadOnlyList<FixtureStartupItem> UserStartupItems { get; init; }

    public required IReadOnlyList<FixtureTask> Tasks { get; init; }

    public FixtureStartupItem StartupItem(string file)
    {
        return UserStartupItems.Single(item => string.Equals(item.File, file, StringComparison.OrdinalIgnoreCase));
    }
}

/// <summary>
/// A value under a Run key; "key" is Run or Run32. A value turned off some days ago also
/// gets Task Manager's StartupApproved value.
/// </summary>
public sealed record FixtureRunValue(RegistryRoot Root, string Key, string Name, string Command, int? TurnedOffDaysAgo);

/// <summary>
/// The description and publisher read from a program's version information.
/// </summary>
public sealed record FixtureDescription(string Path, string Description, string Publisher);

/// <summary>
/// A file in the user's Startup folder; a shortcut also has the target it points to.
/// </summary>
public sealed record FixtureStartupItem(string File, string Text, string? Target);

/// <summary>
/// A scheduled task that starts at sign-in.
/// </summary>
public sealed record FixtureTask(string Path, string Name, string Command, string? Author, bool IsEnabled, bool NeedsAdministrator);
