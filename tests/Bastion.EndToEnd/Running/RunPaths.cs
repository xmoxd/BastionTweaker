namespace Bastion.EndToEnd.Running;

/// <summary>
/// The folders of a run inside the test machine. Everything lives under one root the
/// host script creates and copies back: the app, this runner, a copy of git, the files
/// the steps make and the results.
/// </summary>
public sealed class RunPaths
{
    #region Properties
    public string Root { get; }

    public string App
    {
        get
        {
            return Path.Join(Root, "app");
        }
    }

    public string AppExe
    {
        get
        {
            return Path.Join(App, "BastionTweaker.exe");
        }
    }

    public string Git
    {
        get
        {
            return Path.Join(Root, "git");
        }
    }

    public string Work
    {
        get
        {
            return Path.Join(Root, "work");
        }
    }

    public string Results
    {
        get
        {
            return Path.Join(Root, "results");
        }
    }

    public string Shots
    {
        get
        {
            return Path.Join(Results, "shots");
        }
    }

    public string StatePath
    {
        get
        {
            return Path.Join(Results, "state.json");
        }
    }

    public string StatusPath
    {
        get
        {
            return Path.Join(Results, "status.json");
        }
    }

    public string LogPath
    {
        get
        {
            return Path.Join(Results, "runner.log");
        }
    }

    public string Runner
    {
        get
        {
            return AppContext.BaseDirectory;
        }
    }

    public string RunnerExe
    {
        get
        {
            return Environment.ProcessPath ?? Path.Join(AppContext.BaseDirectory, "Bastion.EndToEnd.exe");
        }
    }

    public string Spec
    {
        get
        {
            return Path.Join(AppContext.BaseDirectory, "Spec");
        }
    }
    #endregion

    public RunPaths(string root)
    {
        Root = Path.GetFullPath(root);
    }

    #region Public Methods
    public void Create()
    {
        Directory.CreateDirectory(Work);
        Directory.CreateDirectory(Results);
        Directory.CreateDirectory(Shots);
    }

    public string WorkPath(string relative)
    {
        return Path.Join(Work, relative);
    }
    #endregion
}
