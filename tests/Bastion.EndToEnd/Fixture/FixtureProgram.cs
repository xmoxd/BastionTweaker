using System.Globalization;
using System.ServiceProcess;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Fixture;

/// <summary>
/// The small programs the steps start, so every case is real rather than simulated:
///
/// - marker --file F --label L: adds a line to F and exits; startup entries run it.
/// - hold --file F [--window TITLE]: keeps F open with no sharing, with a window ("an app"
///   Bastion can ask to close) or without one ("a background process").
/// - hold-folder --folder D: works inside D, so D cannot be deleted.
/// - service --name N [--hold F]: runs as the Windows service N, holding F while it runs.
/// - uninstall --key K --dir D --marker F: the test app's own uninstaller.
/// - game --title T: a borderless window over the whole primary monitor, the test game.
/// - busy --file F: keeps one core busy and writes F now and then, like a build that starts
///   while a game runs.
/// </summary>
public static class FixtureProgram
{
    #region Constants
    private const int Success = 0;
    private const int UsageError = 2;
    private const string UninstallRoot = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    #endregion

    #region Static Methods
    public static int Run(string[] args)
    {
        if (args.Length == 0)
            return UsageError;

        Dictionary<string, string> options = Options(args[1..]);

        return args[0] switch
        {
            "marker" => Marker(options),
            "hold" => Hold(options),
            "hold-folder" => HoldFolder(options),
            "service" => Service(options),
            "uninstall" => Uninstall(options),
            "game" => Game(options),
            "busy" => Busy(options),
            _ => UsageError,
        };
    }

    private static int Marker(Dictionary<string, string> options)
    {
        string file = options["--file"];
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string line = $"{options.GetValueOrDefault("--label", "marker")} {DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)}{Environment.NewLine}";

        // Several startup entries may write at the same moment.
        for (int attempt = 0; attempt < 20; attempt++)
        {
            try
            {
                File.AppendAllText(file, line);
                return Success;
            }
            catch (IOException)
            {
                Thread.Sleep(100);
            }
        }

        return 1;
    }

    private static int Hold(Dictionary<string, string> options)
    {
        string file = options["--file"];
        using FileStream held = new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        if (options.TryGetValue("--window", out string? title))
        {
            Application.EnableVisualStyles();
            Application.Run(new HoldWindow(title, file));
            return Success;
        }

        Thread.Sleep(Timeout.Infinite);
        return Success;
    }

    private static int HoldFolder(Dictionary<string, string> options)
    {
        Directory.SetCurrentDirectory(options["--folder"]);
        Thread.Sleep(Timeout.Infinite);
        return Success;
    }

    private static int Service(Dictionary<string, string> options)
    {
        ServiceBase.Run(new FixtureService(options["--name"], options.GetValueOrDefault("--hold")));
        return Success;
    }

    private static int Uninstall(Dictionary<string, string> options)
    {
        using (RegistryKey machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
        {
            machine.DeleteSubKeyTree($"{UninstallRoot}\\{options["--key"]}", false);
        }

        string folder = options["--dir"];

        if (Directory.Exists(folder))
            Directory.Delete(folder, true);

        if (options.TryGetValue("--marker", out string? marker))
            File.AppendAllText(marker, $"uninstalled {DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture)}{Environment.NewLine}");

        return Success;
    }

    private static int Game(Dictionary<string, string> options)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.Run(new GameWindow(options.GetValueOrDefault("--title", "Bastion E2E Rally")));
        return Success;
    }

    /// <summary>
    /// Spins on one core and rewrites a small file every second, until it is ended.
    /// </summary>
    private static int Busy(Dictionary<string, string> options)
    {
        string file = options["--file"];
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        byte[] block = new byte[256 * 1024];
        System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
        long spins = 0;

        while (true)
        {
            spins++;
            if (since.ElapsedMilliseconds < 1000)
                continue;

            File.WriteAllBytes(file, block);
            since.Restart();
        }
    }

    private static Dictionary<string, string> Options(string[] args)
    {
        Dictionary<string, string> options = new Dictionary<string, string>(StringComparer.Ordinal);

        for (int index = 0; index + 1 < args.Length; index += 2)
        {
            options[args[index]] = args[index + 1];
        }

        return options;
    }
    #endregion
}
