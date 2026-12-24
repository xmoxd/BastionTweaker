using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Upgrading: the data each earlier version wrote (reconstructed, sample data only; see the
/// README in each folder of tests\Bastion.Tests\Upgrade\Fixtures) is put on this machine in
/// place of Bastion's own, and the app under test starts on it. Every page must open, no
/// crash may be recorded, nothing may be set aside as unreadable, no notice may say data
/// was reset, and every file must still hold what it held. Bastion's own data is put aside
/// first and back afterwards. Run against the published 0.5.0 zip, the first version fails:
/// that is the crash at start 0.5.1 fixes.
/// </summary>
public static class UpgradeSteps
{
    #region Constants
    public const string Area = "Upgrade";
    private const string KeptKey = "upgrade-kept";
    private const string RealUser = "real-user";
    private const string SubscriptionName = "Fabrikam Music";
    private const string UnreadableMarker = ".unreadable-";
    private const string MovedMarker = "migrated-from-local-app-data";
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan VersionLimit = TimeSpan.FromMinutes(8);
    #endregion

    #region Static Fields
    private static readonly string[] versions = ["0.1.0", "0.2.0", "0.3.0", "0.3.1", "0.4.0", "0.5.0", RealUser];
    // The folders under the journal that a real 0.3.x data folder has even when they are empty.
    private static readonly string[] journalFolders = ["apps", "services", "startup", "tweaks", "unlock"];
    // Personal files, protected for the signed-in user as each version protected them.
    private static readonly (string Fixture, string Folder, string FileName, string Purpose)[] personalFiles =
    [
        ("subscriptions.json", "Subscriptions", "subscriptions.dat", "Bastion subscriptions"),
        ("reminders.json", "Subscriptions", "reminders.dat", "Bastion reminders"),
        ("reminders-shown.txt", "Subscriptions", "reminders-shown.dat", "Bastion reminders shown"),
        ("personal.json", "History", "personal.dat", "Bastion personal history"),
    ];
    private static readonly (string Fixture, string FileName, string Purpose)[] vaultFiles =
    [
        ("state.json", "state.dat", "Bastion vault state"),
        ("settings.json", "settings.dat", "Bastion vault settings"),
    ];
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        List<E2EStep> steps = [new E2EStep("upgrade-keep", Area, "Bastion's own data on this machine is put aside for the upgrade checks", Keep)];

        foreach (string version in versions)
            steps.Add(new E2EStep($"upgrade-{version.Replace('.', '-')}", Area, $"Data written by {Label(version)} loads with nothing lost, nothing reset and no crash", context => CheckVersion(context, version)) { Limit = VersionLimit });

        steps.Add(new E2EStep("upgrade-restore", Area, "Bastion's own data is put back as it was", Restore));
        return steps;
    }

    private static Task Keep(StepContext context)
    {
        // Bastion makes its data folder with the access list it trusts; a folder made here
        // would take ProgramData's, which Bastion refuses.
        if (!Directory.Exists(BastionInstall.DataFolder()))
            context.StartApp();

        context.CloseApp();
        string kept = KeptRoot(context);

        if (Directory.Exists(kept))
            Directory.Delete(kept, true);

        foreach ((string name, string folder) in Folders())
            MoveContents(folder, Path.Join(kept, name));

        context.Set(KeptKey, "yes");
        context.Pass("the data folder, the vault, subscriptions and personal history are put aside");
        return Task.CompletedTask;
    }

    private static Task Restore(StepContext context)
    {
        context.CloseApp();

        if (context.TryGet(KeptKey) == null)
        {
            context.Pass("nothing was put aside");
            return Task.CompletedTask;
        }

        string kept = KeptRoot(context);

        foreach ((string name, string folder) in Folders())
        {
            ClearContents(folder);
            MoveContents(Path.Join(kept, name), folder);
        }

        Directory.Delete(kept, true);
        context.Pass("Bastion's own data is back");
        return Task.CompletedTask;
    }

    private static Task CheckVersion(StepContext context, string version)
    {
        context.Check(context.TryGet(KeptKey) != null, "Bastion's own data was not put aside, so the upgrade data was not placed.");
        context.CloseApp();

        foreach ((string name, string folder) in Folders())
            ClearContents(folder);

        string source = Path.Join(AppContext.BaseDirectory, "Upgrade", version);
        context.Check(Directory.Exists(source), $"The upgrade data for {version} is missing from the runner ({source}).");
        Dictionary<string, JsonNode?> expected = Place(source, version);
        string settingsFile = Path.Join(PersonalFolders.Vault(), "settings.dat");
        byte[]? vaultSettings = File.Exists(settingsFile) ? File.ReadAllBytes(settingsFile) : null;
        context.Note($"{expected.Count} files of {Label(version)} placed");

        BastionApp? started = null;

        try
        {
            started = context.StartApp();
            PublishedSteps.VisitEveryPage(context, started);

            if (Directory.Exists(Path.Join(source, "personal")))
            {
                started.Navigate("NavSubscriptions");
                started.FindText(SubscriptionName, PageWait);
                context.Pass($"Subscriptions shows {SubscriptionName}");
            }
        }
        catch (Exception exception) when (exception is not StepFailedException && (started == null || started.HasExited))
        {
            throw new StepFailedException($"Bastion closed while it started or opened its pages ({exception.Message}).{BastionApp.CrashReport()}");
        }

        BastionApp app = started;

        AutomationElement? notice = app.TryFind("StartupNotice");
        string problemsFile = Path.Join(BastionInstall.DataFolder(), "crashes", "problems.txt");
        string recorded = File.Exists(problemsFile) ? " Bastion recorded: " + File.ReadAllText(problemsFile).ReplaceLineEndings(" | ").Trim() : string.Empty;
        context.Check(notice == null, $"Bastion showed a notice at the top of the window: {(notice == null ? string.Empty : string.Join(" | ", app.Texts(notice)))}.{recorded}");
        context.Check(!app.HasExited, $"Bastion closed while its pages were opened.{BastionApp.CrashReport()}");
        context.CloseApp();

        string data = BastionInstall.DataFolder();
        context.Check(!File.Exists(Path.Join(data, "crash.txt")), $"Bastion wrote a crash record.{BastionApp.CrashReport()}");
        string crashes = Path.Join(data, "crashes");
        string[] kept = Directory.Exists(crashes) ? Directory.GetFiles(crashes, "crash-*.txt") : [];
        context.Check(kept.Length == 0, $"Bastion kept {kept.Length} crash records.");
        string problems = Path.Join(crashes, "problems.txt");
        context.Check(!File.Exists(problems) || new FileInfo(problems).Length == 0, $"A part of Bastion failed: {(File.Exists(problems) ? File.ReadAllText(problems).Trim() : string.Empty)}");

        List<string> setAside = Folders().Where(entry => Directory.Exists(entry.Folder)).SelectMany(entry => Directory.EnumerateFiles(entry.Folder, "*", SearchOption.AllDirectories)).Where(file => file.Contains(UnreadableMarker, StringComparison.OrdinalIgnoreCase)).ToList();
        context.Check(setAside.Count == 0, $"Bastion set aside {string.Join(", ", setAside.Select(Path.GetFileName))} as unreadable.");

        foreach ((string path, JsonNode? before) in expected)
            CheckKept(context, path, before);

        if (vaultSettings != null)
            context.Check(File.Exists(settingsFile) && File.ReadAllBytes(settingsFile).AsSpan().SequenceEqual(vaultSettings), "The vault's settings file changed though nothing was changed.");

        context.Pass($"{Label(version)}: every page opened, {expected.Count} files kept what they held, nothing set aside, no crash");
        return Task.CompletedTask;
    }

    /// <summary>
    /// Copies the version's files into place and returns each file with what it held, when
    /// it is JSON Bastion may rewrite in the current format.
    /// </summary>
    private static Dictionary<string, JsonNode?> Place(string source, string version)
    {
        Dictionary<string, JsonNode?> placed = new Dictionary<string, JsonNode?>(StringComparer.OrdinalIgnoreCase);
        string data = BastionInstall.DataFolder();
        string dataSource = Path.Join(source, "data");

        foreach (string file in Directory.EnumerateFiles(dataSource, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(dataSource, file);

            // A game session left open by 0.5.0 is ended when Bastion starts; its record is
            // checked by the ordinary tests, and is protected as 0.5.0 protected it.
            if (relative.StartsWith("game-session", StringComparison.OrdinalIgnoreCase))
            {
                string folder = Directory.CreateDirectory(Path.Join(data, "game-session")).FullName;
                File.WriteAllBytes(Path.Join(folder, "active.bin"), Protect(File.ReadAllBytes(file), "Bastion game session record v1"));
                continue;
            }

            string target = Path.Join(data, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, true);
            placed[target] = file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? JsonNode.Parse(File.ReadAllText(file)) : null;
        }

        if (string.Equals(version, RealUser, StringComparison.Ordinal))
        {
            foreach (string folder in journalFolders)
                Directory.CreateDirectory(Path.Join(data, "journal", folder));
        }

        string personal = Path.Join(source, "personal");

        if (Directory.Exists(personal))
        {
            foreach ((string fixture, string folder, string fileName, string purpose) in personalFiles)
                placed[ProtectInto(Path.Join(personal, fixture), Path.Join(PersonalFolders.Root(), folder), fileName, purpose)] = null;
        }

        string vault = Path.Join(source, "vault");

        if (Directory.Exists(vault))
        {
            foreach ((string fixture, string fileName, string purpose) in vaultFiles)
                placed[ProtectInto(Path.Join(vault, fixture), PersonalFolders.Vault(), fileName, purpose)] = null;
        }

        return placed;
    }

    /// <summary>
    /// The file is still there and holds at least what it held: every field of an object,
    /// and every entry of a list, whether the list is bare, as older versions wrote it, or
    /// inside the current format's envelope.
    /// </summary>
    private static void CheckKept(StepContext context, string path, JsonNode? before)
    {
        string name = Path.GetRelativePath(PersonalFolders.Root(), path).StartsWith("..", StringComparison.Ordinal) ? Path.GetRelativePath(BastionInstall.DataFolder(), path) : Path.GetFileName(path);
        context.Check(File.Exists(path), $"{name} is gone.");

        // The marker that the data was moved from the old folder is empty by design.
        if (!string.Equals(Path.GetFileName(path), MovedMarker, StringComparison.OrdinalIgnoreCase))
            context.Check(new FileInfo(path).Length > 0, $"{name} is empty.");

        if (before == null)
            return;

        JsonNode? after;

        try
        {
            after = JsonNode.Parse(File.ReadAllText(path));
        }
        catch (JsonException exception)
        {
            throw new StepFailedException($"{name} is no longer JSON: {exception.Message}");
        }

        if (before is JsonArray list)
        {
            JsonArray? items = after as JsonArray ?? after?["items"] as JsonArray;
            context.Check(items != null && items.Count >= list.Count, $"{name} held {list.Count} entries and now holds {items?.Count ?? 0}.");
            return;
        }

        if (before is JsonObject fields && after is JsonObject now)
        {
            List<string> missing = fields.Select(field => field.Key).Where(key => !now.ContainsKey(key)).ToList();
            context.Check(missing.Count == 0, $"{name} lost {string.Join(", ", missing)}.");
        }
    }

    private static string ProtectInto(string fixture, string folder, string fileName, string purpose)
    {
        Directory.CreateDirectory(folder);
        string target = Path.Join(folder, fileName);
        File.WriteAllBytes(target, Protect(File.ReadAllBytes(fixture), purpose));
        return target;
    }

    private static byte[] Protect(byte[] contents, string purpose)
    {
        return ProtectedData.Protect(contents, Encoding.UTF8.GetBytes(purpose), DataProtectionScope.CurrentUser);
    }

    private static IEnumerable<(string Name, string Folder)> Folders()
    {
        yield return ("data", BastionInstall.DataFolder());
        yield return ("vault", PersonalFolders.Vault());
        yield return ("subscriptions", PersonalFolders.Subscriptions());
        yield return ("history", PersonalFolders.History());
    }

    private static string KeptRoot(StepContext context)
    {
        return context.Paths.WorkPath(Path.Join("upgrade", "kept"));
    }

    /// <summary>
    /// Moves what is inside a folder, never the folder itself: the data folder's access list
    /// is what lets Bastion trust it, and files moved or copied in take it on.
    /// </summary>
    private static void MoveContents(string from, string to)
    {
        if (!Directory.Exists(from))
            return;

        Directory.CreateDirectory(to);

        foreach (string folder in Directory.GetDirectories(from))
            Directory.Move(folder, Path.Join(to, Path.GetFileName(folder)));

        foreach (string file in Directory.GetFiles(from))
            File.Move(file, Path.Join(to, Path.GetFileName(file)), true);
    }

    private static void ClearContents(string folder)
    {
        if (!Directory.Exists(folder))
            return;

        foreach (string child in Directory.GetDirectories(folder))
            Directory.Delete(child, true);

        foreach (string file in Directory.GetFiles(folder))
            File.Delete(file);
    }

    private static string Label(string version)
    {
        return string.Equals(version, RealUser, StringComparison.Ordinal) ? "a real upgrading user (12 to 19 December files together)" : "Bastion " + version;
    }
    #endregion
}
