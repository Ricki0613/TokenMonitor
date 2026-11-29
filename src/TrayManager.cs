using System;
using System.IO;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace TokenMonitor {
    internal sealed class TrayManager : IDisposable {
        Forms.NotifyIcon tray;
        public event EventHandler BalloonTipClicked;

        public void Initialize(MonitorApp app, Dispatcher dispatcher) {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("打开控制面板", null, (s, e) => dispatcher.Invoke(new Action(app.ShowControl)));
            menu.Items.Add("显示 / 隐藏 GPT", null, (s, e) => dispatcher.Invoke(new Action(() => app.Main.GptSwitch.IsChecked = !app.Prefs.Gpt)));
            menu.Items.Add("显示 / 隐藏 DeepSeek", null, (s, e) => dispatcher.Invoke(new Action(() => app.Main.DeepSwitch.IsChecked = !app.Prefs.Deep)));
            menu.Items.Add("显示 / 隐藏 Kimi 订阅", null, (s, e) => dispatcher.Invoke(new Action(() => app.SetKimiVisible(!app.Prefs.KimiFloat, false))));
            menu.Items.Add("显示 / 隐藏 Kimi API", null, (s, e) => dispatcher.Invoke(new Action(() => app.SetKimiVisible(!app.Prefs.KimiApiFloat, true))));
            menu.Items.Add("显示 / 隐藏 OpenAI API", null, (s, e) => dispatcher.Invoke(new Action(() => app.Main.OpenAiSwitch.IsChecked = !app.Prefs.OpenAi)));
            menu.Items.Add("检查更新", null, (s, e) => dispatcher.Invoke(new Action(async () => {
                app.ShowControl();
                app.Main.OpenSettings("关于软件");
                await app.CheckUpdates(true);
            })));
            menu.Items.Add("刷新用量", null, (s, e) => dispatcher.Invoke(new Action(async () => await app.RefreshAll(true))));
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => dispatcher.Invoke(new Action(app.Quit)));

            tray = new Forms.NotifyIcon {
                Text = "Token Monitor · ChatGPT / DeepSeek / Kimi / OpenAI",
                Icon = new System.Drawing.Icon(Path.Combine(Paths.Root, "TokenMonitor.ico")),
                Visible = true,
                ContextMenuStrip = menu
            };
            tray.DoubleClick += (s, e) => dispatcher.Invoke(new Action(app.ShowControl));
            tray.BalloonTipClicked += (s, e) => { var handler = BalloonTipClicked; if (handler != null) handler(this, e); };
        }

        public void ShowWarning(string title, string message) {
            ShowBalloonTip(6000, title, message, Forms.ToolTipIcon.Warning);
        }

        public void ShowBalloonTip(int timeout, string title, string text, Forms.ToolTipIcon icon) {
            if (tray != null) tray.ShowBalloonTip(timeout, title, text, icon);
        }

        public void Dispose() {
            if (tray != null) {
                tray.Visible = false;
                tray.Dispose();
                tray = null;
            }
        }
    }
}
