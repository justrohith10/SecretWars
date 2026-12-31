using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using Path = System.IO.Path;

namespace DoomsdayLauncher;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) LogCrash(ex);
        };
        var app = new Application();
        app.DispatcherUnhandledException += (_, e) =>
        {
            LogCrash(e.Exception);
            MessageBox.Show($"Launcher error:\n{e.Exception.Message}", "Secret Wars Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };
        app.Run(new DoomsdayWindow());
    }

    private static void LogCrash(Exception ex)
    {
        try
        {
            var logs = Path.Combine(AppContext.BaseDirectory, "logs");
            Directory.CreateDirectory(logs);
            File.AppendAllText(Path.Combine(logs, "launcher-error.log"), $"[{DateTime.Now:O}] {ex}\r\n");
        }
        catch { }
    }
}

public sealed class DoomsdayWindow : Window
{
    private static readonly Brush BgDeep = Brush("#F6F5F1");
    private static readonly Brush BgSide = Brush("#EFECE4");
    private static readonly Brush BgCard = Brush("#FFFFFF");
    private static readonly Brush BgInputDark = Brush("#F2EFE8");
    private static readonly Brush BgComboLight = Brush("#FFF8E6");
    private static readonly Brush TextBlack = Brush("#1A1508");
    private static readonly Brush BorderGreen = Brush("#D9CEB2");
    private static readonly Brush AccentGreen = Brush("#C89B2B");
    private static readonly Brush AccentLight = Brush("#9A7214");
    private static readonly Brush TextMain = Brush("#1C1917");
    private static readonly Brush TextMuted = Brush("#6B6459");

    private static readonly string[] BuildNames =
    {
        "Vodka Continued (1.1.2)",
        "VIctory Suspect (v2.4.0)",
        "larp-more-better (v0.8.1)"
    };
    private static readonly string[] BuildBadges =
    {
        "Main · +4% CPU · MFG 1.8.1",
        "NVIDIA Edition · DLSSNR + XeSS",
        "RenoDX HDR · Beer RR · CAS"
    };
    private static readonly Color[] SeriesColors =
    {
        Color.FromRgb(200, 155, 43),
        Color.FromRgb(37, 99, 235),
        Color.FromRgb(220, 38, 38)
    };

    private readonly string _root;
    private readonly string _bin;
    private readonly string _logPath;
    private readonly string _benchPath;
    private readonly PcSpecs _specs;

    private Process? _gameProc;
    private string _activeSessionBuild = "";
    private DateTime _activeSessionStartUtc;
    private DispatcherTimer? _timer;
    private bool _loading;
    private int _selectedBuildIndex;

