using Crom.Common;
using Crom.Configuration;
using Crom.Services;
using Crom.UI;

namespace Crom.App;

/// <summary>
/// Hosts the system tray application lifecycle:
/// - creates tray icon and menu
/// - starts/stops the webhook relay service
/// - opens configuration UI
/// - persists "start with Windows" setting
/// </summary>
public sealed class TrayAppContext : ApplicationContext
{
    private readonly HttpClient _httpClient = new();
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _startupToggleMenuItem;

    private WebhookRelayService? _relayService;
    private bool _isDisposed;

    public TrayAppContext()
    {
        _startupToggleMenuItem = new ToolStripMenuItem("Start with Windows")
        {
            CheckOnClick = true,
            Checked = StartupManager.IsStartupEnabled,
        };

        _trayIcon = new NotifyIcon
        {
            Icon = LoadAppIcon(),
            ContextMenuStrip = CreateTrayMenu(),
            Visible = true,
            Text = "Chat Relay Of Mortals",
        };

        _trayIcon.MouseClick += OnTrayIconMouseClick;

        StartRelayFromConfiguration();
        Logger.Log("Tray context initialized.");
    }

    /// <summary>
    /// Builds the tray context menu and wires event handlers.
    /// </summary>
    private ContextMenuStrip CreateTrayMenu()
    {
        var menu = new ContextMenuStrip();

        menu.Items.Add("Configure", null, OpenConfiguration);
        menu.Items.Add("Reload", null, ReloadRelay);
        menu.Items.Add(new ToolStripSeparator());

        _startupToggleMenuItem.Click += OnStartupToggleClicked;
        menu.Items.Add(_startupToggleMenuItem);

        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, ExitApplication);

        return menu;
    }

    /// <summary>
    /// Reads runtime config and starts relay if configuration is valid.
    /// </summary>
    private void StartRelayFromConfiguration()
    {
        string configPath = ConfigPaths.GetRuntimeConfigPath();

        if (!DefaultConfigWriter.EnsureExists(configPath))
        {
            ShowErrorAndExit(
                "Failed to create the runtime config file. See app.log for details.",
                "CROM Configuration Error"
            );
            return;
        }

        try
        {
            AppConfig config = AppConfig.Load(configPath);

            if (!config.IsConfigured)
            {
                Logger.Log("Relay not started: listener URL or webhook list is missing.");
                return;
            }

            _relayService = new WebhookRelayService(
                config.ListenUrl,
                config.DiscordWebhooks,
                config.NameColors,
                config.SenderWebhooks,
                _httpClient
            );

            if (!_relayService.Start())
            {
                MessageBox.Show(
                    "The relay failed to start. See app.log for details.",
                    "CROM Startup Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error
                );
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"Failed to load runtime configuration: {ex}");
            ShowErrorAndExit(
                "Failed to load the runtime configuration. See app.log for details.",
                "CROM Configuration Error"
            );
        }
    }

    /// <summary>
    /// Rebuilds relay service from current config.
    /// </summary>
    private void ReloadRelay(object? sender, EventArgs e)
    {
        Logger.Log("Reload requested from tray menu.");

        _relayService?.Dispose();
        _relayService = null;

        StartRelayFromConfiguration();
    }

    /// <summary>
    /// Opens config editor; if saved, reloads relay with new settings.
    /// </summary>
    private void OpenConfiguration(object? sender, EventArgs e)
    {
        string configPath = ConfigPaths.GetRuntimeConfigPath();

        using var editor = new ConfigEditorForm(configPath, _relayService?.MessageQueue);
        if (editor.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        Logger.Log("Configuration saved. Reloading relay.");
        ReloadRelay(sender, EventArgs.Empty);
    }

    /// <summary>
    /// Handles "Start with Windows" toggle:
    /// 1) update registry
    /// 2) persist value in config
    /// If registry update fails, UI toggle is reverted.
    /// </summary>
    private void OnStartupToggleClicked(object? sender, EventArgs e)
    {
        bool shouldEnableStartup = _startupToggleMenuItem.Checked;

        if (!StartupManager.SetStartupEnabled(shouldEnableStartup))
        {
            _startupToggleMenuItem.Checked = !shouldEnableStartup;

            MessageBox.Show(
                "Failed to update Windows startup setting. See app.log for details.",
                "CROM Startup Settings",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning
            );
            return;
        }

        string configPath = ConfigPaths.GetRuntimeConfigPath();
        bool persisted = ConfigurationUpdater.UpdateStartupSetting(configPath, shouldEnableStartup);

        if (persisted)
        {
            Logger.Log($"Startup toggle set to {shouldEnableStartup}");
        }
        else
        {
            Logger.Log("Startup changed in registry, but failed to persist in configuration.");
        }
    }

    /// <summary>
    /// Left-click opens configuration quickly.
    /// </summary>
    private void OnTrayIconMouseClick(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            OpenConfiguration(sender, EventArgs.Empty);
        }
    }

    private void ExitApplication(object? sender, EventArgs e)
    {
        Logger.Log("Exit requested from tray menu.");
        DisposeResources();
        ExitThread();
    }

    protected override void ExitThreadCore()
    {
        DisposeResources();
        base.ExitThreadCore();
    }

    /// <summary>
    /// Releases all resources once (idempotent).
    /// </summary>
    private void DisposeResources()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        _relayService?.Dispose();
        _relayService = null;

        _trayIcon.MouseClick -= OnTrayIconMouseClick;
        _startupToggleMenuItem.Click -= OnStartupToggleClicked;

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _httpClient.Dispose();
    }

    private static Icon LoadAppIcon()
    {
        Icon? extractedIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        return extractedIcon is not null ? (Icon)extractedIcon.Clone() : SystemIcons.Application;
    }

    private void ShowErrorAndExit(string message, string caption)
    {
        MessageBox.Show(message, caption, MessageBoxButtons.OK, MessageBoxIcon.Error);
        ExitThread();
    }
}
