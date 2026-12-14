using System.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace Gr1msGamma.App.Services;

/// <summary>
/// The notification-area icon. A click (left or right) opens the quick-controls panel; a double-click opens the window.
/// </summary>
internal sealed class TrayIconService : IDisposable
{
    public static readonly Uri IconUri = new("pack://application:,,,/Gr1msGamma;component/Assets/app.ico");

    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;

    public TrayIconService()
    {
        using (var stream = Application.GetResourceStream(IconUri)!.Stream)
        {
            _image = new Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize);
        }

        _icon = new Forms.NotifyIcon { Icon = _image, Text = AppInfo.Name };
        _icon.MouseClick += (_, e) =>
        {
            if (e.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
            {
                Clicked?.Invoke();
            }
        };
        _icon.MouseDoubleClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left)
            {
                OpenRequested?.Invoke();
            }
        };
        _icon.BalloonTipClicked += (_, _) => OpenRequested?.Invoke();
    }

    /// <summary>Open or close the quick-controls panel.</summary>
    public event Action? Clicked;

    public event Action? OpenRequested;

    public void Show() => _icon.Visible = true;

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
        _icon.Dispose();
        _image.Dispose();
    }
}
