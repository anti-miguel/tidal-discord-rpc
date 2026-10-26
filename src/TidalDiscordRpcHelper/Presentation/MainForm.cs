using System.Drawing;
using System.Windows.Forms;

public sealed class MainForm : Form
{
    private readonly HelperRuntimeController _controller;
    private readonly NotifyIcon _notifyIcon;
    private readonly ToolStripMenuItem _showHideMenuItem;
    private readonly ToolStripMenuItem _startMenuItem;
    private readonly ToolStripMenuItem _stopMenuItem;
    private ToolStripMenuItem _windowOpenConfigMenuItem = null!;
    private ToolStripMenuItem _windowReloadConfigMenuItem = null!;
    private ToolStripMenuItem _trayOpenConfigMenuItem = null!;
    private ToolStripMenuItem _trayReloadConfigMenuItem = null!;
    private readonly Button _startButton;
    private readonly Button _stopButton;
    private readonly Label _runningStatusValue;
    private readonly Label _detectionStatusValue;
    private readonly Label _detectedAppIdValue;
    private readonly Label _titleValue;
    private readonly Label _artistValue;
    private readonly Label _albumValue;
    private readonly Label _playbackStateValue;
    private readonly Label _discordStatusValue;
    private readonly Label _artworkStatusValue;
    private readonly Label _exactStreamValue;
    private readonly Label _exactStreamSourceValue;
    private readonly Label _modeValue;
    private readonly List<ToolStripMenuItem> _dryRunMenuItems = [];
    private readonly List<ToolStripMenuItem> _liveModeMenuItems = [];
    private readonly List<ToolStripMenuItem> _timestampsMenuItems = [];
    private readonly List<ToolStripMenuItem> _externalArtworkToggleMenuItems = [];
    private readonly List<ToolStripMenuItem> _staticLogoArtworkModeMenuItems = [];
    private readonly List<ToolStripMenuItem> _staticCoverArtworkModeMenuItems = [];
    private readonly List<ToolStripMenuItem> _tidalAnimatedArtworkModeMenuItems = [];
    private readonly List<ToolStripMenuItem> _appleAnimatedArtworkModeMenuItems = [];
    private readonly List<ToolStripMenuItem> _appleAnimatedArtworkToggleMenuItems = [];
    private readonly List<ToolStripMenuItem> _albumHiddenMenuItems = [];
    private readonly List<ToolStripMenuItem> _albumVisibleMenuItems = [];
    private readonly List<ToolStripMenuItem> _albumHoverMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamProbeToggleMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamDisplayHiddenMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamDisplayTrayOnlyMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamDisplayDiscordOnlyMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamDisplayBothMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamFormatCompactMenuItems = [];
    private readonly List<ToolStripMenuItem> _exactStreamFormatDetailedMenuItems = [];
    private readonly List<ToolStripItem> _settingsInteractiveItems = [];

    private bool _allowClose;
    private bool _isBusy;
    private bool _autoStartAttempted;

    public MainForm(HelperRuntimeController controller)
    {
        _controller = controller;
        _controller.StateChanged += OnControllerStateChanged;

        Text = "TIDAL Discord RPC Helper";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(760, 420);
        Size = new Size(860, 500);
        Icon = SystemIcons.Application;

        var trayMenu = new ContextMenuStrip();
        _showHideMenuItem = new ToolStripMenuItem("Hide", null, (_, _) => ToggleVisibility());
        _startMenuItem = new ToolStripMenuItem("Start RPC", null, async (_, _) => await ExecuteBusyActionAsync(_controller.StartAsync));
        _stopMenuItem = new ToolStripMenuItem("Stop RPC", null, async (_, _) => await ExecuteBusyActionAsync(_controller.StopAsync));
        var traySettingsMenuItem = new ToolStripMenuItem("Settings");
        traySettingsMenuItem.DropDownItems.AddRange(CreateSettingsMenuItems(out _trayOpenConfigMenuItem, out _trayReloadConfigMenuItem));

        var exitMenuItem = new ToolStripMenuItem("Exit", null, async (_, _) => await ExitApplicationAsync());

        trayMenu.Items.AddRange([
            _showHideMenuItem,
            new ToolStripSeparator(),
            _startMenuItem,
            _stopMenuItem,
            traySettingsMenuItem,
            CreateLatencyMenuItem(),
            new ToolStripSeparator(),
            exitMenuItem
        ]);

        _notifyIcon = new NotifyIcon
        {
            Icon = SystemIcons.Application,
            Text = "TIDAL Discord RPC Helper",
            Visible = true,
            ContextMenuStrip = trayMenu
        };
        _notifyIcon.DoubleClick += (_, _) => ShowWindow();

        _startButton = new Button { Text = "Start", AutoSize = true };
        _stopButton = new Button { Text = "Stop", AutoSize = true };
        _startButton.Click += async (_, _) => await ExecuteBusyActionAsync(_controller.StartAsync);
        _stopButton.Click += async (_, _) => await ExecuteBusyActionAsync(_controller.StopAsync);

        _runningStatusValue = CreateValueLabel();
        _detectionStatusValue = CreateValueLabel();
        _detectedAppIdValue = CreateValueLabel();
        _titleValue = CreateValueLabel();
        _artistValue = CreateValueLabel();
        _albumValue = CreateValueLabel();
        _playbackStateValue = CreateValueLabel();
        _discordStatusValue = CreateValueLabel();
        _artworkStatusValue = CreateValueLabel();
        _exactStreamValue = CreateValueLabel();
        _exactStreamSourceValue = CreateValueLabel();
        _modeValue = CreateValueLabel();

        Controls.Add(BuildRootLayout());

        FormClosing += OnFormClosing;
        Shown += async (_, _) => await AutoStartAsync();

        ApplyState(_controller.CurrentState);
        RefreshSettingsMenuStates();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _controller.StateChanged -= OnControllerStateChanged;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
        }

