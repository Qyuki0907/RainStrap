using System;
using System.Drawing;
using System.Reflection;
using System.Windows;
using Forms = System.Windows.Forms;

namespace RainStrap
{
    internal sealed partial class RainStrapWindow
    {
        private Forms.NotifyIcon launcherTray;
        private Icon launcherTrayIcon;
        private Forms.ContextMenuStrip launcherTrayMenu;
        private WindowState trayRestoreState;
        private bool hiddenInTray, trayExitRequested;

        internal bool HiddenInTray { get { return hiddenInTray; } }
        internal bool TrayIconVisible { get { return launcherTray != null && launcherTray.Visible; } }

        private void EnsureLauncherTray()
        {
            if (launcherTray != null) { launcherTray.Visible = true; return; }
            try {
                using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("rainstrap.ico"))
                using (var icon = new Icon(stream)) launcherTrayIcon = (Icon)icon.Clone();
                launcherTrayMenu = new Forms.ContextMenuStrip();
                var open = new Forms.ToolStripMenuItem();
                var exit = new Forms.ToolStripMenuItem();
                open.Click += delegate { Dispatcher.BeginInvoke(new Action(RestoreLauncherFromTray)); };
                exit.Click += delegate { Dispatcher.BeginInvoke(new Action(ExitLauncherFromTray)); };
                launcherTrayMenu.Items.Add(open);
                launcherTrayMenu.Items.Add(new Forms.ToolStripSeparator());
                launcherTrayMenu.Items.Add(exit);
                launcherTrayMenu.Opening += delegate {
                    open.Text = L10n.T("打开 Rain Strap");
                    exit.Text = L10n.T("直接退出");
                };
                launcherTray = new Forms.NotifyIcon { Text = "Rain Strap", Icon = launcherTrayIcon, ContextMenuStrip = launcherTrayMenu };
                launcherTray.MouseClick += delegate(object sender, Forms.MouseEventArgs args) {
                    if (args.Button == Forms.MouseButtons.Left) Dispatcher.BeginInvoke(new Action(RestoreLauncherFromTray));
                };
                launcherTray.Visible = true;
            }
            catch { DisposeLauncherTray(); throw; }
        }

        internal bool ExecuteCloseAction(string action)
        {
            if (action != "Minimize") return action == "Exit";
            if (hiddenInTray) return false;
            try { EnsureLauncherTray(); }
            catch (Exception error) { SetSettingsStatus("无法显示托盘图标，请重试或选择直接退出：" + error.Message); return false; }
            trayRestoreState = WindowState == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            hiddenInTray = true;
            WindowState = WindowState.Minimized;
            Hide();
            return false;
        }

        internal void RestoreLauncherFromTray()
        {
            if (closing || closeAnimating || !hiddenInTray) return;
            hiddenInTray = false;
            Show();
            WindowState = trayRestoreState;
            Activate();
            if (launcherTray != null) launcherTray.Visible = false;
            UpdateMusicVisibility();
        }

        internal void ExitLauncherFromTray()
        {
            if (closing || closeAnimating) return;
            trayExitRequested = true;
            Close();
        }

        private void DisposeLauncherTray()
        {
            if (launcherTray != null) { launcherTray.Visible = false; launcherTray.Dispose(); launcherTray = null; }
            if (launcherTrayMenu != null) { launcherTrayMenu.Dispose(); launcherTrayMenu = null; }
            if (launcherTrayIcon != null) { launcherTrayIcon.Dispose(); launcherTrayIcon = null; }
            hiddenInTray = false;
        }
    }
}
