using System.Collections.ObjectModel;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The "Exposed secrets" screen. The scan runs only when asked, over Desktop, Documents
/// and Downloads, with the desktop user's own rights. Findings show their type and
/// place, never their value. "Move to vault" imports the file and then deletes the
/// original with Bastion's deleter; "Ignore" keeps the path out of later scans.
/// </summary>
public sealed partial class ExposedSecretsViewModel : ObservableObject, IDisposable
{
    #region Constants
    private const string KeyGlyph = "\uE8D7";
    private const string CertificateGlyph = "\uEB95";
    private const string TokenGlyph = "\uE943";
    #endregion

    #region Fields
    private readonly ExposedSecretScanner scanner;
    private readonly ExposedSecretMover mover;
    private readonly IVaultPlatform platform;
    private readonly DisplayFormatter formatter;
    private readonly Func<IReadOnlySet<string>> ignored;
    private readonly Action<string> ignore;
    private readonly Func<ExposedSecretFinding, MoveToVaultResult, Task> moved;
    private CancellationTokenSource? scanning;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial bool IsScanning { get; set; }

    [ObservableProperty]
    public partial string ProgressText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasScanned { get; set; }

    [ObservableProperty]
    public partial bool IsNothingFound { get; set; }

    [ObservableProperty]
    public partial string SummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MovedTitle { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string MovedText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMovedNote { get; set; }

    [ObservableProperty]
    public partial string ErrorText { get; set; } = string.Empty;
    #endregion

    #region Properties
    public ObservableCollection<ExposedGroupViewModel> Groups { get; } = [];
    #endregion

    public ExposedSecretsViewModel(ExposedSecretScanner scanner, ExposedSecretMover mover, IVaultPlatform platform, DisplayFormatter formatter, Func<IReadOnlySet<string>> ignored, Action<string> ignore, Func<ExposedSecretFinding, MoveToVaultResult, Task> moved)
    {
        this.scanner = scanner;
        this.mover = mover;
        this.platform = platform;
        this.formatter = formatter;
        this.ignored = ignored;
        this.ignore = ignore;
        this.moved = moved;
    }

    #region Public Methods
    public async Task ScanAsync()
    {
        scanning?.Cancel();
        scanning?.Dispose();
        scanning = new CancellationTokenSource();
        CancellationToken cancellationToken = scanning.Token;
        IsScanning = true;
        HasScanned = false;
        IsNothingFound = false;
        HasMovedNote = false;
        ErrorText = string.Empty;
        Groups.Clear();
        IReadOnlyList<string> roots = platform.ScanRoots();
        string places = Places(roots);
        ProgressText = formatter.Format(StringKeys.ExposedScanning, places);
        IProgress<int> progress = new Progress<int>(count => ProgressText = formatter.Format(StringKeys.ExposedScanningCount, places, DisplayFormatter.FormatNumber(count)));
        IReadOnlySet<string> skip = ignored();

        try
        {
            List<ExposedSecretFinding> findings = await Task.Run(() => scanner.Scan(roots, skip, progress, cancellationToken), cancellationToken);
            Show(findings, roots);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorText = formatter.Format(StringKeys.ExposedScanFailed, exception.Message);
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
                IsScanning = false;
        }
    }

    public void Cancel()
    {
        scanning?.Cancel();
        IsScanning = false;
    }

    public void Dispose()
    {
        scanning?.Cancel();
        scanning?.Dispose();
        scanning = null;
    }

    public void Clear()
    {
        Cancel();
        Groups.Clear();
        HasScanned = false;
        HasMovedNote = false;
        IsNothingFound = false;
    }
    #endregion

    #region Private Methods
    private void Show(List<ExposedSecretFinding> findings, IReadOnlyList<string> roots)
    {
        Groups.Clear();

        foreach (string root in roots)
        {
            ExposedGroupViewModel group = new ExposedGroupViewModel(root, Path.GetFileName(Path.TrimEndingDirectorySeparator(root)));

            foreach (ExposedSecretFinding finding in findings.Where(finding => string.Equals(finding.Root, root, StringComparison.OrdinalIgnoreCase)))
                group.Rows.Add(Row(finding));

            if (group.Rows.Count > 0)
            {
                UpdateCount(group);
                Groups.Add(group);
            }
        }

        HasScanned = true;
        UpdateSummary(roots);
    }

    private ExposedFindingViewModel Row(ExposedSecretFinding finding)
    {
        string extension = Path.GetExtension(finding.Path).ToLowerInvariant();
        (string glyph, string kind) = finding.Kind switch
        {
            ExposedSecretKind.KeyOrCertificateFile when extension is ".pfx" or ".p12" => (CertificateGlyph, formatter.Format(StringKeys.ExposedCertificateWithKey, extension)),
            ExposedSecretKind.KeyOrCertificateFile when extension == ".ppk" => (KeyGlyph, formatter.GetString(StringKeys.ExposedPuttyKey)),
            ExposedSecretKind.KeyOrCertificateFile when extension == ".pem" => (KeyGlyph, formatter.GetString(StringKeys.ExposedPemFile)),
            ExposedSecretKind.KeyOrCertificateFile => (KeyGlyph, formatter.Format(StringKeys.ExposedKeyFile, extension.Length == 0 ? Path.GetFileName(finding.Path) : extension)),
            ExposedSecretKind.PrivateKeyInText => (KeyGlyph, formatter.GetString(StringKeys.ExposedPrivateKeyInText)),
            _ => (TokenGlyph, formatter.Format(StringKeys.ExposedTokenInFile, extension is ".txt" or "" ? formatter.GetString(StringKeys.ExposedTextFile) : formatter.Format(StringKeys.ExposedExtensionFile, extension)))
        };
        string place = finding.Line > 0 ? formatter.Format(StringKeys.ExposedPlaceWithLine, finding.Path, finding.Line) : finding.Path;
        return new ExposedFindingViewModel(finding, glyph, kind, place, MoveAsync, Ignore);
    }

    private async Task MoveAsync(ExposedFindingViewModel row)
    {
        ErrorText = string.Empty;
        string fileName = Path.GetFileName(row.Finding.Path);

        try
        {
            MoveToVaultResult result = await mover.MoveAsync(row.Finding, CancellationToken.None);
            Remove(row);
            await moved(row.Finding, result);
            // The green message says where the file went; the amber one appears only when there
            // is something left to do: delete the original by hand, or regenerate a token.
            MovedTitle = formatter.Format(result.DeleteProblem == null ? StringKeys.ExposedMovedTitle : StringKeys.ExposedMovedTitleKept, fileName, result.Entry.Title);
            List<string> notes = [];

            if (result.DeleteProblem != null)
                notes.Add(formatter.Format(StringKeys.ExposedMovedNotDeleted, result.DeleteProblem));

            if (result.RegenerateAdvised)
                notes.Add(formatter.GetString(StringKeys.ExposedRegenerate));

            MovedText = string.Join(" ", notes);
            HasMovedNote = true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            ErrorText = formatter.Format(StringKeys.ExposedMoveFailed, fileName, exception.Message);
        }
    }

    private void Ignore(ExposedFindingViewModel row)
    {
        ignore(row.Finding.Path);
        Remove(row);
    }

    private void Remove(ExposedFindingViewModel row)
    {
        ExposedGroupViewModel? group = Groups.FirstOrDefault(group => group.Rows.Contains(row));

        if (group == null)
            return;

        group.Rows.Remove(row);

        if (group.Rows.Count == 0)
        {
            Groups.Remove(group);
        }
        else
        {
            UpdateCount(group);
        }

        UpdateSummary(platform.ScanRoots());
    }

    private void UpdateCount(ExposedGroupViewModel group)
    {
        group.CountText = formatter.FormatCount(group.Rows.Count, StringKeys.ExposedFindingCountOne, StringKeys.ExposedFindingCount);
    }

    private void UpdateSummary(IReadOnlyList<string> roots)
    {
        int count = Groups.Sum(group => group.Rows.Count);
        IsNothingFound = HasScanned && count == 0;
        SummaryText = count == 0 ? formatter.Format(StringKeys.ExposedNothingFound, Places(roots)) : formatter.Format(StringKeys.ExposedSummary, count, Places(roots));
    }

    private string Places(IReadOnlyList<string> roots)
    {
        List<string> names = [.. roots.Select(root => Path.GetFileName(Path.TrimEndingDirectorySeparator(root)))];

        if (names.Count <= 1)
            return string.Concat(names);

        return formatter.Format(StringKeys.ExposedPlacesList, string.Join(", ", names.Take(names.Count - 1)), names[^1]);
    }
    #endregion
}