        base.Dispose(disposing);
    }

    private Control BuildRootLayout()
    {
        var menuStrip = new MenuStrip();
        var settingsMenuItem = new ToolStripMenuItem("Settings");
        settingsMenuItem.DropDownItems.AddRange(CreateSettingsMenuItems(out _windowOpenConfigMenuItem, out _windowReloadConfigMenuItem));
        menuStrip.Items.Add(settingsMenuItem);
        menuStrip.Items.Add(CreateLatencyMenuItem());
        MainMenuStrip = menuStrip;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(12)
        };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var buttonRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true
        };
        buttonRow.Controls.AddRange([_startButton, _stopButton]);

        var statusGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoSize = true,
            ColumnCount = 2,
            Padding = new Padding(0, 12, 0, 12)
        };
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        statusGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        AddStatusRow(statusGrid, 0, "Runtime status", _runningStatusValue);
        AddStatusRow(statusGrid, 1, "Detection status", _detectionStatusValue);
        AddStatusRow(statusGrid, 2, "Detected app ID", _detectedAppIdValue);
        AddStatusRow(statusGrid, 3, "Title", _titleValue);
        AddStatusRow(statusGrid, 4, "Artist", _artistValue);
        AddStatusRow(statusGrid, 5, "Album", _albumValue);
        AddStatusRow(statusGrid, 6, "Playback state", _playbackStateValue);
        AddStatusRow(statusGrid, 7, "Discord status", _discordStatusValue);
        AddStatusRow(statusGrid, 8, "Artwork status", _artworkStatusValue);
        AddStatusRow(statusGrid, 9, "Exact stream", _exactStreamValue);
        AddStatusRow(statusGrid, 10, "Exact stream source", _exactStreamSourceValue);
        AddStatusRow(statusGrid, 11, "Mode", _modeValue);

        root.Controls.Add(menuStrip, 0, 0);
        root.Controls.Add(buttonRow, 0, 1);
        root.Controls.Add(statusGrid, 0, 2);
        root.Controls.Add(new Panel { Dock = DockStyle.Fill }, 0, 3);

        return root;
    }

    private ToolStripMenuItem CreateLatencyMenuItem()
        => new("Artwork latency...", null, (_, _) => ShowArtworkLatency());

    private void ShowArtworkLatency()
    {
        var dialog = new Form
        {
            Text = "Artwork latency",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(680, 300),
            Padding = new Padding(12)
        };
        dialog.Controls.Add(new TextBox
        {
            Text = _controller.CurrentState.ArtworkLatency,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill
        });
        dialog.Show(this);
    }

    private static void AddStatusRow(TableLayoutPanel grid, int rowIndex, string labelText, Control valueControl)
    {
        if (grid.RowCount <= rowIndex)
        {
            grid.RowCount = rowIndex + 1;
        }

        grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var label = new Label
        {
            AutoSize = true,
            Text = labelText,
            Margin = new Padding(0, 6, 12, 6)
        };

        valueControl.Margin = new Padding(0, 6, 0, 6);

        grid.Controls.Add(label, 0, rowIndex);
        grid.Controls.Add(valueControl, 1, rowIndex);
    }

    private static Label CreateValueLabel()
    {
        return new Label
        {
            AutoSize = true,
            MaximumSize = new Size(660, 0)
        };
    }

    private async Task AutoStartAsync()
    {
        if (_autoStartAttempted)
        {
            return;
        }

        _autoStartAttempted = true;
        await ExecuteBusyActionAsync(_controller.StartAsync);
    }

    private async Task ExecuteBusyActionAsync(Func<Task> action)
    {
        if (_isBusy)
        {
            return;
        }

        try
        {
            _isBusy = true;
            UpdateActionState(_controller.CurrentState);
            await action();
        }
        finally
        {
            _isBusy = false;
            ApplyState(_controller.CurrentState);
        }
    }

    private async Task ExitApplicationAsync()
    {
        if (_isBusy)
        {
            return;
        }

        _allowClose = true;
        await ExecuteBusyActionAsync(_controller.StopAsync);
        _notifyIcon.Visible = false;
        Close();
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }

        e.Cancel = true;
        HideWindow();
    }

    private void OnControllerStateChanged(object? sender, AppRuntimeState state)
    {
        if (IsDisposed)
        {
            return;
        }

        if (InvokeRequired)
        {
            BeginInvoke(new Action(() => ApplyState(state)));
            return;
        }

        ApplyState(state);
    }

    private void ApplyState(AppRuntimeState state)
    {
        _runningStatusValue.Text = state.RunningStatus;
        _detectionStatusValue.Text = state.DetectionStatus;
        _detectedAppIdValue.Text = state.DetectedSourceAppId;
        _titleValue.Text = state.TrackTitle;
        _artistValue.Text = state.ArtistName;
        _albumValue.Text = state.AlbumTitle;
        _playbackStateValue.Text = state.PlaybackState;
        _discordStatusValue.Text = state.DiscordStatus;
        _artworkStatusValue.Text = state.ArtworkStatus;
        _exactStreamValue.Text = state.ExactStream;
        _exactStreamSourceValue.Text = state.ExactStreamSource;
        _modeValue.Text = state.ModeIndicator;

        UpdateActionState(state);
        UpdateVisibilityMenuItem();
        RefreshSettingsMenuStates();
    }

    private void UpdateActionState(AppRuntimeState state)
    {
        var canStart = !_isBusy && !state.IsRunning;
        var canStop = !_isBusy && state.IsRunning;
        var canReload = !_isBusy;
        var canOpenConfig = !_isBusy;

        _startButton.Enabled = canStart;
        _stopButton.Enabled = canStop;

        _startMenuItem.Enabled = canStart;
        _stopMenuItem.Enabled = canStop;
        _windowReloadConfigMenuItem.Enabled = canReload;
        _windowOpenConfigMenuItem.Enabled = canOpenConfig;
        _trayReloadConfigMenuItem.Enabled = canReload;
        _trayOpenConfigMenuItem.Enabled = canOpenConfig;

        foreach (var item in _settingsInteractiveItems)
        {
            item.Enabled = !_isBusy;
        }
    }

    private void ToggleVisibility()
    {
        if (Visible && ShowInTaskbar)
        {
            HideWindow();
        }
        else
        {
            ShowWindow();
        }
    }

    private void HideWindow()
    {
        Hide();
        ShowInTaskbar = false;
        UpdateVisibilityMenuItem();
    }

    private void ShowWindow()
    {
        ShowInTaskbar = true;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
        UpdateVisibilityMenuItem();
    }

    private void UpdateVisibilityMenuItem()
    {
        _showHideMenuItem.Text = Visible && ShowInTaskbar ? "Hide" : "Show";
    }

    private ToolStripItem[] CreateSettingsMenuItems(out ToolStripMenuItem openConfigItem, out ToolStripMenuItem reloadConfigItem)
    {
        var runtimeModeMenu = new ToolStripMenuItem("Runtime Mode");
        runtimeModeMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _dryRunMenuItems,
                "Dry Run",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(dryRun: true))),
            RegisterSettingMenuItem(
                _liveModeMenuItems,
                "Live",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(dryRun: false)))
        ]);

        var metadataMenu = new ToolStripMenuItem("Metadata");
        metadataMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _timestampsMenuItems,
                "Enable Timestamps",
                async (_, _) => await ToggleEnableTimestampsAsync()),
            RegisterSettingMenuItem(
                _externalArtworkToggleMenuItems,
                "Enable External Artwork URLs",
                async (_, _) => await ToggleExternalArtworkAsync())
        ]);

        var artworkModeMenu = new ToolStripMenuItem("Artwork Mode");
        artworkModeMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _staticLogoArtworkModeMenuItems,
                "Static Logo",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(artworkMode: ArtworkMode.StaticLogo))),
            RegisterSettingMenuItem(
                _staticCoverArtworkModeMenuItems,
                "Static Cover",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(artworkMode: ArtworkMode.StaticCover))),
            RegisterSettingMenuItem(
                _tidalAnimatedArtworkModeMenuItems,
                "TIDAL Animated Experimental",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(artworkMode: ArtworkMode.TidalAnimatedExperimental))),
            RegisterSettingMenuItem(
                _appleAnimatedArtworkModeMenuItems,
                "Apple Animated Experimental",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(artworkMode: ArtworkMode.AppleAnimatedExperimental))),
            new ToolStripSeparator(),
            RegisterSettingMenuItem(
                _appleAnimatedArtworkToggleMenuItems,
                "Enable Apple Animated Artwork",
                async (_, _) => await ToggleAppleAnimatedArtworkAsync())
        ]);

        var albumDisplayMenu = new ToolStripMenuItem("Album Display");
        albumDisplayMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _albumHiddenMenuItems,
                "Hidden",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(albumDisplayMode: AlbumDisplayMode.Hidden))),
            RegisterSettingMenuItem(
                _albumVisibleMenuItems,
                "Visible Line",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(albumDisplayMode: AlbumDisplayMode.VisibleLine))),
            RegisterSettingMenuItem(
                _albumHoverMenuItems,
                "Asset Hover Hint",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(albumDisplayMode: AlbumDisplayMode.AssetHoverHint)))
        ]);

        var exactStreamMenu = new ToolStripMenuItem("Exact Stream");
        var exactStreamDisplayMenu = new ToolStripMenuItem("Display");
        exactStreamDisplayMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _exactStreamDisplayHiddenMenuItems,
                "Hidden",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamDisplayMode: ExactStreamDisplayMode.Hidden))),
            RegisterSettingMenuItem(
                _exactStreamDisplayTrayOnlyMenuItems,
                "Tray Only",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamDisplayMode: ExactStreamDisplayMode.TrayOnly))),
            RegisterSettingMenuItem(
                _exactStreamDisplayDiscordOnlyMenuItems,
                "Discord Only",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamDisplayMode: ExactStreamDisplayMode.DiscordOnly))),
            RegisterSettingMenuItem(
                _exactStreamDisplayBothMenuItems,
                "Both",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamDisplayMode: ExactStreamDisplayMode.Both)))
        ]);

        var exactStreamFormatMenu = new ToolStripMenuItem("Format");
        exactStreamFormatMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _exactStreamFormatCompactMenuItems,
                "Compact",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamFormatMode: ExactStreamFormatMode.Compact))),
            RegisterSettingMenuItem(
                _exactStreamFormatDetailedMenuItems,
                "Detailed",
                async (_, _) => await ExecuteBusyActionAsync(() => _controller.UpdateRuntimeMenuSettingsAsync(exactStreamFormatMode: ExactStreamFormatMode.Detailed)))
        ]);

        exactStreamMenu.DropDownItems.AddRange([
            RegisterSettingMenuItem(
                _exactStreamProbeToggleMenuItems,
                "Enable Exact Stream Probe",
                async (_, _) => await ToggleExactStreamProbeAsync()),
            exactStreamDisplayMenu,
            exactStreamFormatMenu
        ]);

        openConfigItem = new ToolStripMenuItem("Open Config", null, (_, _) => _controller.OpenConfig());
        reloadConfigItem = new ToolStripMenuItem("Reload Config", null, async (_, _) => await ExecuteBusyActionAsync(_controller.ReloadConfigAsync));

        return [
            runtimeModeMenu,
            metadataMenu,
            artworkModeMenu,
            albumDisplayMenu,
            exactStreamMenu,
            new ToolStripSeparator(),
            openConfigItem,
            reloadConfigItem
        ];
    }

    private ToolStripMenuItem RegisterSettingMenuItem(
        List<ToolStripMenuItem> bucket,
        string text,
        EventHandler onClick)
    {
        var item = new ToolStripMenuItem(text, null, onClick);
        bucket.Add(item);
        _settingsInteractiveItems.Add(item);
        return item;
    }

    private async Task ToggleEnableTimestampsAsync()
    {
        var options = LoadCurrentMenuOptions();
        if (options is null)
        {
            return;
        }

        await ExecuteBusyActionAsync(() =>
            _controller.UpdateRuntimeMenuSettingsAsync(enableTimestamps: !options.EnableTimestamps));
    }

    private async Task ToggleExternalArtworkAsync()
    {
        var options = LoadCurrentMenuOptions();
        if (options is null)
        {
            return;
        }

        await ExecuteBusyActionAsync(() =>
            _controller.UpdateRuntimeMenuSettingsAsync(enableExternalArtworkUrls: !options.EnableExternalArtworkUrls));
    }

    private async Task ToggleExactStreamProbeAsync()
    {
        var options = LoadCurrentMenuOptions();
        if (options is null)
        {
            return;
        }

        await ExecuteBusyActionAsync(() =>
            _controller.UpdateRuntimeMenuSettingsAsync(enableExactStreamProbe: !options.EnableExactStreamProbe));
    }

    private async Task ToggleAppleAnimatedArtworkAsync()
    {
        var options = LoadCurrentMenuOptions();
        if (options is null)
        {
            return;
        }

        await ExecuteBusyActionAsync(() =>
            _controller.UpdateRuntimeMenuSettingsAsync(enableAppleAnimatedArtwork: !options.EnableAppleAnimatedArtwork));
    }

    private AppOptions? LoadCurrentMenuOptions()
    {
        var loadResult = AppOptionsFileStore.Load(_controller.ConfigPath);
        return loadResult.Options;
    }

    private void RefreshSettingsMenuStates()
    {
        var options = LoadCurrentMenuOptions();
        if (options is null)
        {
            return;
        }

        SetChecked(_dryRunMenuItems, options.DryRun);
        SetChecked(_liveModeMenuItems, !options.DryRun);
        SetChecked(_timestampsMenuItems, options.EnableTimestamps);
        SetChecked(_externalArtworkToggleMenuItems, options.EnableExternalArtworkUrls);
        SetChecked(_staticLogoArtworkModeMenuItems, options.ArtworkMode == ArtworkMode.StaticLogo);
        SetChecked(_staticCoverArtworkModeMenuItems, options.ArtworkMode == ArtworkMode.StaticCover);
        SetChecked(_tidalAnimatedArtworkModeMenuItems, options.ArtworkMode == ArtworkMode.TidalAnimatedExperimental);
        SetChecked(_appleAnimatedArtworkModeMenuItems, options.ArtworkMode == ArtworkMode.AppleAnimatedExperimental);
        SetChecked(_appleAnimatedArtworkToggleMenuItems, options.EnableAppleAnimatedArtwork);
        SetChecked(_albumHiddenMenuItems, options.AlbumDisplayMode == AlbumDisplayMode.Hidden);
        SetChecked(_albumVisibleMenuItems, options.AlbumDisplayMode == AlbumDisplayMode.VisibleLine);
        SetChecked(_albumHoverMenuItems, options.AlbumDisplayMode == AlbumDisplayMode.AssetHoverHint);
        SetChecked(_exactStreamProbeToggleMenuItems, options.EnableExactStreamProbe);
        SetChecked(_exactStreamDisplayHiddenMenuItems, options.ExactStreamDisplayMode == ExactStreamDisplayMode.Hidden);
        SetChecked(_exactStreamDisplayTrayOnlyMenuItems, options.ExactStreamDisplayMode == ExactStreamDisplayMode.TrayOnly);
        SetChecked(_exactStreamDisplayDiscordOnlyMenuItems, options.ExactStreamDisplayMode == ExactStreamDisplayMode.DiscordOnly);
        SetChecked(_exactStreamDisplayBothMenuItems, options.ExactStreamDisplayMode == ExactStreamDisplayMode.Both);
        SetChecked(_exactStreamFormatCompactMenuItems, options.ExactStreamFormatMode == ExactStreamFormatMode.Compact);
        SetChecked(_exactStreamFormatDetailedMenuItems, options.ExactStreamFormatMode == ExactStreamFormatMode.Detailed);
    }

    private static void SetChecked(IEnumerable<ToolStripMenuItem> items, bool isChecked)
    {
        foreach (var item in items)
        {
            item.Checked = isChecked;
        }
    }
}
