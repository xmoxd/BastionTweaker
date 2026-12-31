using System.Globalization;
using Bastion.Core.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Tests.Gaming;

namespace Bastion.Tests.Memory;

/// <summary>
/// Optimize, Memory: the card shows what Windows reports, Free up memory reports the
/// measured rise in available memory, Close asks an app with a window to close, and End
/// asks first and ends only the processes it read.
/// </summary>
public sealed class MemoryViewModelTests : IDisposable
{
    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly FakeMemorySystem machine = new FakeMemorySystem();
    private readonly RecordingAppCloser closer = new RecordingAppCloser();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly MemoryViewModel page;
    #endregion

    public MemoryViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 31, 14, 32, 0, TimeSpan.Zero));
        MemoryBooster booster = new MemoryBooster(machine, closer, new FixedGamingCatalog(), new FixedSecurityProducts(), time);
        page = new MemoryViewModel(booster, dialogs, new ResourceFileStrings(), time);
        machine.Add(10, @"C:\Program Files\Contoso\Browser\contoso.exe", 2048, true, "Contoso Browser");
        machine.Add(11, @"C:\Program Files\Contoso\Browser\contoso.exe", 400);
        machine.Add(20, @"C:\Users\alex\AppData\Local\Northwind\northwind.exe", 600, false, "Northwind Chat");
        machine.Add(21, @"C:\Users\alex\AppData\Local\Northwind\northwind.exe", 220, false, "Northwind Chat");
        machine.Add(30, @"C:\Windows\System32\dwm.exe", 300);
    }

    #region Public Methods
    [Fact]
    public async Task TheCardShowsWhatWindowsReportsAsync()
    {
        await page.LoadAsync(CancellationToken.None);

        Assert.Equal("12.0 GB", page.InUseText);
        Assert.Equal("of 16 GB", page.TotalText);
        Assert.Equal(75, page.UsedPercent);
        Assert.Equal("75% in use · 4.0 GB available · 1.0 GB cached", page.FootText);
        Assert.False(page.IsMemoryHigh);
        Assert.Equal(["Contoso Browser", "Northwind Chat"], page.Apps.Select(app => app.Name));
        Assert.Equal("2.4 GB · 2 processes · Open window", page.Apps[0].Detail);
        Assert.Equal(("Close", "Close Contoso Browser"), (page.Apps[0].ButtonText, page.Apps[0].ButtonName));
        Assert.Equal("820 MB · 2 processes · In the background", page.Apps[1].Detail);
        Assert.Equal("End", page.Apps[1].ButtonText);
    }

    [Fact]
    public async Task MemoryFromEightyFivePercentInUseIsHighAsync()
    {
        machine.AvailableBytes = 2 * FakeMemorySystem.Gigabyte;

        await page.LoadAsync(CancellationToken.None);

        Assert.True(page.IsMemoryHigh);
    }

    [Fact]
    public async Task FreeUpTrimsWhatItMayAndReportsTheMeasuredRiseAsync()
    {
        await page.LoadAsync(CancellationToken.None);

        await page.FreeUpCommand.ExecuteAsync(null);

        Assert.Equal([10, 11, 20, 21], machine.Trimmed);
        Assert.Equal("Freed 400 MB at " + DisplayTime(), page.ResultText);
        Assert.Equal("11.6 GB", page.InUseText);
        Assert.False(page.IsFreeing);
    }

    [Fact]
    public async Task NothingFreedSaysSoAsync()
    {
        machine.FreedPerTrim = 0;
        await page.LoadAsync(CancellationToken.None);

        await page.FreeUpCommand.ExecuteAsync(null);

        Assert.Equal("Nothing more to free at " + DisplayTime(), page.ResultText);
    }

    [Fact]
    public async Task CloseAsksEachProcessOfAnAppWithAWindowAsync()
    {
        await page.LoadAsync(CancellationToken.None);

        page.Apps[0].Command.Execute(null);
        await WaitForAsync(() => page.ResultText.Length > 0);

        Assert.Equal([10, 11], closer.Asked);
        Assert.Equal("Asked Contoso Browser to close. It may ask to save first.", page.ResultText);
        Assert.Empty(machine.Ended);
    }

    [Fact]
    public async Task EndAsksFirstAndCancelLeavesTheAppRunningAsync()
    {
        dialogs.Answer = false;
        await page.LoadAsync(CancellationToken.None);

        page.Apps[1].Command.Execute(null);
        await WaitForAsync(() => dialogs.Asked.Count > 0);

        (string title, string message, string confirm, string cancel) = dialogs.Asked[0];
        Assert.Equal("End Northwind Chat?", title);
        Assert.StartsWith("Northwind Chat has no open window, so it can't be asked to close. Ending it stops its 2 processes straight away and frees about 820 MB.", message, StringComparison.Ordinal);
        Assert.Equal(("End", "Cancel"), (confirm, cancel));
        Assert.Empty(machine.Ended);
    }

    [Fact]
    public async Task EndStopsOnlyTheProcessesItReadAsync()
    {
        dialogs.Answer = true;
        await page.LoadAsync(CancellationToken.None);

        page.Apps[1].Command.Execute(null);
        await WaitForAsync(() => page.ResultText.Length > 0);

        Assert.Equal([(20, 1020L), (21, 1021L)], machine.Ended);
        Assert.Equal("Ended Northwind Chat", page.ResultText);
    }

    public void Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
    }
    #endregion

    #region Static Methods
    private static string DisplayTime()
    {
        return Bastion.Presentation.Services.DisplayFormatter.FormatTime(new DateTimeOffset(2026, 12, 31, 14, 32, 0, TimeSpan.Zero).ToLocalTime());
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (int attempt = 0; attempt < 100 && !condition(); attempt++)
            await Task.Delay(20);

        Assert.True(condition());
    }
    #endregion
}