    private readonly Button[] _navBtns;
    private readonly ScrollViewer _viewHome = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer _viewCompare = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer _viewSettings = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Grid _viewLogs = new();
    private readonly Grid _viewSaves = new();
    private readonly ScrollViewer _viewMods = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ScrollViewer _viewHelp = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private ModsConfig _modsConfig = new();
    private readonly TextBox _modsFolderBox = new() { Background = BgInputDark, Foreground = TextMain, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), Padding = new Thickness(8, 5, 8, 5), FontSize = 12, IsReadOnly = true };
    private readonly StackPanel _modsListHost = new();
    private readonly TextBlock _modsStatusText = new() { FontSize = 11.5, Foreground = AccentLight, Margin = new Thickness(0, 4, 0, 8), TextWrapping = TextWrapping.Wrap };

    private readonly Ellipse _statusDot = new() { Width = 8, Height = 8, Fill = AccentGreen, Margin = new Thickness(0, 0, 8, 0) };
    private readonly TextBlock _heroEyebrow = new() { Text = "READY TO PLAY", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentLight };
    private readonly TextBlock _heroSub = new() { FontSize = 12.5, Foreground = TextMuted, Margin = new Thickness(0, 3, 0, 10) };
    private readonly TextBlock _statusText = new() { FontSize = 11.5, Foreground = TextMuted, Margin = new Thickness(0, 8, 0, 0) };

    private readonly Button[] _buildCardBtns = new Button[BuildNames.Length];
    private readonly TextBlock[] _buildTitleBlocks = new TextBlock[BuildNames.Length];
    private readonly TextBlock[] _buildBadgeBlocks = new TextBlock[BuildNames.Length];
    private readonly Button _playBtn;
    private readonly Button _stopBtn;
    private Button _updQuickBtn = null!;

    private readonly ComboBox _runtimeBox = new();
    private readonly ComboBox _consoleBox = new();
    private readonly ComboBox _fpsBox = new();
    private readonly ComboBox _budgetBox = new();
    private readonly ComboBox _upscalerQuickBox = new();
    private readonly TextBox _gameDirBox = new() { Background = BgInputDark, Foreground = TextMain, CaretBrush = AccentLight, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), Padding = new Thickness(9, 6, 9, 6), FontSize = 12.5 };
    private readonly CheckBox _skipIntroBox = new() { Content = "Skip Intro (-skipToIIS)", IsChecked = false, Foreground = TextMain, FontSize = 12.5 };
    private readonly TextBox _extraEnvBox = new() { Background = BgDeep, Foreground = TextMain, CaretBrush = AccentLight, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), Padding = new Thickness(8), FontFamily = new FontFamily("Consolas"), FontSize = 12, Height = 76, AcceptsReturn = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };

    private readonly Dictionary<string, ComboBox> _optionCombos = new(StringComparer.OrdinalIgnoreCase);
    private readonly StackPanel _dynamicSettingsHost = new();
    private readonly TextBox _watchReportBox = new() { Background = BgInputDark, Foreground = TextMain, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), Padding = new Thickness(10), FontFamily = new FontFamily("Consolas"), FontSize = 11.5, Height = 190, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly TextBlock _presetStatus = new() { FontSize = 11.5, Foreground = AccentLight, Margin = new Thickness(0, 6, 0, 0) };

    private readonly TextBlock _statFps = new() { Text = "–", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = AccentLight, Margin = new Thickness(0, 3, 0, 0) };
    private readonly TextBlock _statVram = new() { Text = "–", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 3, 0, 0) };
    private readonly TextBlock _statRam = new() { Text = "–", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 3, 0, 0) };
    private readonly TextBlock _statDraws = new() { Text = "–", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 3, 0, 0) };

    private readonly StackPanel _compareTableHost = new();
    private readonly Canvas _barChartCanvas = new() { Height = 180, Background = BgDeep };
    private readonly Canvas _lineChartCanvas = new() { Height = 210, Background = BgDeep };
    private readonly TextBlock _compareSummaryText = new() { FontSize = 12, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 10), TextWrapping = TextWrapping.Wrap };

    private readonly TextBox _fullLogBox = new() { Background = BgCard, Foreground = TextMain, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), FontFamily = new FontFamily("Consolas"), FontSize = 11.5, IsReadOnly = true, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, TextWrapping = TextWrapping.NoWrap };
    private readonly ListBox _savesList = new() { Background = BgCard, Foreground = TextMain, BorderBrush = BorderGreen, FontFamily = new FontFamily("Consolas"), FontSize = 12 };

    public DoomsdayWindow()
    {
        _root = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        _bin = Path.Combine(_root, "bin");
        _logPath = Path.Combine(_root, "logs", "play.log");
        _benchPath = Path.Combine(_root, "logs", "benchmarks.json");
        _specs = PcSpecs.Detect();

        Title = "SECRET WARS LAUNCHER · v2.0";
        Width = 980;
        Height = 680;
        MinWidth = 860;
        MinHeight = 580;
        Background = BgDeep;
        Foreground = TextMain;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI");

        _playBtn = MakePrimaryButton("PLAY · Vodka Continued (1.1.2)", (_, _) => LaunchSelected());
        _stopBtn = MakeStopButton("Close Game", (_, _) => StopGame());
        _stopBtn.IsEnabled = false;

        var navHome = MakeNavButton("Home");
        var navCompare = MakeNavButton("Compare");
        var navSettings = MakeNavButton("Settings");
        var navLogs = MakeNavButton("Logs");
        var navSaves = MakeNavButton("Saves");
        var navMods = MakeNavButton("Mods");
        var navHelp = MakeNavButton("Help");
        _navBtns = new[] { navHome, navCompare, navSettings, navLogs, navSaves, navMods, navHelp };

        var rootGrid = new Grid();
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
        rootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // Sidebar
        var sideBorder = new Border { Background = BgSide, BorderBrush = BorderGreen, BorderThickness = new Thickness(0, 0, 1, 0), Padding = new Thickness(12, 16, 12, 16) };
        var sideDock = new DockPanel();

        var brandRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 0, 6, 20) };
        var badge = new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Background = Brush("#FFF8E6"), BorderBrush = AccentGreen, BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 0, 10, 0) };
        badge.Child = new TextBlock { Text = "S", FontWeight = FontWeights.ExtraBold, FontSize = 15, Foreground = AccentLight, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var brandTxt = new StackPanel();
        brandTxt.Children.Add(new TextBlock { Text = "SECRET WARS", FontWeight = FontWeights.ExtraBold, FontSize = 14.5, Foreground = AccentGreen });
        brandTxt.Children.Add(new TextBlock { Text = "GTA VI · PC", FontSize = 10.5, Foreground = TextMuted });
        brandRow.Children.Add(badge);
        brandRow.Children.Add(brandTxt);
        DockPanel.SetDock(brandRow, Dock.Top);
        sideDock.Children.Add(brandRow);

        var navStack = new StackPanel();
        foreach (var b in _navBtns) navStack.Children.Add(b);
        DockPanel.SetDock(navStack, Dock.Top);
        sideDock.Children.Add(navStack);

        var sideFoot = new Border { VerticalAlignment = VerticalAlignment.Bottom, Background = BgCard, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7), Padding = new Thickness(9) };
        var footStack = new StackPanel();
        footStack.Children.Add(new TextBlock { Text = "MULTI-BUILD LAUNCHER", FontSize = 10, FontWeight = FontWeights.Bold, Foreground = AccentGreen });
        footStack.Children.Add(new TextBlock { Text = $"{_specs.GpuVendor} · {_specs.VramGb:F0}GB VRAM", FontSize = 10, Foreground = TextMuted, Margin = new Thickness(0, 2, 0, 0) });
        sideFoot.Child = footStack;
        DockPanel.SetDock(sideFoot, Dock.Bottom);
        sideDock.Children.Add(sideFoot);
        sideBorder.Child = sideDock;
        Grid.SetColumn(sideBorder, 0);
        rootGrid.Children.Add(sideBorder);

        // Main Content
        var mainHost = new Grid { Margin = new Thickness(20) };
        BuildHome();
        BuildCompare();
        BuildSettings();
        BuildLogs();
        BuildSaves();
        BuildMods();
        BuildHelp();
        mainHost.Children.Add(_viewHome);
        mainHost.Children.Add(_viewCompare);
        mainHost.Children.Add(_viewSettings);
        mainHost.Children.Add(_viewLogs);
        mainHost.Children.Add(_viewSaves);
        mainHost.Children.Add(_viewMods);
        mainHost.Children.Add(_viewHelp);
        Grid.SetColumn(mainHost, 1);
        rootGrid.Children.Add(mainHost);

        Content = rootGrid;

        Loaded += (_, _) =>
        {
            var ver = BuildUpdater.LoadVersions(_root);
            BuildNames[0] = $"Vodka Continued ({ver.VodkaContinuedVersion.Replace("vodka-continued-", "")})";
            BuildNames[1] = $"VIctory Suspect ({ver.SuspectVersion})";
            BuildNames[2] = $"larp-more-better ({ver.LmbVersion})";
            RefreshBuildCards();
            LoadConfig();
            ImportPlayLogIfMissing();
            ShowTab("Home");
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1000) };
            _timer.Tick += (_, _) => RefreshState();
            _timer.Start();
            RefreshState();
            _ = SilentCheckUpdatesAsync();
        };
    }

    private void BuildHome()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };

        // Hero Card with Prominent 4-Build Selector right above PLAY
        var hero = MakeCard(new Thickness(18, 16, 18, 16), new Thickness(0, 0, 0, 12));
        var hs = new StackPanel();
        var eyeRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 5) };
        eyeRow.Children.Add(_statusDot);
        eyeRow.Children.Add(_heroEyebrow);
        hs.Children.Add(eyeRow);
        hs.Children.Add(new TextBlock { Text = "GTA VI · Secret Wars", FontSize = 21, FontWeight = FontWeights.ExtraBold, Foreground = TextMain });
        hs.Children.Add(_heroSub);

        hs.Children.Add(new TextBlock { Text = "SELECT BUILD TO LAUNCH:", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentGreen, Margin = new Thickness(0, 2, 0, 6) });
        var buildGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < BuildNames.Length; i++)
        {
            buildGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            int idx = i;
            var cardStack = new StackPanel();
            var titleTb = new TextBlock { Text = BuildNames[i], FontWeight = FontWeights.Bold, FontSize = 11.5, Foreground = TextMain, TextTrimming = TextTrimming.CharacterEllipsis };
            var badgeTb = new TextBlock { Text = BuildBadges[i], FontSize = 9.5, Foreground = TextMuted, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            _buildTitleBlocks[i] = titleTb;
            _buildBadgeBlocks[i] = badgeTb;
            cardStack.Children.Add(titleTb);
            cardStack.Children.Add(badgeTb);

            var b = new Button
            {
                Content = cardStack,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(8, 8, 8, 8),
                Margin = i == 0 ? new Thickness(0, 0, 4, 0) : i == BuildNames.Length - 1 ? new Thickness(4, 0, 0, 0) : new Thickness(4, 0, 4, 0),
                BorderThickness = new Thickness(1.5),
                Cursor = Cursors.Hand
            };
            b.Click += (_, _) => SetSelectedBuild(idx);
            Grid.SetColumn(b, i);
            _buildCardBtns[i] = b;
            buildGrid.Children.Add(b);
        }
        hs.Children.Add(buildGrid);

        var btnRow = new StackPanel { Orientation = Orientation.Horizontal };
        _playBtn.Margin = new Thickness(0, 0, 10, 0);
        _stopBtn.Margin = new Thickness(0, 0, 10, 0);
        var fixQuick = MakeGhostButton("Fix Saves", (_, _) => FixSaves()); fixQuick.Margin = new Thickness(0, 0, 8, 0);
        var fixLaunchQuick = MakeGhostButton("Fix Launch", (_, _) => RepairRuntimeFiles(silent: false)); fixLaunchQuick.Margin = new Thickness(0, 0, 8, 0);
        var prepQuick = MakeGhostButton("Pre-Compile Shaders", (_, _) => PrecompileSelected()); prepQuick.Margin = new Thickness(0, 0, 8, 0);
        _updQuickBtn = MakePrimaryButton("Update Available", (_, _) => _ = CheckAndUpdateBuildsAsync());
        _updQuickBtn.Margin = new Thickness(0, 0, 8, 0);
        _updQuickBtn.Visibility = Visibility.Collapsed;
        var cmpQuick = MakeGhostButton("Compare", (_, _) => ShowTab("Compare"));
        btnRow.Children.Add(_playBtn);
        btnRow.Children.Add(_stopBtn);
        btnRow.Children.Add(fixQuick);
        btnRow.Children.Add(fixLaunchQuick);
        btnRow.Children.Add(prepQuick);
        btnRow.Children.Add(_updQuickBtn);
        btnRow.Children.Add(cmpQuick);
        hs.Children.Add(btnRow);
        hs.Children.Add(_statusText);
        hero.Child = hs;
        panel.Children.Add(hero);

        // Game Folder Picker directly on Home
        var dirCard = MakeCard(new Thickness(16, 11, 16, 11), new Thickness(0, 0, 0, 12));
        var ds = new StackPanel();
        ds.Children.Add(new TextBlock { Text = "GTA VI Game Folder (game_scarlett_master.exe)", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, FontSize = 12, Margin = new Thickness(0, 0, 0, 6) });
        var dg = new Grid();
        dg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        dg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_gameDirBox, 0);
        var browse = MakeGhostButton("Browse...", (_, _) => BrowseGameDir());
        browse.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(browse, 1);
        var autoBtn = MakeGhostButton("Auto-Find", (_, _) => AutoFindGameDir(notifyIfMissing: true));
        autoBtn.Margin = new Thickness(8, 0, 0, 0);
        Grid.SetColumn(autoBtn, 2);
        dg.Children.Add(_gameDirBox);
        dg.Children.Add(browse);
        dg.Children.Add(autoBtn);
        ds.Children.Add(dg);
        dirCard.Child = ds;
        panel.Children.Add(dirCard);

        // Quick Settings
        var quick = MakeCard(new Thickness(16, 12, 16, 14), new Thickness(0, 0, 0, 12));
        var qg = new Grid();
        for (int i = 0; i < 4; i++) qg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        StyleCombo(_runtimeBox, BuildNames, 0);
        _runtimeBox.SelectionChanged += (_, _) => { if (!_loading && _runtimeBox.SelectedIndex >= 0) SetSelectedBuild(_runtimeBox.SelectedIndex); };
        StyleCombo(_consoleBox, new[] { "Series S (8GB)", "Series X" }, 0);
        StyleCombo(_fpsBox, new[] { "30", "40", "60" }, 2);
        StyleCombo(_budgetBox, new[] { "default", "2000", "2500", "3000", "3500" }, 2);
        StyleCombo(_upscalerQuickBox, new[] { "off", "dlss", "fsr" }, 1);
        _fpsBox.SelectionChanged += (_, _) => SyncQuickToOption("frame_rate", _fpsBox);
        _budgetBox.SelectionChanged += (_, _) => SyncQuickToOption("stream_budget", _budgetBox);
        _upscalerQuickBox.SelectionChanged += (_, _) => SyncQuickToOption("upscaler", _upscalerQuickBox);

        qg.Children.Add(Labeled("Console Profile", _consoleBox, 0, new Thickness(0, 0, 8, 0)));
        qg.Children.Add(Labeled("Frame Rate Cap", _fpsBox, 1, new Thickness(4, 0, 4, 0)));
        qg.Children.Add(Labeled("Stream Budget (MB)", _budgetBox, 2, new Thickness(4, 0, 4, 0)));
        qg.Children.Add(Labeled("Upscaler (DLSS/FSR)", _upscalerQuickBox, 3, new Thickness(8, 0, 0, 0)));
        quick.Child = qg;
        panel.Children.Add(quick);

        // Compact 4-card Live Telemetry Strip
        var statsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        for (int i = 0; i < 4; i++) statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        statsGrid.Children.Add(StatCard("LAST FPS", _statFps, 0, new Thickness(0, 0, 6, 0)));
        statsGrid.Children.Add(StatCard("VRAM", _statVram, 1, new Thickness(3, 0, 3, 0)));
        statsGrid.Children.Add(StatCard("COMMIT", _statRam, 2, new Thickness(3, 0, 3, 0)));
        statsGrid.Children.Add(StatCard("DRAWS/FRAME", _statDraws, 3, new Thickness(6, 0, 0, 0)));
        panel.Children.Add(statsGrid);

        // Quick Tools Row
        var tools = MakeCard(new Thickness(14, 10, 14, 10), new Thickness(0));
        var toolRow = new StackPanel { Orientation = Orientation.Horizontal };
        var bSaves = MakeGhostButton("Open Saves", (_, _) => OpenFolder(@"data\7952987A\saves")); bSaves.Margin = new Thickness(0, 0, 8, 0);
        var bCache = MakeGhostButton("Open Cache", (_, _) => OpenFolder("cache")); bCache.Margin = new Thickness(0, 0, 8, 0);
        var bLog = MakeGhostButton("Open play.log", (_, _) => OpenLog()); bLog.Margin = new Thickness(0, 0, 8, 0);
        var bOpt = MakeGhostButton("Optimize Settings for My PC", (_, _) => ApplyOptimizedPreset());
        toolRow.Children.Add(bSaves);
        toolRow.Children.Add(bCache);
        toolRow.Children.Add(bLog);
        toolRow.Children.Add(bOpt);
        tools.Child = toolRow;
        panel.Children.Add(tools);

        _viewHome.Content = panel;
    }

    private void BuildCompare()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        var topRow = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        topRow.Children.Add(new TextBlock { Text = "Build Performance Comparison", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextMain });
        var btnBar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var bImp = MakeGhostButton("Record Current play.log", (_, _) => { ImportPlayLogAsSession(); RefreshCompareView(); }); bImp.Margin = new Thickness(0, 0, 8, 0);
        var bClr = MakeStopButton("Clear History", (_, _) => { BenchmarkStore.Save(_benchPath, new List<SessionRecord>()); RefreshCompareView(); });
        btnBar.Children.Add(bImp);
        btnBar.Children.Add(bClr);
        topRow.Children.Add(btnBar);
        panel.Children.Add(topRow);

        panel.Children.Add(_compareSummaryText);

        var tableCard = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 12));
        var ts = new StackPanel();
        ts.Children.Add(new TextBlock { Text = "Recorded Build Stats (Auto-recorded from every play session)", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 8) });
        ts.Children.Add(_compareTableHost);
        tableCard.Child = ts;
        panel.Children.Add(tableCard);

        var barCard = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 12));
        var bs = new StackPanel();
        bs.Children.Add(new TextBlock { Text = "Average & Max FPS by Build", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 8) });
        bs.Children.Add(_barChartCanvas);
        barCard.Child = bs;
        panel.Children.Add(barCard);

        var lineCard = MakeCard(new Thickness(14), new Thickness(0));
        var ls = new StackPanel();
        ls.Children.Add(new TextBlock { Text = "FPS Timeline Graph (Session Progress 0% → 100%)", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 8) });
        ls.Children.Add(_lineChartCanvas);
        lineCard.Child = ls;
        panel.Children.Add(lineCard);

        _viewCompare.Content = panel;
        SizeChanged += (_, _) => { if (_viewCompare.Visibility == Visibility.Visible) RefreshCompareView(); };
    }

    private void BuildSettings()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        panel.Children.Add(new TextBlock { Text = "Settings & F10 Graphics Control", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 10) });

        // PC Specs + Presets Card
        var specCard = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 10));
        var ss = new StackPanel();
        ss.Children.Add(new TextBlock { Text = "Detected PC Hardware & Presets (Saved to options.ini)", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 4) });
        ss.Children.Add(new TextBlock { Text = _specs.Summary, Foreground = TextMain, FontSize = 12.5, Margin = new Thickness(0, 0, 0, 10) });
        var pRow = new WrapPanel { Orientation = Orientation.Horizontal };
        var bOpt = MakePrimaryButton("Optimized (My PC)", (_, _) => ApplyOptimizedPreset()); bOpt.Margin = new Thickness(0, 0, 8, 6);
        var bDef = MakeGhostButton("Default (Game Default)", (_, _) => ApplyDefaultPreset()); bDef.Margin = new Thickness(0, 0, 8, 6);
        var bLow = MakeGhostButton("Low Graphics", (_, _) => ApplyQualityPreset("low", "Low Graphics")); bLow.Margin = new Thickness(0, 0, 8, 6);
        var bMid = MakeGhostButton("Mid Graphics", (_, _) => ApplyQualityPreset("mid", "Mid Graphics")); bMid.Margin = new Thickness(0, 0, 8, 6);
        var bHigh = MakeGhostButton("High Graphics", (_, _) => ApplyQualityPreset("high", "High Graphics")); bHigh.Margin = new Thickness(0, 0, 8, 6);
        var bSave = MakeGhostButton("Save Manual Changes", (_, _) => { SaveConfig(); _presetStatus.Text = "Saved all settings to options.ini and launcher config."; }); bSave.Margin = new Thickness(0, 0, 8, 6);
        pRow.Children.Add(bOpt);
        pRow.Children.Add(bDef);
        pRow.Children.Add(bLow);
        pRow.Children.Add(bMid);
        pRow.Children.Add(bHigh);
        pRow.Children.Add(bSave);
        ss.Children.Add(pRow);
        ss.Children.Add(_presetStatus);
        specCard.Child = ss;
        panel.Children.Add(specCard);

        // PortWatch & BuildWatch Live Analyzer Card
        var watchCard = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 10));
        var ws = new StackPanel();
        var wHdr = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        wHdr.Children.Add(new TextBlock { Text = "PortWatch & BuildWatch Live Rank + PC Suitability", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, VerticalAlignment = VerticalAlignment.Center });
        var bCheckWatch = MakeGhostButton("Check PortWatch & BuildWatch", async (_, _) =>
        {
            _watchReportBox.Text = "Fetching live rankings from buildwatch.online & portwatch-vi.xyz...";
            _watchReportBox.Text = await WatchAnalyzer.AnalyzeAsync(_specs);
        });
        bCheckWatch.HorizontalAlignment = HorizontalAlignment.Right;
        wHdr.Children.Add(bCheckWatch);
        ws.Children.Add(wHdr);
        _watchReportBox.Text = $"PC Specs: {_specs.Summary}\r\nClick 'Check PortWatch & BuildWatch' to fetch live build rankings, playability %, and the best build recommendation for your hardware.";
        ws.Children.Add(_watchReportBox);
        watchCard.Child = ws;
        panel.Children.Add(watchCard);

        // Grouped F10 / settings.ini Settings (dynamically rebuilt from settings.ini)
        RebuildDynamicSettingsCards();
        panel.Children.Add(_dynamicSettingsHost);

        // Launch Options & Extra Env
        var optCard = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 10));
        var os = new StackPanel();
        os.Children.Add(new TextBlock { Text = "Launch Options & Extra Env (extra-env.txt)", FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 8) });
        _skipIntroBox.Margin = new Thickness(0, 0, 0, 8);
        os.Children.Add(_skipIntroBox);
        os.Children.Add(_extraEnvBox);
        optCard.Child = os;
        panel.Children.Add(optCard);

        _viewSettings.Content = panel;
    }

    private void BuildLogs()
    {
        _viewLogs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _viewLogs.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _viewLogs.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var hdr = new TextBlock { Text = "Logs (logs\\play.log)", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 10) };
        Grid.SetRow(hdr, 0);
        Grid.SetRow(_fullLogBox, 1);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var bClear = MakeGhostButton("Clear View", (_, _) => _fullLogBox.Clear()); bClear.Margin = new Thickness(0, 0, 8, 0);
        var bOpen = MakeGhostButton("Open play.log in Notepad", (_, _) => OpenLog());
        row.Children.Add(bClear);
        row.Children.Add(bOpen);
        Grid.SetRow(row, 2);

        _viewLogs.Children.Add(hdr);
        _viewLogs.Children.Add(_fullLogBox);
        _viewLogs.Children.Add(row);
    }

    private void BuildSaves()
    {
        _viewSaves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _viewSaves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        _viewSaves.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        _viewSaves.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var hdr = new TextBlock { Text = "Saves & Data", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 10) };
        Grid.SetRow(hdr, 0);

        var dropZone = new Border
        {
            Background = Brush("#FAF6EA"),
            BorderBrush = AccentGreen,
            BorderThickness = new Thickness(1.5),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 0, 10),
            AllowDrop = true,
            Cursor = Cursors.Hand
        };
        var dzStack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        dzStack.Children.Add(new TextBlock { Text = "Drag & Drop Save .zip Here (or click to browse)", FontWeight = FontWeights.Bold, FontSize = 13.5, Foreground = AccentLight, HorizontalAlignment = HorizontalAlignment.Center });
        dzStack.Children.Add(new TextBlock { Text = "Automatically backs up current saves, fixes folder hashes, and installs the save into all builds", FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
        dropZone.Child = dzStack;

        dropZone.DragEnter += (_, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                dropZone.Background = Brush("#F3E7C3");
            }
            else e.Effects = DragDropEffects.None;
            e.Handled = true;
        };
        dropZone.DragLeave += (_, _) => dropZone.Background = Brush("#FAF6EA");
        dropZone.Drop += (_, e) =>
        {
            dropZone.Background = Brush("#FAF6EA");
            if (e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                var zip = files.FirstOrDefault(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase));
                if (zip != null) ImportSaveZip(zip);
                else MessageBox.Show("Please drop a .zip file containing save containers.", "Secret Wars Saves", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        };
        dropZone.MouseLeftButtonUp += (_, _) =>
        {
            var dlg = new OpenFileDialog { Title = "Select Save .zip", Filter = "Zip archives (*.zip)|*.zip|All files|*.*" };
            if (dlg.ShowDialog() == true) ImportSaveZip(dlg.FileName);
        };
        Grid.SetRow(dropZone, 1);

        Grid.SetRow(_savesList, 2);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var bLoad = MakePrimaryButton("Load Save", (_, _) => LoadSelectedSave()); bLoad.Margin = new Thickness(0, 0, 8, 0);
        var bFix = MakeGhostButton("Fix", (_, _) => FixSaves()); bFix.Margin = new Thickness(0, 0, 8, 0);
        var bBak = MakeGhostButton("Backup", (_, _) => BackupSaves(SavesSlotDir(), "manual-backup", notify: true)); bBak.Margin = new Thickness(0, 0, 8, 0);
        var bRef = MakeGhostButton("Refresh", (_, _) => RefreshSaves()); bRef.Margin = new Thickness(0, 0, 8, 0);
        var bOpen = MakeGhostButton("Open Folder", (_, _) => OpenFolder(@"data\7952987A\saves"));
        row.Children.Add(bLoad);
        row.Children.Add(bFix);
        row.Children.Add(bBak);
        row.Children.Add(bRef);
        row.Children.Add(bOpen);
        Grid.SetRow(row, 3);

        _viewSaves.Children.Add(hdr);
        _viewSaves.Children.Add(dropZone);
        _viewSaves.Children.Add(_savesList);
        _viewSaves.Children.Add(row);
    }

    private void BuildMods()
    {
        var stack = new StackPanel();
        stack.Children.Add(new TextBlock { Text = "MODS & CHEAT MENU", FontSize = 18, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 4) });
        stack.Children.Add(new TextBlock { Text = "Select a mods folder containing .zip mod packs, .asi/.dll plugins, or VISE packages. Enable or disable mods before launching.", FontSize = 12.5, Foreground = TextMuted, Margin = new Thickness(0, 0, 0, 12), TextWrapping = TextWrapping.Wrap });

        _modsConfig = ModsManager.LoadConfig(_root);
        _modsFolderBox.Text = _modsConfig.ModsFolder;

        var folderCard = MakeCard(new Thickness(12), new Thickness(0, 0, 0, 10));
        var fcStack = new StackPanel();
        fcStack.Children.Add(new TextBlock { Text = "MODS / PACKS FOLDER", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 6) });
        var pathRow = new Grid();
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        pathRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_modsFolderBox, 0);
        pathRow.Children.Add(_modsFolderBox);

        var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
        var bBrowse = MakeGhostButton("Browse Folder...", (_, _) =>
        {
            var dlg = new OpenFolderDialog { Title = "Select Mods / Mod Packs Folder", InitialDirectory = Directory.Exists(_modsConfig.ModsFolder) ? _modsConfig.ModsFolder : _root };
            if (dlg.ShowDialog() == true)
            {
                _modsConfig.ModsFolder = dlg.FolderName;
                _modsFolderBox.Text = dlg.FolderName;
                ModsManager.SaveConfig(_root, _modsConfig);
                RefreshMods();
            }
        });
        var bOpen = MakeGhostButton("Open Folder", (_, _) =>
        {
            Directory.CreateDirectory(_modsConfig.ModsFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", _modsConfig.ModsFolder) { UseShellExecute = true });
        });
        bOpen.Margin = new Thickness(6, 0, 0, 0);
        var bRef = MakeGhostButton("Refresh", (_, _) => RefreshMods());
        bRef.Margin = new Thickness(6, 0, 0, 0);
        btns.Children.Add(bBrowse);
        btns.Children.Add(bOpen);
        btns.Children.Add(bRef);
        Grid.SetColumn(btns, 1);
        pathRow.Children.Add(btns);
        fcStack.Children.Add(pathRow);

        var dropZone = new Border { Background = BgDeep, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10), Margin = new Thickness(0, 8, 0, 0), AllowDrop = true };
        dropZone.Child = new TextBlock { Text = "Drag & drop .zip, .7z, or .rar mod packs, .asi/.dll files, or mod folders here to add them", FontSize = 11.5, Foreground = TextMuted, HorizontalAlignment = HorizontalAlignment.Center };
        dropZone.DragOver += (_, e) => { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
        dropZone.Drop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is string[] dropped)
            {
                Directory.CreateDirectory(_modsConfig.ModsFolder);
                foreach (var src in dropped)
                {
                    try
                    {
                        var name = Path.GetFileName(src);
                        var dst = Path.Combine(_modsConfig.ModsFolder, name);
                        if (File.Exists(src)) File.Copy(src, dst, true);
                        else if (Directory.Exists(src)) CopyDirectory(src, dst);
                    }
                    catch { }
                }
                RefreshMods();
            }
        };
        fcStack.Children.Add(dropZone);
        folderCard.Child = fcStack;
        stack.Children.Add(folderCard);

        var menuCard = MakeCard(new Thickness(12), new Thickness(0, 0, 0, 10));
        var mcStack = new StackPanel();
        mcStack.Children.Add(new TextBlock { Text = "CHEAT / MOD MENU & EDITION INFO", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 4) });
        mcStack.Children.Add(new TextBlock
        {
            Text = "Need Spawn, Teleport, Car Tuning, or more? Install Kerosene + ViceHook (open-source offline trainer) into your mods folder on demand: includes Teleport & Interiors, Vehicle Spawner, Handling Tuner & Vehicle Mods, Wardrobe/Outfits, Wanted Level/Clear Heat, God Mode/Never Hungry, Body Presets, Noclip, KERO Radio, and Weather/Time. Note: Base build 7952987A has no store Deluxe Edition bypass, but Kerosene provides car tuning, spawner, teleport, and outfits offline.",
            FontSize = 11.5,
            Foreground = TextMuted,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 8)
        });
        var installMenuBtn = MakePrimaryButton("Install Cheat / Mod Menu (Kerosene + ViceHook)", async (_, _) =>
        {
            _modsStatusText.Text = "Downloading ViceHook 0.38.0 + Kerosene 0.15.0-alpha from GitHub...";
            try
            {
                var res = await ModsManager.InstallCheatMenuAsync(_modsConfig);
                ModsManager.SaveConfig(_root, _modsConfig);
                RefreshMods();
                _modsStatusText.Text = res;
            }
            catch (Exception ex)
            {
                _modsStatusText.Text = $"Install failed: {ex.Message}";
            }
        });
        mcStack.Children.Add(installMenuBtn);
        menuCard.Child = mcStack;
        stack.Children.Add(menuCard);

        stack.Children.Add(_modsStatusText);
        stack.Children.Add(_modsListHost);
        _viewMods.Content = stack;
    }

    private void RefreshMods()
    {
        _modsListHost.Children.Clear();
        var mods = ModsManager.ScanFolder(_modsConfig);
        if (mods.Count == 0)
        {
            _modsStatusText.Text = "No mods or .zip packs found in the selected folder.";
            return;
        }
        int enabled = mods.Count(m => m.Enabled);
        int incompat = mods.Count(m => !m.Compatible);
        _modsStatusText.Text = $"Found {mods.Count} item(s) · {enabled} enabled · {incompat} incompatible";

        foreach (var mod in mods)
        {
            var card = MakeCard(new Thickness(10), new Thickness(0, 0, 0, 8));
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var cb = new CheckBox
            {
                IsChecked = mod.Enabled,
                IsEnabled = mod.Compatible,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            cb.Checked += (_, _) => { _modsConfig.EnabledMap[mod.Id] = true; ModsManager.SaveConfig(_root, _modsConfig); RefreshMods(); };
            cb.Unchecked += (_, _) => { _modsConfig.EnabledMap[mod.Id] = false; ModsManager.SaveConfig(_root, _modsConfig); RefreshMods(); };
            Grid.SetColumn(cb, 0);
            grid.Children.Add(cb);

            var info = new StackPanel();
            info.Children.Add(new TextBlock { Text = $"{mod.Name}  [{mod.Kind}]", FontSize = 13, FontWeight = FontWeights.SemiBold, Foreground = mod.Compatible ? TextMain : Brush("#B91C1C") });
            info.Children.Add(new TextBlock { Text = mod.StatusText, FontSize = 11.5, Foreground = mod.Compatible ? TextMuted : Brush("#DC2626"), Margin = new Thickness(0, 2, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(info, 1);
            grid.Children.Add(info);

            var badge = new Border
            {
                Background = mod.Compatible ? (mod.Enabled ? Brush("#DCFCE7") : BgDeep) : Brush("#FEE2E2"),
                BorderBrush = mod.Compatible ? BorderGreen : Brush("#EF4444"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(8, 3, 8, 3),
                VerticalAlignment = VerticalAlignment.Center
            };
            badge.Child = new TextBlock
            {
                Text = !mod.Compatible ? "INCOMPATIBLE" : (mod.Enabled ? "ENABLED" : "DISABLED"),
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                Foreground = !mod.Compatible ? Brush("#B91C1C") : (mod.Enabled ? Brush("#15803D") : TextMuted)
            };
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);

            card.Child = grid;
            _modsListHost.Children.Add(card);
        }
    }

    private void BuildHelp()
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 4, 0) };
        panel.Children.Add(new TextBlock { Text = "Help & Controls", FontSize = 20, FontWeight = FontWeights.Bold, Foreground = TextMain, Margin = new Thickness(0, 0, 0, 12) });
        var c = MakeCard(new Thickness(16), new Thickness(0));
        c.Child = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = TextMain,
            FontSize = 13,
            LineHeight = 22,
            Text =
                "1. Pick a build on Home: Vodka Continued (1.1.2, Main), VIctory Suspect (v2.4.0), or larp-more-better (v0.8.1).\n" +
                "2. Select your GTA VI folder containing game_scarlett_master.exe (Browse... or Auto-Find).\n" +
                "3. Open Settings to configure all F10 DLSS / FSR / Frame Gen / Quality options, click Optimized for your PC, or check live PortWatch & BuildWatch rankings.\n" +
                "4. Play different builds and open Compare to view per-build FPS averages, min/max, and graphs.\n" +
                "5. If the game cannot save, click Fix Saves (Home) or Fix (Saves) to repair save container hashes.\n" +
                "6. Drag & drop any save .zip onto the Saves tab to install it automatically.\n\n" +
                "In-game hotkeys:\n" +
                "• Vodka / SecretWars: F9 = Performance Panel · F10 = Settings Menu"
        };
        panel.Children.Add(c);
        _viewHelp.Content = panel;
    }

    private void RebuildDynamicSettingsCards()
    {
        _dynamicSettingsHost.Children.Clear();
        _optionCombos.Clear();
        var settingsPath = Path.Combine(_root, "data", "7952987A", "settings.ini");
        var defs = OptionsCatalog.GetDynamicSettings(settingsPath);

        foreach (var grp in defs.GroupBy(s => s.Group))
        {
            var card = MakeCard(new Thickness(14), new Thickness(0, 0, 0, 10));
            var cs = new StackPanel();
            cs.Children.Add(new TextBlock { Text = grp.Key, FontWeight = FontWeights.SemiBold, Foreground = AccentGreen, Margin = new Thickness(0, 0, 0, 8) });
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var items = grp.ToList();
            int rows = (items.Count + 2) / 3;
            for (int r = 0; r < rows; r++) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            for (int i = 0; i < items.Count; i++)
            {
                var def = items[i];
                var cb = new ComboBox();
                StyleCombo(cb, def.Choices, 0);
                cb.SelectionChanged += (_, _) =>
                {
                    if (_loading) return;
                    if (def.Key == "frame_rate") SelectCombo(_fpsBox, SelectedText(cb));
                    if (def.Key == "stream_budget") SelectCombo(_budgetBox, SelectedText(cb));
                    if (def.Key == "upscaler") SelectCombo(_upscalerQuickBox, SelectedText(cb));
                    SaveConfig();
                };
                _optionCombos[def.Key] = cb;

                var cell = Labeled(def.Label, cb, i % 3, new Thickness(4, 0, 4, 8));
                Grid.SetRow(cell, i / 3);
                grid.Children.Add(cell);
            }
            cs.Children.Add(grid);
            card.Child = cs;
            _dynamicSettingsHost.Children.Add(card);
        }
    }

    private void RebuildAndReloadSettings()
    {
        RebuildDynamicSettingsCards();
        LoadConfig();
    }

    private void SetSelectedBuild(int idx)
    {
        if (idx < 0 || idx >= BuildNames.Length) idx = 0;
        _selectedBuildIndex = idx;
        if (_runtimeBox.SelectedIndex != idx) _runtimeBox.SelectedIndex = idx;
        _playBtn.Content = $"PLAY · {BuildNames[idx]}";

        for (int i = 0; i < _buildCardBtns.Length; i++)
        {
            var b = _buildCardBtns[i];
            if (b == null) continue;
            bool sel = i == idx;
            b.Background = sel ? Brush("#FFF5D6") : BgInputDark;
            b.BorderBrush = sel ? AccentLight : BorderGreen;
        }
        UpdateSubtitle();
        if (!_loading && IsLoaded) SaveConfig();
    }

    private void SyncQuickToOption(string key, ComboBox quickBox)
    {
        if (_loading) return;
        if (_optionCombos.TryGetValue(key, out var target))
        {
            _loading = true;
            SelectCombo(target, SelectedText(quickBox));
            _loading = false;
        }
        SaveConfig();
    }

    private void ApplyDefaultPreset()
    {
        foreach (var kv in _optionCombos) SelectCombo(kv.Value, "default");
        ApplyOptionsDict(OptionsCatalog.GetDefaultOptions());
        _presetStatus.Text = "Applied unmodified Game Default settings.";
    }

    private void ApplyQualityPreset(string tier, string label)
    {
        foreach (var kv in _optionCombos) SelectCombo(kv.Value, "default");
        ApplyOptionsDict(OptionsCatalog.GetQualityPreset(tier));
        _presetStatus.Text = $"Applied {label} preset.";
    }

    private void ApplyOptimizedPreset()
    {
        foreach (var kv in _optionCombos) SelectCombo(kv.Value, "default");
        ApplyOptionsDict(OptionsCatalog.GetOptimizedOptions(_specs));
        _presetStatus.Text = $"Applied Optimized settings for {_specs.GpuName} ({_specs.VramGb:F1} GB VRAM, {_specs.RamGb:F0} GB RAM) while keeping default visual quality.";
    }

    private void ApplyOptionsDict(Dictionary<string, string> opts)
    {
        _loading = true;
        try
        {
            foreach (var kv in opts)
            {
                if (_optionCombos.TryGetValue(kv.Key, out var cb))
                    SelectCombo(cb, kv.Value);
            }
            if (opts.TryGetValue("frame_rate", out var fr)) SelectCombo(_fpsBox, fr);
            if (opts.TryGetValue("stream_budget", out var sb)) SelectCombo(_budgetBox, sb);
            if (opts.TryGetValue("upscaler", out var up)) SelectCombo(_upscalerQuickBox, up);
        }
        finally { _loading = false; }
        SaveConfig();
        UpdateSubtitle();
    }

    private string SavesSlotDir() => Path.Combine(_root, "data", "7952987A", "saves");
    private string SavesVodkaSlotDir() => Path.Combine(_root, "data", "7952987A", "saves", "0009000000000001", "00000000-0000-0000-0000-00007952987a");

    private static string ComputeContainerFolderName(string containerName)
    {
        const ulong offset = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        ulong h = offset;
        var utf8 = Encoding.UTF8.GetBytes(containerName);
        var readable = new StringBuilder();
        foreach (byte b in utf8)
        {
            h ^= b;
            h *= prime;
            bool safe = (b >= 'A' && b <= 'Z') || (b >= 'a' && b <= 'z') || (b >= '0' && b <= '9') || b == '-' || b == '_';
            if (safe) readable.Append((char)b);
            else readable.Append($"%{b:X2}");
        }
        var prefix = readable.ToString();
        if (prefix.Length > 100) prefix = prefix[..100];
        return $"{prefix}~{h:x16}";
    }

    private static string? ReadManifestContainerName(string manifestPath)
    {
        try
        {
            var bytes = File.ReadAllBytes(manifestPath);
            if (bytes.Length >= 4)
            {
                int len = BitConverter.ToInt32(bytes, 0);
                if (len > 0 && len <= 256 && 4 + len <= bytes.Length)
                    return Encoding.UTF8.GetString(bytes, 4, len).Trim();
            }
        }
        catch { }
        return null;
    }

    private void BackupSaves(string slotDir, string tag, bool notify = false)
    {
        if (!Directory.Exists(slotDir)) return;
        var parent = Directory.GetParent(slotDir)!.FullName;
        var dst = Path.Combine(parent, $"saves-{tag}-{DateTime.Now:yyyyMMdd-HHmmss}");
        CopyDirectory(slotDir, dst);

        // Keep only the 2 newest backup folders so backups never pile up
        try
        {
            var oldBaks = Directory.GetDirectories(parent, "saves-*")
                .Select(d => new DirectoryInfo(d))
                .OrderByDescending(d => d.LastWriteTimeUtc)
                .Skip(2)
                .ToList();
            foreach (var old in oldBaks)
                old.Delete(true);
        }
        catch { }

        if (notify)
            MessageBox.Show($"Saves backed up to:\n{dst}", "SecretWars Backup", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private static void CopyDirectory(string src, string dst)
    {
        Directory.CreateDirectory(dst);
        foreach (var file in Directory.GetFiles(src))
            File.Copy(file, Path.Combine(dst, Path.GetFileName(file)), true);
        foreach (var dir in Directory.GetDirectories(src))
            CopyDirectory(dir, Path.Combine(dst, Path.GetFileName(dir)));
    }

    private void FixSaves() => RepairSavesInternal(silent: false);

    private void RepairSavesInternal(bool silent)
    {
        var slotDir = SavesSlotDir();
        var vodkaDir = SavesVodkaSlotDir();
        Directory.CreateDirectory(slotDir);
        Directory.CreateDirectory(vodkaDir);
        try
        {
            foreach (var f in Directory.GetFiles(slotDir, "*", SearchOption.AllDirectories))
            {
                var attr = File.GetAttributes(f);
                if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(f, attr & ~FileAttributes.ReadOnly);
            }
        }
        catch { }
        if (!silent) BackupSaves(slotDir, "before-fix");

        var actions = new List<string>();
        foreach (var targetRoot in new[] { slotDir, vodkaDir })
        {
            foreach (var dir in Directory.GetDirectories(targetRoot))
            {
                var name = Path.GetFileName(dir);
                if (name.EndsWith(".new", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".gone", StringComparison.OrdinalIgnoreCase))
                {
                    Directory.Delete(dir, true);
                    actions.Add($"Removed stale temp folder: {name}");
                }
            }

            foreach (var containerDir in Directory.GetDirectories(targetRoot))
            {
                var fn = Path.GetFileName(containerDir);
                if (fn == "0009000000000001") continue;

                foreach (var sub in Directory.GetDirectories(containerDir))
                {
                    var sn = Path.GetFileName(sub);
                    if (sn.EndsWith(".new", StringComparison.OrdinalIgnoreCase)
                        || sn.EndsWith(".gone", StringComparison.OrdinalIgnoreCase)
                        || Regex.IsMatch(sn, @"^[0-9a-f]{8}-[0-9a-f]{4}-", RegexOptions.IgnoreCase))
                    {
                        Directory.Delete(sub, true);
                        actions.Add($"Removed stale/nested folder: {fn}\\{sn}");
                        continue;
                    }
                    if (Regex.IsMatch(sn, @"^v\d+$", RegexOptions.IgnoreCase))
                    {
                        var mfCheck = Path.Combine(sub, "manifest");
                        if (!File.Exists(mfCheck) || new FileInfo(mfCheck).Length == 0)
                        {
                            Directory.Delete(sub, true);
                            actions.Add($"Removed incomplete version folder: {fn}\\{sn}");
                        }
                    }
                }

                var manifest = Directory.GetDirectories(containerDir)
                    .Select(d => Path.Combine(d, "manifest"))
                    .Where(File.Exists)
                    .OrderByDescending(f => f)
                    .FirstOrDefault();
                if (manifest == null) continue;

                var cname = ReadManifestContainerName(manifest);
                if (string.IsNullOrWhiteSpace(cname)) continue;

                var expectedFolder = ComputeContainerFolderName(cname);
                if (!string.Equals(fn, expectedFolder, StringComparison.OrdinalIgnoreCase))
                {
                    var target = Path.Combine(targetRoot, expectedFolder);
                    if (Directory.Exists(target)) Directory.Delete(target, true);
                    Directory.Move(containerDir, target);
                    actions.Add($"Fixed container hash: {fn} -> {expectedFolder}");
                }
            }
        }

        // Sync newest container version between SecretWars root and Vodka XUID/SCID folder
        var allNames = Directory.GetDirectories(slotDir).Select(Path.GetFileName)
            .Concat(Directory.GetDirectories(vodkaDir).Select(Path.GetFileName))
            .Where(n => !string.IsNullOrEmpty(n) && n!.Contains('~'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var name in allNames)
        {
            var a = Path.Combine(slotDir, name!);
            var b = Path.Combine(vodkaDir, name!);
            bool hasA = Directory.Exists(a) && Directory.GetDirectories(a, "v*").Length > 0;
            bool hasB = Directory.Exists(b) && Directory.GetDirectories(b, "v*").Length > 0;
            if (hasA && !hasB)
            {
                CopyDirectory(a, b);
                actions.Add($"Synced save to Vodka: {name}");
            }
            else if (hasB && !hasA)
            {
                CopyDirectory(b, a);
                actions.Add($"Synced save to SecretWars: {name}");
            }
            else if (hasA && hasB)
            {
                var ta = Directory.GetDirectories(a, "v*").Max(d => new DirectoryInfo(d).LastWriteTimeUtc);
                var tb = Directory.GetDirectories(b, "v*").Max(d => new DirectoryInfo(d).LastWriteTimeUtc);
                if (tb > ta.AddSeconds(2))
                {
                    Directory.Delete(a, true);
                    CopyDirectory(b, a);
                }
                else if (ta > tb.AddSeconds(2))
                {
                    Directory.Delete(b, true);
                    CopyDirectory(a, b);
                }
            }
        }

        if (!silent)
        {
            RefreshSaves();
            var summary = actions.Count > 0 ? string.Join("\n• ", actions) : "All save containers already look healthy (backup created).";
            MessageBox.Show($"Save check complete:\n\n• {summary}", "SecretWars Save Fix", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void ImportSaveZip(string zipPath)
    {
        var slotDir = SavesSlotDir();
        var vodkaDir = SavesVodkaSlotDir();
        Directory.CreateDirectory(slotDir);
        Directory.CreateDirectory(vodkaDir);
        BackupSaves(slotDir, "before-import");

        var tmp = Path.Combine(Path.GetTempPath(), "secretwars-save-import-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            ZipFile.ExtractToDirectory(zipPath, tmp, overwriteFiles: true);
            var manifests = Directory.GetFiles(tmp, "manifest", SearchOption.AllDirectories);
            if (manifests.Length == 0)
            {
                MessageBox.Show("No valid save manifest files were found inside that .zip.", "Save Import", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int imported = 0;
            foreach (var mf in manifests)
            {
                var cname = ReadManifestContainerName(mf);
                if (string.IsNullOrWhiteSpace(cname)) continue;

                var verDir = Path.GetDirectoryName(mf)!;
                var verName = Path.GetFileName(verDir);
                if (!Regex.IsMatch(verName, @"^v[1-9][0-9]*$")) verName = "v1";

                var folder = ComputeContainerFolderName(cname);
                foreach (var targetRoot in new[] { slotDir, vodkaDir })
                {
                    var destContainer = Path.Combine(targetRoot, folder);
                    if (Directory.Exists(destContainer)) Directory.Delete(destContainer, true);
                    CopyDirectory(verDir, Path.Combine(destContainer, verName));
                }
                imported++;
            }

            RefreshSaves();
            MessageBox.Show($"Imported {imported} save container(s) to Doomsday/LARP and Vodka from:\n{Path.GetFileName(zipPath)}\n\n(Previous saves were backed up in data\\7952987A\\.)", "Save Import Complete", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to import save .zip:\n{ex.Message}", "Save Import Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            try { if (Directory.Exists(tmp)) Directory.Delete(tmp, true); } catch { }
        }
    }

    private void BrowseGameDir()
    {
        var dlg = new OpenFileDialog { Title = "Select game_scarlett_master.exe", Filter = "game_scarlett_master.exe|game_scarlett_master.exe|All files|*.*" };
        if (dlg.ShowDialog() == true)
        {
            _gameDirBox.Text = Path.GetDirectoryName(dlg.FileName) ?? _gameDirBox.Text;
            SaveConfig();
        }
    }

    private void AutoFindGameDir(bool notifyIfMissing)
    {
        var candidates = new[]
        {
            _root,
            Directory.GetParent(_root)?.FullName ?? "",
            @"C:\GTA6", @"D:\GTA6", @"E:\GTA6", @"F:\GTA6",
            @"C:\Games\GTA6", @"D:\Games\GTA6", @"E:\Games\GTA6", @"F:\Games\GTA6",
            @"C:\Games\GTA VI", @"D:\Games\GTA VI", @"E:\Games\GTA VI", @"F:\Games\GTA VI"
        };
        foreach (var dir in candidates.Where(d => !string.IsNullOrWhiteSpace(d)))
        {
            if (File.Exists(Path.Combine(dir, "game_scarlett_master.exe")))
            {
                _gameDirBox.Text = dir;
                SaveConfig();
                return;
            }
        }
        if (notifyIfMissing)
            MessageBox.Show("Could not auto-find game_scarlett_master.exe. Please click Browse... and select it.", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void ShowTab(string tab)
    {
        _viewHome.Visibility = tab == "Home" ? Visibility.Visible : Visibility.Collapsed;
        _viewCompare.Visibility = tab == "Compare" ? Visibility.Visible : Visibility.Collapsed;
        _viewSettings.Visibility = tab == "Settings" ? Visibility.Visible : Visibility.Collapsed;
        _viewLogs.Visibility = tab == "Logs" ? Visibility.Visible : Visibility.Collapsed;
        _viewSaves.Visibility = tab == "Saves" ? Visibility.Visible : Visibility.Collapsed;
        _viewMods.Visibility = tab == "Mods" ? Visibility.Visible : Visibility.Collapsed;
        _viewHelp.Visibility = tab == "Help" ? Visibility.Visible : Visibility.Collapsed;

        foreach (var b in _navBtns)
        {
            bool active = string.Equals(b.Content as string, tab, StringComparison.Ordinal);
            b.Background = active ? Brush("#F3E7C3") : Brushes.Transparent;
            b.Foreground = active ? AccentLight : TextMuted;
        }
        if (tab == "Saves") RefreshSaves();
        if (tab == "Mods") RefreshMods();
        if (tab == "Compare") RefreshCompareView();
        if (tab == "Settings") RebuildAndReloadSettings();
    }

    private void LoadConfig()
    {
        _loading = true;
        try
        {
            var gameDirFile = Path.Combine(_root, "game-dir.txt");
            var saved = File.Exists(gameDirFile) ? (File.ReadLines(gameDirFile).FirstOrDefault()?.Trim() ?? "") : "";
            if (!string.IsNullOrEmpty(saved) && File.Exists(Path.Combine(saved, "game_scarlett_master.exe")))
                _gameDirBox.Text = saved;
            else
            {
                AutoFindGameDir(notifyIfMissing: false);
                if (string.IsNullOrWhiteSpace(_gameDirBox.Text)) _gameDirBox.Text = saved;
            }

            var buildFile = Path.Combine(_root, "selected-build.txt");
            int bIdx = 0;
            if (File.Exists(buildFile) && int.TryParse(File.ReadAllText(buildFile).Trim(), out int parsedIdx))
                bIdx = Math.Clamp(parsedIdx, 0, BuildNames.Length - 1);
            SetSelectedBuild(bIdx);

            var settingsPath = Path.Combine(_root, "data", "7952987A", "settings.ini");
            var settingsDict = OptionsCatalog.ReadIni(settingsPath);
            var optionsDict = OptionsCatalog.ReadIni(Path.Combine(_root, "options.ini"));
            var defaults = OptionsCatalog.GetDefaultOptions();
            foreach (var kv in _optionCombos)
            {
                var key = kv.Key;
                var cb = kv.Value;
                string val;
                if (settingsDict.TryGetValue(key, out var sv))
                    val = sv;
                else if (optionsDict.TryGetValue(key, out var ov))
                    val = ov;
                else if (defaults.TryGetValue(key, out var dv))
                    val = dv;
                else
                    val = "default";
                SelectCombo(cb, val);
            }
            if (optionsDict.TryGetValue("frame_rate", out var fr)) SelectCombo(_fpsBox, fr);
            if (optionsDict.TryGetValue("stream_budget", out var sb)) SelectCombo(_budgetBox, sb);
            if (settingsDict.TryGetValue("upscaler", out var up) && !string.Equals(up, "default", StringComparison.OrdinalIgnoreCase))
                SelectCombo(_upscalerQuickBox, up);

            var envFile = Path.Combine(_root, "extra-env.txt");
            if (File.Exists(envFile)) _extraEnvBox.Text = File.ReadAllText(envFile);
        }
        finally { _loading = false; }
        UpdateSubtitle();
    }

    private void SaveConfig()
    {
        var gameDir = _gameDirBox.Text.Trim();
        if (!string.IsNullOrEmpty(gameDir))
            File.WriteAllText(Path.Combine(_root, "game-dir.txt"), gameDir);

        File.WriteAllText(Path.Combine(_root, "selected-build.txt"), _selectedBuildIndex.ToString());

        var settingsIni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _optionCombos)
        {
            if (kv.Key == "stream_budget") continue;
            var val = SelectedText(kv.Value);
            if (!string.IsNullOrWhiteSpace(val))
                settingsIni[kv.Key] = val;
        }
        settingsIni["upscaler"] = SelectedText(_upscalerQuickBox);
        OptionsCatalog.WriteSettingsIni(Path.Combine(_root, "data", "7952987A", "settings.ini"), settingsIni);

        var optIni = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["frame_rate"] = SelectedText(_fpsBox)
        };
        var budget = SelectedText(_budgetBox);
        if (!string.Equals(budget, "default", StringComparison.OrdinalIgnoreCase))
            optIni["stream_budget"] = budget;
        OptionsCatalog.WriteIni(Path.Combine(_root, "options.ini"), optIni);

        File.WriteAllText(Path.Combine(_root, "extra-env.txt"), _extraEnvBox.Text.Trim());
    }

    private void RefreshBuildCards()
    {
        for (int i = 0; i < BuildNames.Length; i++)
        {
            if (_buildTitleBlocks[i] != null) _buildTitleBlocks[i].Text = BuildNames[i];
            if (i < _runtimeBox.Items.Count && _runtimeBox.Items[i] is ComboBoxItem cbi)
                cbi.Content = BuildNames[i];
        }
        _playBtn.Content = $"PLAY · {BuildNames[_selectedBuildIndex]}";
        UpdateSubtitle();
    }

    private async System.Threading.Tasks.Task SilentCheckUpdatesAsync()
    {
        var (hasUpdate, msg) = await BuildUpdater.CheckOnlyAsync(_root);
        Dispatcher.Invoke(() =>
        {
            if (hasUpdate)
            {
                _updQuickBtn.Content = string.IsNullOrWhiteSpace(msg) ? "Update Available" : msg;
                _updQuickBtn.Visibility = Visibility.Visible;
            }
            else
            {
                _updQuickBtn.Visibility = Visibility.Collapsed;
            }
        });
    }

    private async System.Threading.Tasks.Task CheckAndUpdateBuildsAsync()
    {
        if (_gameProc != null && !_gameProc.HasExited)
        {
            MessageBox.Show("Please close the running game before updating builds.", "SecretWars Updater", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _statusText.Text = "Checking for latest Vodka & SecretWars updates...";
        var result = await BuildUpdater.CheckAndUpdateAsync(_root, _bin, msg => Dispatcher.Invoke(() => _statusText.Text = msg));
        var ver = BuildUpdater.LoadVersions(_root);
        BuildNames[0] = $"Vodka Continued ({ver.VodkaContinuedVersion.Replace("vodka-continued-", "")})";
        BuildNames[1] = $"VIctory Suspect ({ver.SuspectVersion})";
        BuildNames[2] = $"larp-more-better ({ver.LmbVersion})";
        RepairRuntimeFiles(silent: true);
        RefreshBuildCards();
        SetSelectedBuild(_selectedBuildIndex);
        RebuildAndReloadSettings();
        _updQuickBtn.Visibility = Visibility.Collapsed;
        _statusText.Text = "Data, cache & saves stored locally in this launcher folder";
        MessageBox.Show($"Update check complete:\n\n• {result}", "SecretWars Updater", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void PrecompileSelected()
    {
        if (_gameProc != null && !_gameProc.HasExited)
        {
            MessageBox.Show("Close the running game before pre-compiling shaders.", "Secret Wars Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var gameDir = _gameDirBox.Text.Trim();
        if (!File.Exists(Path.Combine(gameDir, "game_scarlett_master.exe")))
        {
            MessageBox.Show("Select your GTA VI folder first.", "Secret Wars Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        (string exeRel, string cacheSub) = _selectedBuildIndex switch
        {
            0 => (Path.Combine("vodka-continued", "vodka-continued.exe"), "vodka-continued"),
            1 => (Path.Combine("suspect", "victory-suspect.exe"), "suspect"),
            _ => (Path.Combine("lmb", "larp.exe"), "larp-more-better")
        };
        var hostExe = Path.Combine(_bin, exeRel);
        if (!File.Exists(hostExe)) return;

        var cacheDir = Path.Combine(_root, "cache", cacheSub);
        Directory.CreateDirectory(cacheDir);
        string consoleArg = _consoleBox.SelectedIndex == 0 ? " --console series-s" : "";
        string prepCmd = _selectedBuildIndex == 1 ? $"precompile" : $"prepare-shaders --pipelines{consoleArg} \"{gameDir}\"";
        var psi = new ProcessStartInfo
        {
            FileName = hostExe,
            Arguments = prepCmd,
            WorkingDirectory = Path.GetDirectoryName(hostExe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["PATH"] = _bin + ";" + (Environment.GetEnvironmentVariable("PATH") ?? "");
        string prefix = _selectedBuildIndex == 1 ? "SUSPECT" : "LARP";
        psi.Environment[$"{prefix}_GAME_DIR"] = gameDir;
        psi.Environment[$"{prefix}_CACHE_DIR"] = cacheDir;
        psi.Environment[$"{prefix}_DATA_DIR"] = Path.Combine(_root, "data");
        psi.Environment[$"{prefix}_DLSS_PATH"] = Path.Combine(_bin, "dlss");
        psi.Environment[$"{prefix}_FSR_PATH"] = Path.Combine(_bin, "fsr");
        var buildDir = Path.GetDirectoryName(hostExe)!;
        var slDir = Directory.Exists(Path.Combine(buildDir, "streamline")) ? Path.Combine(buildDir, "streamline") : Path.Combine(_bin, "vodka-continued", "streamline");
        if (File.Exists(Path.Combine(slDir, "sl.interposer.dll")))
            psi.Environment["LARP_STREAMLINE_DIR"] = slDir;
        var mfgDll = Path.Combine(_bin, "vodka-continued", "mfg", "MFGUnlocker.dll");
        if (File.Exists(mfgDll))
            psi.Environment["LARP_MFG_UNLOCKER"] = mfgDll;
        _activeSessionBuild = $"{BuildNames[_selectedBuildIndex]} (Pre-Compile)";
        StartLoggedProcess(psi);
        ShowTab("Logs");
    }

    private void RepairRuntimeFiles(bool silent)
    {
        var actions = new List<string>();
        var buildDirs = new[]
        {
            Path.Combine(_bin, "vodka-continued"),
            Path.Combine(_bin, "suspect"),
            Path.Combine(_bin, "lmb")
        };

        // 1. Ensure common D3D12 Agility SDK exists in bin\D3D12 and in every build folder
        var commonD3d = Path.Combine(_bin, "D3D12");
        if (!File.Exists(Path.Combine(commonD3d, "D3D12Core.dll")))
        {
            var donor = buildDirs.Select(d => Path.Combine(d, "D3D12")).FirstOrDefault(d => File.Exists(Path.Combine(d, "D3D12Core.dll")));
            if (donor != null)
            {
                CopyDirectory(donor, commonD3d);
                actions.Add("Restored common bin\\D3D12\\D3D12Core.dll");
            }
        }
        foreach (var bd in buildDirs)
        {
            if (!Directory.Exists(bd)) continue;
            var targetD3d = Path.Combine(bd, "D3D12");
            if (!File.Exists(Path.Combine(targetD3d, "D3D12Core.dll")) && File.Exists(Path.Combine(commonD3d, "D3D12Core.dll")))
            {
                CopyDirectory(commonD3d, targetD3d);
                actions.Add($"Restored D3D12Core.dll in {Path.GetFileName(bd)}\\D3D12");
            }
        }

        // 2. Ensure SDL3.dll + VC runtimes exist in bin\ and next to every build executable
        foreach (var rt in new[] { "SDL3.dll", "msvcp140.dll", "vcruntime140.dll", "vcruntime140_1.dll" })
        {
            var commonFile = Path.Combine(_bin, rt);
            if (!File.Exists(commonFile))
            {
                var donor = buildDirs.Select(d => Path.Combine(d, rt)).FirstOrDefault(File.Exists);
                if (donor != null) File.Copy(donor, commonFile, true);
            }
            if (File.Exists(commonFile))
            {
                foreach (var bd in buildDirs)
                {
                    if (!Directory.Exists(bd)) continue;
                    var dst = Path.Combine(bd, rt);
                    if (!File.Exists(dst))
                    {
                        File.Copy(commonFile, dst, true);
                        actions.Add($"Restored {rt} in {Path.GetFileName(bd)}\\");
                    }
                }
            }
        }

        // 3.5. Ensure common XeSS / XeMFG DLLs (libxess.dll, libxess_fg.dll, libxell.dll) exist in bin\xess, build\xess, and mfg\RTXMFG-XeSS
        var commonXess = Path.Combine(_bin, "xess");
        var xessFiles = new[] { "libxess.dll", "libxess_fg.dll", "libxell.dll" };
        if (xessFiles.Any(f => !File.Exists(Path.Combine(commonXess, f))))
        {
            var donorXess = buildDirs.Select(d => Path.Combine(d, "xess"))
                .FirstOrDefault(d => xessFiles.All(f => File.Exists(Path.Combine(d, f))));
            if (donorXess != null)
            {
                Directory.CreateDirectory(commonXess);
                foreach (var f in xessFiles)
                    File.Copy(Path.Combine(donorXess, f), Path.Combine(commonXess, f), true);
                actions.Add("Restored common bin\\xess\\ (XeSS + XeMFG DLLs)");
            }
        }
        if (xessFiles.All(f => File.Exists(Path.Combine(commonXess, f))))
        {
            foreach (var bd in buildDirs)
            {
                if (!Directory.Exists(bd)) continue;
                var targetXess = Path.Combine(bd, "xess");
                bool copiedXess = false;
                foreach (var f in xessFiles)
                {
                    var dst = Path.Combine(targetXess, f);
                    if (!File.Exists(dst))
                    {
                        Directory.CreateDirectory(targetXess);
                        File.Copy(Path.Combine(commonXess, f), dst, true);
                        copiedXess = true;
                    }
                }
                if (copiedXess) actions.Add($"Restored XeSS/XeMFG DLLs in {Path.GetFileName(bd)}\\xess");

                var mfgDir = Path.Combine(bd, "mfg");
                if (Directory.Exists(mfgDir) || File.Exists(Path.Combine(_bin, "vodka-continued", "mfg", "MFGUnlocker.dll")))
                {
                    var xeMfgDir = Path.Combine(mfgDir, "RTXMFG-XeSS");
                    bool copiedMfg = false;
                    foreach (var f in new[] { "libxess_fg.dll", "libxell.dll" })
                    {
                        var dst = Path.Combine(xeMfgDir, f);
                        if (!File.Exists(dst))
                        {
                            Directory.CreateDirectory(xeMfgDir);
                            File.Copy(Path.Combine(commonXess, f), dst, true);
                            copiedMfg = true;
                        }
                    }
                    if (copiedMfg) actions.Add($"Restored XeMFG DLLs in {Path.GetFileName(bd)}\\mfg\\RTXMFG-XeSS");
                }
            }
        }

        // 4. Ensure common DirectX DLLs (d3dcompiler_43, d3dcompiler_47, d3dx9_43, xinput1_3) exist in bin\
        var sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var missingSys = new List<string>();
        foreach (var dx in new[] { "d3dcompiler_43.dll", "d3dcompiler_47.dll", "d3dx9_43.dll", "xinput1_3.dll" })
        {
            var dst = Path.Combine(_bin, dx);
            if (!File.Exists(dst))
            {
                var sysFile = Path.Combine(sys32, dx);
                if (File.Exists(sysFile))
                {
                    File.Copy(sysFile, dst, true);
                    actions.Add($"Copied common {dx} into bin\\");
                }
                else
                {
                    missingSys.Add(dx);
                }
            }
        }

        if (!silent)
        {
            string logHint = "";
            if (File.Exists(_logPath))
            {
                try
                {
                    var txt = File.ReadAllText(_logPath);
                    if (txt.Contains("0x887E0003", StringComparison.OrdinalIgnoreCase))
                        logHint += "\n• Detected D3D12 SDK error (0x887E0003) in last play.log — D3D12Core.dll verified.";
                    if (txt.Contains("SDL3.dll", StringComparison.OrdinalIgnoreCase) && txt.Contains("os error 126", StringComparison.OrdinalIgnoreCase))
                        logHint += "\n• Detected missing SDL3.dll in last play.log — SDL3.dll verified.";
                }
                catch { }
            }
            if (missingSys.Count > 0)
                logHint += $"\n• Missing on Windows ({string.Join(", ", missingSys)}): install DirectX End-User Runtime (June 2010).";

            var vodkaExe = Path.Combine(_bin, "vodka-continued", "vodka-continued.exe");
            if (File.Exists(vodkaExe))
            {
                try
                {
                    using var nv = Process.Start(new ProcessStartInfo
                    {
                        FileName = vodkaExe,
                        Arguments = "nvprofile",
                        UseShellExecute = false,
                        CreateNoWindow = true
                    });
                    nv?.WaitForExit(5000);
                    if (nv?.ExitCode == 2)
                    {
                        var r = MessageBox.Show("NVIDIA shader heap profile needs Administrator rights once to reduce shader hitches.\n\nApply it now?", "SecretWars Fix Launch", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (r == MessageBoxResult.Yes)
                        {
                            using var elev = Process.Start(new ProcessStartInfo
                            {
                                FileName = vodkaExe,
                                Arguments = "nvprofile",
                                UseShellExecute = true,
                                Verb = "runas"
                            });
                            elev?.WaitForExit(10000);
                            if (elev?.ExitCode == 0) actions.Add("Configured NVIDIA shader heap profile (nvprofile)");
                        }
                    }
                    else if (nv?.ExitCode == 0)
                    {
                        actions.Add("Verified NVIDIA shader heap profile (nvprofile)");
                    }
                }
                catch { }
            }

            var msg = actions.Count > 0 ? string.Join("\n• ", actions) : "All D3D12, SDL3, VC++, and DirectX runtime files are present and healthy.";
            MessageBox.Show($"Launch & Runtime Check:\n\n• {msg}{logHint}", "SecretWars Fix Launch", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void LaunchSelected()
    {
        RepairRuntimeFiles(silent: true);
        RepairSavesInternal(silent: true);
        int idx = _selectedBuildIndex;
        _activeSessionBuild = BuildNames[idx];
        _activeSessionStartUtc = DateTime.UtcNow;

        if (idx == 0) LaunchLarp(Path.Combine("vodka-continued", "vodka-continued.exe"), "vodka-continued");
        else if (idx == 1) LaunchLarp(Path.Combine("suspect", "victory-suspect.exe"), "suspect");
        else LaunchLarp(Path.Combine("lmb", "larp.exe"), "larp-more-better");
    }

    private void LaunchVictory(string hostExe, bool isFoxhound)
    {
        if (_gameProc != null && !_gameProc.HasExited) return;
        SaveConfig();

        var gameDir = _gameDirBox.Text.Trim();
        var titleExe = Path.Combine(gameDir, "game_scarlett_master.exe");
        if (!File.Exists(titleExe))
        {
            MessageBox.Show("game_scarlett_master.exe not found. Please click Browse... on Home to select your GTA VI folder.", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        if (!File.Exists(hostExe))
        {
            MessageBox.Show($"Runtime not found:\n{hostExe}", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        Directory.CreateDirectory(Path.Combine(_root, "data"));
        Directory.CreateDirectory(Path.Combine(_root, "cache"));
        Directory.CreateDirectory(Path.Combine(_root, "logs"));

        var seriesS = _consoleBox.SelectedIndex == 0;
        var fps = SelectedText(_fpsBox);
        var dlssMode = _optionCombos.TryGetValue("upscaler_mode", out var um) ? SelectedText(um) : "performance";
        var fg = _optionCombos.TryGetValue("frame_generation", out var fgc) ? SelectedText(fgc).Replace("x", "") : "2";
        if (fg == "off") fg = "1";

        var args = $"play \"{titleExe}\"";
        if (seriesS) args += " --series-s";
        if (!isFoxhound) args += $" --dlss {dlssMode} --fg {fg}";

        var psi = new ProcessStartInfo
        {
            FileName = hostExe,
            Arguments = args,
            WorkingDirectory = Path.GetDirectoryName(hostExe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        psi.Environment["VICTORY_HOME"] = _root;
        psi.Environment["VICTORY_STREAMLINE_DIR"] = Path.Combine(_bin, "streamline");
        psi.Environment["VICTORY_MENU_FPS"] = fps;
        psi.Environment["VICTORY_MENU_CONSOLE"] = seriesS ? "series-s" : "series-x";
        psi.Environment["VICTORY_MENU_DLSS"] = dlssMode;
        psi.Environment["VICTORY_MENU_FRAMEGEN"] = fg;
        psi.Environment["VICTORY_PIPELINE_LOWEST"] = "1";
        psi.Environment["VICTORY_VRAM_BUDGET_MB"] = "6656";
        psi.Environment["VICTORY_KEEP_RAM_GB"] = "2";
        psi.Environment["VICTORY_ACTIVATE_RAYS"] = "0";
        ApplyExtraEnv(psi);
        StartLoggedProcess(psi);
    }

    private void LaunchLarp(string exeName, string cacheSubdir)
    {
        if (_gameProc != null && !_gameProc.HasExited) return;
        SaveConfig();

        var gameDir = _gameDirBox.Text.Trim();
        var titleExe = Path.Combine(gameDir, "game_scarlett_master.exe");
        if (!File.Exists(titleExe))
        {
            MessageBox.Show("game_scarlett_master.exe not found. Please click Browse... on Home to select your GTA VI folder.", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var hostExe = Path.Combine(_bin, exeName);
        if (!File.Exists(hostExe))
        {
            MessageBox.Show($"Executable not found:\n{hostExe}", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var rootCache = Path.Combine(_root, "cache");
        var cacheDir = Path.Combine(rootCache, cacheSubdir);
        if (cacheSubdir == "doomsday" && !Directory.Exists(cacheDir))
        {
            Directory.CreateDirectory(cacheDir);
            foreach (var sub in new[] { "dstorage", "images", "pipelines", "shaders" })
            {
                var oldSub = Path.Combine(rootCache, sub);
                var newSub = Path.Combine(cacheDir, sub);
                if (Directory.Exists(oldSub) && !Directory.Exists(newSub))
                {
                    try { Directory.Move(oldSub, newSub); } catch { }
                }
            }
        }
        var dataDir = Path.Combine(_root, "data");
        var logsDir = Path.Combine(_root, "logs");
        Directory.CreateDirectory(cacheDir);
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(logsDir);

        if (cacheSubdir == "vodka")
        {
            var slotDir = SavesSlotDir();
            var vodkaDir = SavesVodkaSlotDir();
            Directory.CreateDirectory(vodkaDir);
            if (Directory.Exists(slotDir))
            {
                foreach (var srcDir in Directory.GetDirectories(slotDir))
                {
                    var name = Path.GetFileName(srcDir);
                    if (!name.Contains('~')) continue;
                    var dstDir = Path.Combine(vodkaDir, name);
                    if (!Directory.Exists(dstDir)) CopyDirectory(srcDir, dstDir);
                }
            }
        }

        var fps = SelectedText(_fpsBox);
        var budget = SelectedText(_budgetBox);
        var seriesS = _consoleBox.SelectedIndex == 0;

        var args = $"run \"{titleExe}\" --execute";
        if (seriesS) args += " --console series-s";
        if (!string.Equals(budget, "default", StringComparison.OrdinalIgnoreCase))
            args += $" --stream-budget {budget}";
        if (_skipIntroBox.IsChecked == true)
            args += " -- -skipToIIS";

        var psi = new ProcessStartInfo
        {
            FileName = hostExe,
            Arguments = args,
            WorkingDirectory = Path.GetDirectoryName(hostExe)!,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (var k in psi.Environment.Keys.Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) || k.StartsWith("SUSPECT_", StringComparison.OrdinalIgnoreCase)).ToList())
            psi.Environment.Remove(k);

        psi.Environment["PATH"] = _bin + ";" + (Environment.GetEnvironmentVariable("PATH") ?? "");
        string prefix = cacheSubdir == "suspect" ? "SUSPECT" : "LARP";
        psi.Environment[$"{prefix}_CACHE_DIR"] = cacheDir;
        psi.Environment[$"{prefix}_DATA_DIR"] = dataDir;
        psi.Environment[$"{prefix}_FRAME_RATE"] = fps;
        if (_optionCombos.TryGetValue("resolution", out var resBox))
        {
            var res = SelectedText(resBox);
            if (!string.IsNullOrWhiteSpace(res) && !string.Equals(res, "default", StringComparison.OrdinalIgnoreCase))
                psi.Environment[$"{prefix}_RESOLUTION"] = res;
        }
        var buildDir = Path.GetDirectoryName(hostExe)!;
        psi.Environment[$"{prefix}_DLSS_PATH"] = Directory.Exists(Path.Combine(buildDir, "dlss")) ? Path.Combine(buildDir, "dlss") : Path.Combine(_bin, "dlss");
        psi.Environment[$"{prefix}_FSR_PATH"] = Directory.Exists(Path.Combine(buildDir, "fsr")) ? Path.Combine(buildDir, "fsr") : Path.Combine(_bin, "fsr");
        var xessDir = Directory.Exists(Path.Combine(buildDir, "xess"))
            ? Path.Combine(buildDir, "xess")
            : new[] { Path.Combine(_bin, "suspect", "xess"), Path.Combine(_bin, "lmb", "xess") }.FirstOrDefault(Directory.Exists);
        if (xessDir != null)
            psi.Environment[$"{prefix}_XESS_PATH"] = xessDir;
        if (Directory.Exists(Path.Combine(buildDir, "streamline")))
            psi.Environment[$"{prefix}_STREAMLINE_DIR"] = Path.Combine(buildDir, "streamline");
        var mfgDll = Path.Combine(_bin, "vodka-continued", "mfg", "MFGUnlocker.dll");
        if (File.Exists(mfgDll))
            psi.Environment[$"{prefix}_MFG_UNLOCKER"] = mfgDll;

        if (_optionCombos.TryGetValue("frame_generation", out var fgBox))
        {
            var fgVal = SelectedText(fgBox).Trim();
            if (!string.IsNullOrEmpty(fgVal) && !string.Equals(fgVal, "default", StringComparison.OrdinalIgnoreCase))
            {
                psi.Environment[$"{prefix}_FRAME_GENERATION"] = fgVal;
                int mult = fgVal.StartsWith("4", StringComparison.Ordinal) ? 4 : fgVal.StartsWith("3", StringComparison.Ordinal) ? 3 : fgVal.StartsWith("2", StringComparison.Ordinal) ? 2 : 1;
                var mfgJson = Path.Combine(buildDir, "RTXMFG-Universal.json");
                if (File.Exists(mfgJson) && mult >= 2)
                {
                    try
                    {
                        var json = File.ReadAllText(mfgJson);
                        json = Regex.Replace(json, @"""multiplier""\s*:\s*\d+", $"\"multiplier\":{mult}");
                        json = Regex.Replace(json, @"""vsyncMode""\s*:\s*\d+", "\"vsyncMode\":0");
                        File.WriteAllText(mfgJson, json);
                    }
                    catch { }
                }
            }
        }

        var (activeModsDir, enabledModCount) = ModsManager.StageActiveMods(_root, _modsConfig);
        if (enabledModCount > 0)
            psi.Environment[$"{prefix}_MODS_DIR"] = activeModsDir;
        else
            psi.Environment[$"{prefix}_NO_MODS"] = "1";

        ApplyExtraEnv(psi);
        StartLoggedProcess(psi);
    }

    private void ApplyExtraEnv(ProcessStartInfo psi)
    {
        foreach (var raw in _extraEnvBox.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw.Trim();
            if (t.StartsWith("#") || !t.Contains('=')) continue;
            var kv = t.Split('=', 2);
            if (!string.IsNullOrWhiteSpace(kv[0]))
                psi.Environment[kv[0].Trim()] = kv[1].Trim();
        }
    }

    private void StartLoggedProcess(ProcessStartInfo psi)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_logPath)!);
            _gameProc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            var logWriter = new StreamWriter(new FileStream(_logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
            object lockObj = new();

            _gameProc.OutputDataReceived += (_, e) => { if (e.Data != null) lock (lockObj) { logWriter.WriteLine(e.Data); } };
            _gameProc.ErrorDataReceived += (_, e) => { if (e.Data != null) lock (lockObj) { logWriter.WriteLine(e.Data); } };
            _gameProc.Exited += (_, _) =>
            {
                lock (lockObj) { logWriter.Dispose(); }
                Dispatcher.Invoke(() =>
                {
                    RepairSavesInternal(silent: true);
                    ImportPlayLogAsSession();
                    RefreshState();
                    if (_viewCompare.Visibility == Visibility.Visible) RefreshCompareView();
                });
            };

            _gameProc.Start();
            _gameProc.BeginOutputReadLine();
            _gameProc.BeginErrorReadLine();
            RefreshState();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to start:\n{ex.Message}", "SecretWars Launcher", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportPlayLogIfMissing()
    {
        var list = BenchmarkStore.Load(_benchPath);
        if (list.Count == 0 && File.Exists(_logPath))
        {
            var fi = new FileInfo(_logPath);
            var rec = BenchmarkStore.ParsePlayLog(_logPath, BuildNames[_selectedBuildIndex], fi.CreationTimeUtc, fi.LastWriteTimeUtc);
            if (rec != null)
            {
                list.Add(rec);
                BenchmarkStore.Save(_benchPath, list);
            }
        }
    }

    private void ImportPlayLogAsSession()
    {
        var bName = string.IsNullOrWhiteSpace(_activeSessionBuild) ? BuildNames[_selectedBuildIndex] : _activeSessionBuild;
        var start = _activeSessionStartUtc == default ? DateTime.UtcNow.AddMinutes(-1) : _activeSessionStartUtc;
        var rec = BenchmarkStore.ParsePlayLog(_logPath, bName, start, DateTime.UtcNow);
        if (rec == null) return;
        var list = BenchmarkStore.Load(_benchPath);
        list.Add(rec);
        BenchmarkStore.Save(_benchPath, list);
    }

    private void RefreshCompareView()
    {
        var records = BenchmarkStore.Load(_benchPath);
        var summaries = BenchmarkStore.Summarize(records);

        _compareTableHost.Children.Clear();
        _barChartCanvas.Children.Clear();
        _lineChartCanvas.Children.Clear();

        if (summaries.Count == 0)
        {
            _compareSummaryText.Text = "No benchmark sessions recorded yet. Launch any build and play for at least 10 seconds (or click 'Record Current play.log') to see build-by-build FPS comparisons and graphs.";
            return;
        }

        var best = summaries[0];
        _compareSummaryText.Text = $"Best Performing Build: {best.BuildName} ({best.AvgFps:F1} avg FPS · {best.AvgFrameMs:F2} ms/frame). Recorded {records.Count} total session(s) across {summaries.Count} build(s).";

        // Table Header
        var hdr = MakeCompareRow("BUILD", "SESSIONS", "PLAYTIME", "AVG FPS", "MIN FPS", "MAX FPS", "AVG MS", "VS BEST", isHeader: true);
        _compareTableHost.Children.Add(hdr);
        foreach (var s in summaries)
        {
            string diff = s.BuildName == best.BuildName ? "BEST" : $"{((s.AvgFps - best.AvgFps) / best.AvgFps * 100):+0.0;-0.0}%";
            _compareTableHost.Children.Add(MakeCompareRow(
                s.BuildName,
                s.Sessions.ToString(),
                $"{s.TotalMinutes:F1} min",
                $"{s.AvgFps:F1}",
                $"{s.MinFps:F1}",
                $"{s.MaxFps:F1}",
                $"{s.AvgFrameMs:F2}",
                diff,
                isHeader: false));
        }

        DrawBarChart(summaries);
        DrawLineChart(summaries);
    }

    private static Grid MakeCompareRow(string c0, string c1, string c2, string c3, string c4, string c5, string c6, string c7, bool isHeader)
    {
        var g = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        double[] widths = { 2.2, 0.8, 0.9, 0.9, 0.9, 0.9, 0.9, 0.9 };
        foreach (var w in widths) g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(w, GridUnitType.Star) });

        string[] vals = { c0, c1, c2, c3, c4, c5, c6, c7 };
        for (int i = 0; i < vals.Length; i++)
        {
            var tb = new TextBlock
            {
                Text = vals[i],
                FontSize = isHeader ? 10.5 : 12,
                FontWeight = isHeader || i == 0 || i == 3 ? FontWeights.Bold : FontWeights.Normal,
                Foreground = isHeader ? TextMuted : (i == 3 || vals[i] == "BEST" ? AccentLight : TextMain),
                Padding = new Thickness(4, 3, 4, 3)
            };
            Grid.SetColumn(tb, i);
            g.Children.Add(tb);
        }
        return g;
    }

    private void DrawBarChart(List<BuildCompareSummary> summaries)
    {
        double w = Math.Max(_barChartCanvas.ActualWidth, 620);
        double h = _barChartCanvas.Height;
        double maxFps = Math.Max(60, summaries.Max(s => s.MaxFps) * 1.15);
        double leftPad = 160;
        double rightPad = 70;
        double usableW = Math.Max(100, w - leftPad - rightPad);
        double rowH = Math.Min(36, (h - 20) / summaries.Count);

        for (int i = 0; i < summaries.Count; i++)
        {
            var s = summaries[i];
            double y = 12 + i * rowH;
            var color = SeriesColors[i % SeriesColors.Length];

            var label = new TextBlock { Text = s.BuildName, Foreground = TextMain, FontSize = 11.5, FontWeight = FontWeights.SemiBold };
            Canvas.SetLeft(label, 8);
            Canvas.SetTop(label, y + 4);
            _barChartCanvas.Children.Add(label);

            double maxW = Math.Max(4, (s.MaxFps / maxFps) * usableW);
            var maxBar = new Rectangle { Width = maxW, Height = rowH - 12, Fill = new SolidColorBrush(Color.FromArgb(65, color.R, color.G, color.B)), RadiusX = 4, RadiusY = 4 };
            Canvas.SetLeft(maxBar, leftPad);
            Canvas.SetTop(maxBar, y + 2);
            _barChartCanvas.Children.Add(maxBar);

            double avgW = Math.Max(4, (s.AvgFps / maxFps) * usableW);
            var avgBar = new Rectangle { Width = avgW, Height = rowH - 12, Fill = new SolidColorBrush(color), RadiusX = 4, RadiusY = 4 };
            Canvas.SetLeft(avgBar, leftPad);
            Canvas.SetTop(avgBar, y + 2);
            _barChartCanvas.Children.Add(avgBar);

            var valTxt = new TextBlock { Text = $"{s.AvgFps:F1} avg / {s.MaxFps:F1} max", Foreground = TextMain, FontSize = 11 };
            Canvas.SetLeft(valTxt, leftPad + maxW + 8);
            Canvas.SetTop(valTxt, y + 4);
            _barChartCanvas.Children.Add(valTxt);
        }
    }

    private void DrawLineChart(List<BuildCompareSummary> summaries)
    {
        double w = Math.Max(_lineChartCanvas.ActualWidth, 620);
        double h = _lineChartCanvas.Height;
        double padL = 44, padR = 16, padT = 26, padB = 24;
        double plotW = Math.Max(100, w - padL - padR);
        double plotH = Math.Max(60, h - padT - padB);
        double maxFps = Math.Max(60, summaries.Max(s => s.TimelineSamples.Count > 0 ? s.TimelineSamples.Max() : s.MaxFps) * 1.15);

        // Horizontal grid lines
        for (int g = 0; g <= 4; g++)
        {
            double val = maxFps * g / 4.0;
            double y = padT + plotH - (plotH * g / 4.0);
            _lineChartCanvas.Children.Add(new Line { X1 = padL, Y1 = y, X2 = padL + plotW, Y2 = y, Stroke = BorderGreen, StrokeThickness = 1, StrokeDashArray = new DoubleCollection { 3, 3 } });
            var lbl = new TextBlock { Text = $"{val:F0}", Foreground = TextMuted, FontSize = 10 };
            Canvas.SetLeft(lbl, 6);
            Canvas.SetTop(lbl, y - 7);
            _lineChartCanvas.Children.Add(lbl);
        }

        // Legend + polylines
        double legX = padL;
        for (int i = 0; i < summaries.Count; i++)
        {
            var s = summaries[i];
            var col = new SolidColorBrush(SeriesColors[i % SeriesColors.Length]);

            var dot = new Rectangle { Width = 10, Height = 10, Fill = col, RadiusX = 2, RadiusY = 2 };
            Canvas.SetLeft(dot, legX);
            Canvas.SetTop(dot, 6);
            _lineChartCanvas.Children.Add(dot);

            var ltxt = new TextBlock { Text = $"{s.BuildName} ({s.AvgFps:F1} fps)", Foreground = TextMain, FontSize = 10.5 };
            Canvas.SetLeft(ltxt, legX + 14);
            Canvas.SetTop(ltxt, 4);
            _lineChartCanvas.Children.Add(ltxt);
            legX += 185;

            if (s.TimelineSamples.Count < 2) continue;
            var poly = new Polyline { Stroke = col, StrokeThickness = 2.2 };
            for (int p = 0; p < s.TimelineSamples.Count; p++)
            {
                double x = padL + (plotW * p / (s.TimelineSamples.Count - 1));
                double y = padT + plotH - (plotH * Math.Clamp(s.TimelineSamples[p] / maxFps, 0, 1));
                poly.Points.Add(new Point(x, y));
            }
            _lineChartCanvas.Children.Add(poly);
        }
    }

    private void StopGame()
    {
        try
        {
            if (_gameProc != null && !_gameProc.HasExited)
                _gameProc.Kill(entireProcessTree: true);
        }
        catch { }
    }

    private void RefreshState()
    {
        bool running = _gameProc != null && !_gameProc.HasExited;
        _playBtn.IsEnabled = !running;
        _stopBtn.IsEnabled = running;
        _stopBtn.Foreground = running ? Brush("#B91C1C") : TextMuted;
        _stopBtn.BorderBrush = running ? Brush("#DC2626") : BorderGreen;
        _heroEyebrow.Text = running ? "RUNNING" : "READY TO PLAY";
        _statusDot.Fill = running ? AccentLight : AccentGreen;
        _statusText.Text = running
            ? $"Running {_activeSessionBuild} ({_gameProc!.ProcessName}.exe, PID {_gameProc.Id})"
            : "Data, cache & saves stored locally in this launcher folder";

        if (!File.Exists(_logPath)) return;
        try
        {
            using var fs = new FileStream(_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var sr = new StreamReader(fs);
            var lines = sr.ReadToEnd().Split('\n');
            var tail = string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 120)));
            if (_fullLogBox.Text != tail)
            {
                _fullLogBox.Text = tail;
                _fullLogBox.ScrollToEnd();
            }

            for (int i = lines.Length - 1; i >= Math.Max(0, lines.Length - 60); i--)
            {
                var l = lines[i];
                var fm = Regex.Match(l, @"([0-9]+\.[0-9]+)\s+fps,\s+([0-9]+\.[0-9]+)\s+ms/frame.*?(\d+)\s+draws/frame");
                if (fm.Success)
                {
                    _statFps.Text = $"{fm.Groups[1].Value} fps";
                    _statDraws.Text = fm.Groups[3].Value;
                    break;
                }
            }
            for (int i = lines.Length - 1; i >= Math.Max(0, lines.Length - 60); i--)
            {
                var l = lines[i];
                var mm = Regex.Match(l, @"committed\s+(\d+)\s+MB.*card's own\s+(\d+)\s+MB in use of a budget of\s+(\d+)\s+MB");
                if (mm.Success)
                {
                    _statRam.Text = $"{mm.Groups[1].Value} MB";
                    _statVram.Text = $"{mm.Groups[2].Value}/{mm.Groups[3].Value} MB";
                    break;
                }
            }
        }
        catch { }
    }

    private readonly List<string> _saveEntryPaths = new();

    private void RefreshSaves()
    {
        _savesList.Items.Clear();
        _saveEntryPaths.Clear();

        var slotDir = SavesSlotDir();
        var vodkaDir = SavesVodkaSlotDir();
        var dataRoot = Path.Combine(_root, "data", "7952987A");

        if (Directory.Exists(slotDir))
        {
            foreach (var d in Directory.GetDirectories(slotDir))
            {
                var info = new DirectoryInfo(d);
                if (info.Name == "0009000000000001") continue;
                _savesList.Items.Add($"[Active] {info.Name}   (modified {info.LastWriteTime:yyyy-MM-dd HH:mm})");
                _saveEntryPaths.Add(d);
            }
        }
        if (Directory.Exists(vodkaDir))
        {
            foreach (var d in Directory.GetDirectories(vodkaDir))
            {
                var info = new DirectoryInfo(d);
                _savesList.Items.Add($"[Vodka]  {info.Name}   (modified {info.LastWriteTime:yyyy-MM-dd HH:mm})");
                _saveEntryPaths.Add(d);
            }
        }
        if (Directory.Exists(dataRoot))
        {
            foreach (var d in Directory.GetDirectories(dataRoot, "saves-*").OrderByDescending(x => x))
            {
                var info = new DirectoryInfo(d);
                _savesList.Items.Add($"[Backup] {info.Name}   ({info.LastWriteTime:yyyy-MM-dd HH:mm})");
                _saveEntryPaths.Add(d);
            }
            foreach (var z in Directory.GetFiles(dataRoot, "*.zip", SearchOption.AllDirectories))
            {
                var info = new FileInfo(z);
                _savesList.Items.Add($"[Zip]    {info.Name}   ({info.LastWriteTime:yyyy-MM-dd HH:mm})");
                _saveEntryPaths.Add(z);
            }
        }

        if (_savesList.Items.Count == 0)
            _savesList.Items.Add("No save containers found yet. Drag & drop a save .zip above.");
    }

    private void LoadSelectedSave()
    {
        int idx = _savesList.SelectedIndex;
        if (idx < 0 || idx >= _saveEntryPaths.Count)
        {
            MessageBox.Show("Select a save, backup, or .zip from the list first, then click Load Save.", "SecretWars Saves", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var path = _saveEntryPaths[idx];
        var slotDir = SavesSlotDir();
        var vodkaDir = SavesVodkaSlotDir();
        Directory.CreateDirectory(slotDir);
        Directory.CreateDirectory(vodkaDir);

        if (File.Exists(path) && path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ImportSaveZip(path);
        }
        else if (Directory.Exists(path))
        {
            BackupSaves(slotDir, "before-load");
            var name = Path.GetFileName(path);
            if (name.StartsWith("saves-", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var c in Directory.GetDirectories(path))
                {
                    var cname = Path.GetFileName(c);
                    if (!cname.Contains('~')) continue;
                    foreach (var rootTarget in new[] { slotDir, vodkaDir })
                    {
                        var dst = Path.Combine(rootTarget, cname);
                        if (Directory.Exists(dst)) Directory.Delete(dst, true);
                        CopyDirectory(c, dst);
                    }
                }
            }
            else if (name.Contains('~'))
            {
                foreach (var rootTarget in new[] { slotDir, vodkaDir })
                {
                    var dst = Path.Combine(rootTarget, name);
                    if (!string.Equals(Path.GetFullPath(path), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase))
                    {
                        if (Directory.Exists(dst)) Directory.Delete(dst, true);
                        CopyDirectory(path, dst);
                    }
                }
            }
            RefreshSaves();
        }

        if (_gameProc != null && !_gameProc.HasExited)
        {
            var res = MessageBox.Show(
                "Save applied for both Vodka and SecretWars!\n\nYour game is currently running in the background. Restart it now so it loads this save immediately?",
                "SecretWars Saves",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (res == MessageBoxResult.Yes)
            {
                StopGame();
                LaunchSelected();
            }
        }
        else
        {
            MessageBox.Show("Save loaded and synced to both Vodka and SecretWars! Click PLAY to start with this save.", "SecretWars Saves", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void UpdateSubtitle()
    {
        var rt = BuildNames[_selectedBuildIndex];
        var con = _consoleBox.SelectedIndex == 0 ? "Series S" : "Series X";
        _heroSub.Text = $"Selected: {rt} · {con} · {SelectedText(_fpsBox)} FPS cap · Upscaler: {SelectedText(_upscalerQuickBox)}";
    }

    private void OpenFolder(string rel)
    {
        var path = Path.Combine(_root, rel);
        Directory.CreateDirectory(path);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
    }

    private void OpenLog()
    {
        if (File.Exists(_logPath)) Process.Start(new ProcessStartInfo(_logPath) { UseShellExecute = true });
        else OpenFolder("logs");
    }

    private void StyleCombo(ComboBox box, string[] items, int defaultIndex)
    {
        box.Background = BgComboLight;
        box.Foreground = TextBlack;
        box.BorderBrush = AccentGreen;
        box.BorderThickness = new Thickness(1);
        box.Padding = new Thickness(9, 5, 9, 5);
        box.FontSize = 12.5;
        box.FontWeight = FontWeights.SemiBold;
        foreach (var item in items)
        {
            box.Items.Add(new ComboBoxItem
            {
                Content = item,
                Foreground = TextBlack,
                Background = Brushes.White,
                FontWeight = FontWeights.SemiBold
            });
        }
        box.SelectedIndex = Math.Clamp(defaultIndex, 0, Math.Max(0, items.Length - 1));
        box.SelectionChanged += (_, _) => { if (!_loading && IsLoaded) UpdateSubtitle(); };
    }

    private static void SelectCombo(ComboBox box, string value)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            var txt = (box.Items[i] as ComboBoxItem)?.Content?.ToString() ?? box.Items[i]?.ToString();
            if (string.Equals(txt, value, StringComparison.OrdinalIgnoreCase))
            {
                box.SelectedIndex = i;
                return;
            }
        }
    }

    private static string SelectedText(ComboBox box) =>
        (box.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? box.SelectedItem?.ToString() ?? "";

    private static StackPanel Labeled(string label, UIElement control, int col, Thickness margin)
    {
        var sp = new StackPanel { Margin = margin };
        sp.Children.Add(new TextBlock { Text = label, Foreground = TextMuted, FontSize = 11.5, Margin = new Thickness(0, 0, 0, 4) });
        sp.Children.Add(control);
        Grid.SetColumn(sp, col);
        return sp;
    }

    private static Border StatCard(string label, TextBlock valueBlock, int col, Thickness margin)
    {
        var b = MakeCard(new Thickness(12, 10, 12, 10), margin);
        var sp = new StackPanel();
        sp.Children.Add(new TextBlock { Text = label, FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = TextMuted });
        sp.Children.Add(valueBlock);
        b.Child = sp;
        Grid.SetColumn(b, col);
        return b;
    }

    private static Border MakeCard(Thickness pad, Thickness margin) =>
        new() { Background = BgCard, BorderBrush = BorderGreen, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = pad, Margin = margin };

    private Button MakeNavButton(string label)
    {
        var b = new Button { Content = label, Background = Brushes.Transparent, Foreground = TextMuted, FontWeight = FontWeights.SemiBold, FontSize = 13.5, Padding = new Thickness(14, 10, 14, 10), HorizontalContentAlignment = HorizontalAlignment.Left, BorderThickness = new Thickness(0), Margin = new Thickness(0, 2, 0, 2) };
        b.Click += (_, _) => ShowTab(label);
        return b;
    }

    private static Button MakePrimaryButton(string text, RoutedEventHandler onClick)
    {
        var b = new Button { Content = text, Background = AccentGreen, Foreground = TextBlack, FontWeight = FontWeights.Bold, FontSize = 13.5, Padding = new Thickness(18, 9, 18, 9), BorderThickness = new Thickness(0) };
        b.Click += onClick;
        return b;
    }

    private static Button MakeGhostButton(string text, RoutedEventHandler onClick)
    {
        var b = new Button { Content = text, Background = Brush("#FBF7EB"), Foreground = Brush("#7C580B"), FontWeight = FontWeights.SemiBold, FontSize = 12, Padding = new Thickness(13, 7, 13, 7), BorderBrush = Brush("#D4AF37"), BorderThickness = new Thickness(1) };
        b.Click += onClick;
        return b;
    }

    private static Button MakeStopButton(string text, RoutedEventHandler onClick)
    {
        var b = new Button { Content = text, Background = Brush("#FEF2F2"), Foreground = Brush("#6B6459"), FontWeight = FontWeights.SemiBold, FontSize = 12, Padding = new Thickness(13, 7, 13, 7), BorderBrush = BorderGreen, BorderThickness = new Thickness(1) };
        b.Click += onClick;
        return b;
    }

    private static SolidColorBrush Brush(string hex) => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
