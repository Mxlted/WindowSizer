using System.IO;
using System.Windows.Input;
using WindowSizer.Models;
using WindowSizer.Services;
using WindowSizer.ViewModels;
using Xunit;
using static WindowSizer.Services.NativeMethods;

namespace WindowSizer.Tests;

public class PlacementTests
{
    [Theory]
    [InlineData(-1921, -75, 1921, 1003)]
    [InlineData(0, 0, 1366, 728)]
    [InlineData(240, -1200, 1111, 1999)]
    public void ZonesShareEdgesAndCoverTheWorkArea(int x, int y, int width, int height)
    {
        var work = new RECT(x, y, x + width, y + height);
        var halves = SnapZone.Halves.Select(z => z.Bounds(work)).ToArray();
        Assert.Equal(work.Left, halves[0].Left);
        Assert.Equal(halves[0].Right, halves[1].Left);
        Assert.Equal(work.Right, halves[1].Right);
        Assert.Equal(halves[2].Bottom, halves[3].Top);
        var corners = SnapZone.Corners.Select(z => z.Bounds(work)).ToArray();
        Assert.Equal(halves[0].Right, corners[3].Left);
        Assert.Equal(halves[2].Bottom, corners[3].Top);
        Assert.Equal((long)width * height, corners.Sum(r => (long)r.Width * r.Height));
        var thirds = SnapZone.Thirds.Select(z => z.Bounds(work)).ToArray();
        Assert.Equal(thirds[0].Right, thirds[1].Left);
        Assert.Equal(thirds[1].Right, thirds[2].Left);
        Assert.Equal(width, thirds.Take(3).Sum(r => r.Width));
        Assert.Equal(thirds[1].Right, thirds[3].Right);
        Assert.Equal(thirds[1].Left, thirds[4].Left);
        Assert.Equal(13, SnapZone.All.Select(z => z.Id).Distinct().Count());
    }

    [Fact]
    public void PhysicalFrameInsetsRoundTripAndRejectMixedUnits()
    {
        var outer = new RECT(-1508, 40, -492, 848);
        var frame = new RECT(-1500, 40, -500, 840);
        var insets = WindowSizerLogic.ComputeInsets(outer, frame);
        Assert.Equal(outer, WindowSizerLogic.ToWindowRect(frame.Left, frame.Top, frame.Width, frame.Height, insets));
        Assert.Equal(WindowSizerLogic.FrameInsets.Zero, WindowSizerLogic.ComputeInsets(outer, new RECT(0, 0, 640, 400)));
    }

    [Fact]
    public void MonitorMoveClampsSizeAndOffsetToSmallerDisplay()
    {
        var moved = WindowSizerLogic.TranslateToWorkArea(new RECT(400, 300, 2200, 1700), new RECT(0, 0, 2560, 1440), new RECT(-1280, -100, 0, 620));
        Assert.Equal(new RECT(-1280, -100, 0, 620), moved);
    }

    [Theory]
    [InlineData(0, 0, 0, 100)]
    [InlineData(int.MaxValue, 0, 700, 400)]
    [InlineData(int.MinValue, 0, 700, 400)]
    [InlineData(0, 0, int.MaxValue, 400)]
    public void InvalidDimensionsCannotOverflowWin32(int x, int y, int w, int h) =>
        Assert.False(WindowSizerLogic.ValidGeometry(x, y, w, h));

    [Theory]
    [InlineData("Alt+Alt", false)]
    [InlineData("F4", false)]
    [InlineData("Ctrl+LeftShift", false)]
    [InlineData("Ctrl+A+B", false)]
    [InlineData("Ctrl+Alt+Left", true)]
    [InlineData("win+shift+F11", true)]
    public void ShortcutParserRequiresOneKeyAndModifier(string text, bool valid) =>
        Assert.Equal(valid, HotkeyService.TryParse(text, out _, out _));

    [Fact]
    public void SearchMatchesTitleProcessAndMonitor()
    {
        var win = new WindowInfo { Title="Reference notes", ProcessName="editor", Monitor="Display 2" };
        Assert.All(new[]{"NOTES", " edit ", "display 2", ""}, query => Assert.True(MainViewModel.MatchesSearch(win, query)));
        Assert.False(MainViewModel.MatchesSearch(win, "other"));
    }

    [Fact]
    public void BoundWindowListKeepsSelectionAndEditsDuringRefresh()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                using var hotkeys = new HotkeyService();
                var vm = new MainViewModel(new StorageService(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())),
                    new WindowService(), hotkeys);
                vm.PauseBackgroundWork();
                var list = new System.Windows.Controls.ListBox { ItemsSource = vm.WindowList };
                vm.Windows.CollectionChanged += (_, _) => { _ = vm.HasNoResults; };
                var window = new WindowInfo { Handle = new(11), ProcessId = 20, Title = "Notes", Width = 600, Height = 480 };
                vm.MergeWindows([window]);
                Assert.Single(list.Items.Cast<WindowInfo>());
                vm.SelectedWindow = window;
                vm.TargetWidth = "705";
                vm.MergeWindows([new WindowInfo { Handle = new(11), ProcessId = 20, Title = "Notes updated", Width = 640, Height = 480 }]);
                Assert.Same(window, vm.SelectedWindow);
                Assert.Equal("705", vm.TargetWidth);
                Assert.Equal(640, window.Width);
                vm.SearchText = "other";
                Assert.True(vm.HasNoResults);
                Assert.Null(vm.SelectedWindow);
                vm.SearchText = "";
                vm.MergeWindows([new WindowInfo { Handle = new(11), ProcessId = 21, Title = "Different process" }]);
                Assert.NotSame(window, vm.Windows.Single());
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Fact]
    public void VersionOneSettingsKeepPresetIdsHotkeysAndUserPreferences()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var storage = new StorageService(dir.FullName);
            File.WriteAllText(storage.SettingsPath, """
                {"sizePresets":[{"id":"s","name":"Capture","width":900,"height":600}],
                 "layoutPresets":[{"id":"l","name":"Left","x":-900,"y":0,"width":900,"height":600,"targetProcessName":"editor"}],
                 "theme":"Oled","hotkeys":{"l":"Ctrl+Alt+F11"},"autoRefreshIntervalSeconds":0,"hotkeysEnabled":false}
                """);
            var settings = storage.Load();
            settings.DisabledHotkeys.Add("l");
            storage.Save(settings);
            var back = storage.Load();
            Assert.Equal("s", Assert.Single(back.SizePresets).Id);
            var layout = Assert.Single(back.LayoutPresets);
            Assert.Equal(("l", -900, "editor"), (layout.Id, layout.X, layout.TargetProcessName));
            Assert.Equal("Ctrl+Alt+F11", back.Hotkeys[layout.Id]);
            Assert.Equal("l", Assert.Single(back.DisabledHotkeys));
            Assert.Equal("Oled", back.Theme);
            Assert.False(back.HotkeysEnabled);
            Assert.Equal(0, back.AutoRefreshIntervalSeconds);
        }
        finally { dir.Delete(true); }
    }
}
