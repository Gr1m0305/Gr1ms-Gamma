using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.Services;

/// <summary>
/// The notification-area icon: open the window, effects on/off, pick a preset of the profile in use, quit.
/// Double-click opens the window.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    public static readonly Uri IconUri = new("pack://application:,,,/Gr1msGamma;component/Assets/app.ico");

    private readonly Forms.NotifyIcon _icon;
    private readonly Forms.ToolStripMenuItem _effects;
    private readonly Forms.ToolStripMenuItem _presets;
    private readonly Drawing.Icon _image;

    public TrayIconService()
    {
        using (var stream = Application.GetResourceStream(IconUri)!.Stream)
        {
            _image = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        var menu = new Forms.ContextMenuStrip();
        var open = new Forms.ToolStripMenuItem($"Open {AppInfo.Name}", null, (_, _) => OpenRequested?.Invoke())
        {
            Font = new Drawing.Font(menu.Font, Drawing.FontStyle.Bold),
        };
        _effects = new Forms.ToolStripMenuItem("Effects on", null, (_, _) => ToggleRequested?.Invoke());
        _presets = new Forms.ToolStripMenuItem("Preset");
        menu.Items.Add(open);
        menu.Items.Add(_effects);
        menu.Items.Add(_presets);
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add(new Forms.ToolStripMenuItem("Quit", null, (_, _) => QuitRequested?.Invoke()));
        menu.Opening += (_, _) => MenuOpening?.Invoke();

        _icon = new Forms.NotifyIcon { Icon = _image, Text = AppInfo.Name, ContextMenuStrip = menu };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke();
            }
        };
        _icon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke();
    }

    public event Action? OpenRequested;

    public event Action? ToggleRequested;

    public event Action<int>? PresetChosen;

    public event Action? QuitRequested;

    /// <summary>Raised just before the menu opens, so it can be refreshed with <see cref="SetMenu"/>.</summary>
    public event Action? MenuOpening;

    public void Show() => _icon.Visible = true;

    /// <param name="profileName">The profile in use; its presets are listed with the active one ticked.</param>
    public void SetMenu(bool effectsOn, string toggleHotkey, string profileName, IReadOnlyList<string> presets, int active)
    {
        _effects.Checked = effectsOn;
        _effects.ShortcutKeyDisplayString = toggleHotkey;
        _presets.Text = $"Preset ({profileName})";
        _presets.DropDownItems.Clear();
        for (var i = 0; i < presets.Count; i++)
        {
            var index = i;
            _presets.DropDownItems.Add(new Forms.ToolStripMenuItem(presets[i], null, (_, _) => PresetChosen?.Invoke(index)) { Checked = i == active });
        }
    }

    /// <summary>The hover text (Windows allows up to 127 characters).</summary>
    public void SetStatus(string status)
    {
        var text = $"{AppInfo.Name} · {status}";
        _icon.Text = text.Length > 127 ? text[..127] : text;
    }

    public void Notify(string title, string text) => _icon.ShowBalloonTip(6000, title, text, Forms.ToolTipIcon.Info);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.ContextMenuStrip?.Dispose();
        _icon.Dispose();
        _image.Dispose();
    }
}
