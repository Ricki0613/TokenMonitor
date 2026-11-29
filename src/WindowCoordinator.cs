using System;
using System.Windows;

namespace TokenMonitor {
    internal static class WindowCoordinator {
        public static void InitializeWindows(MonitorApp app, Action queueSave) {
            var prefs = app.Prefs;
            app.Main = new MainView(app);
            app.MainWindow = app.Main;
            if (!app.IsSmoke && !string.IsNullOrEmpty(LocalStorage.Notice))
                app.Main.Subtitle.Text = "本机配置需要处理，请打开设置查看";

            app.Gpt = new CompactView("ChatGPT", 0, () => app.RefreshGpt(true), () => app.Main.GptSwitch.IsChecked = false);
            app.Deep = new CompactView("DeepSeek", 1, () => app.RefreshDeep(true), () => app.Main.DeepSwitch.IsChecked = false);
            app.OpenAi = new CompactView("OpenAI API", 2, () => app.RefreshOpenAi(true), () => app.Main.OpenAiSwitch.IsChecked = false);
            app.KimiWindow = new CompactView("Kimi 订阅", 3, () => app.UpdateKUsage(), () => app.SetKimiVisible(false, false));
            app.KimiApiWindow = new CompactView("Kimi API", 4, () => app.UpdateKBalance(), () => app.SetKimiVisible(false, true));

            foreach (var floating in new[] { app.Gpt, app.Deep, app.OpenAi, app.KimiWindow, app.KimiApiWindow })
                floating.ConfigureMenu(app);

            app.Gpt.SwitchDisplay = () => app.SetOrbMode(true);
            app.KimiWindow.SwitchDisplay = () => app.SetKimiOrbMode(true);

            app.Orb = new OrbView(app);
            app.Orb.Place();
            app.Orb.LocationChanged += (s, a) => queueSave();

            app.KimiOrb = new OrbView(app, true);
            app.KimiOrb.Place();
            app.KimiOrb.LocationChanged += (s, a) => queueSave();

            ApplyFloatOpacity(app, prefs.FloatOpacity, false);

            app.KimiWindow.GeometryChanged += queueSave;
            app.KimiApiWindow.GeometryChanged += queueSave;
            app.KimiWindow.LocationChanged += (s, a) => queueSave();
            app.KimiApiWindow.LocationChanged += (s, a) => queueSave();

            app.OpenAi.RestoreSize(prefs.OpenAiWidth, prefs.OpenAiHeight, prefs.OpenAiAutoHeight);
            app.Gpt.RestoreSize(prefs.GptWidth, prefs.GptHeight, prefs.GptAutoHeight);
            app.Deep.RestoreSize(prefs.DeepWidth, prefs.DeepHeight, prefs.DeepAutoHeight);

            app.Main.FitHeight();
            app.Gpt.FitHeight();
            app.Deep.FitHeight();
            app.OpenAi.FitHeight();

            var area = SystemParameters.WorkArea;
            app.Main.Place(prefs.MainX, prefs.MainY, area.Left + 40, area.Top + 65);
            app.Gpt.Place(prefs.GptX, prefs.GptY, Math.Max(area.Left, area.Right - 390), area.Top + 30);
            bool stack = area.Height >= app.Gpt.Height + app.Deep.Height + 50;
            app.Deep.Place(prefs.DeepX, prefs.DeepY, Math.Max(area.Left, area.Right - 390 - (stack ? 0 : 370)), stack ? area.Top + app.Gpt.Height + 35 : area.Top + 30);
            app.OpenAi.Place(prefs.OpenAiX, prefs.OpenAiY, Math.Max(area.Left, area.Right - 770), area.Top + 30);
            app.KimiWindow.Place(prefs.KimiX, prefs.KimiY, area.Right - 250, area.Top + 220);
            app.KimiApiWindow.Place(prefs.KimiApiX, prefs.KimiApiY, area.Right - 250, area.Top + 340);

            if (prefs.KimiFloat) { if (prefs.KimiOrbMode) app.KimiOrb.Show(); else app.KimiWindow.Show(); }
            if (prefs.KimiApiFloat) app.KimiApiWindow.Show();
            app.Main.Show();
            if (prefs.Gpt) { if (prefs.OrbMode) app.Orb.Show(); else app.Gpt.Show(); }
            if (prefs.Deep) app.Deep.Show();
            if (prefs.OpenAi) app.OpenAi.Show();

            app.Main.LocationChanged += (s, a) => queueSave();
            app.Gpt.LocationChanged += (s, a) => queueSave();
            app.Deep.LocationChanged += (s, a) => queueSave();
            app.Gpt.GeometryChanged += queueSave;
            app.Deep.GeometryChanged += queueSave;
            app.OpenAi.LocationChanged += (s, a) => queueSave();
            app.OpenAi.GeometryChanged += queueSave;
        }

        public static void ApplyFloatOpacity(MonitorApp app, int percent, bool queueSave = true) {
            app.Prefs.FloatOpacity = Math.Max(0, Math.Min(100, percent));
            double opacity = 0.45 + 0.55 * app.Prefs.FloatOpacity / 100.0;
            foreach (var window in new[] { app.Gpt, app.Deep, app.OpenAi, app.KimiWindow, app.KimiApiWindow })
                window.Opacity = opacity;
            if (app.Orb != null) app.Orb.Opacity = opacity;
            if (app.KimiOrb != null) app.KimiOrb.Opacity = opacity;
            if (queueSave) app.QueueSave();
        }

        public static void CaptureGeometry(MonitorApp app) {
            var prefs = app.Prefs;
            prefs.KimiX = app.KimiWindow.Left; prefs.KimiY = app.KimiWindow.Top; prefs.KimiWidth = app.KimiWindow.Width;
            prefs.KimiApiX = app.KimiApiWindow.Left; prefs.KimiApiY = app.KimiApiWindow.Top; prefs.KimiApiWidth = app.KimiApiWindow.Width;
            prefs.KimiOrbX = app.KimiOrb.Left; prefs.KimiOrbY = app.KimiOrb.Top;
            prefs.OrbX = app.Orb.Left; prefs.OrbY = app.Orb.Top;
            prefs.MainX = app.Main.WindowState == WindowState.Normal ? app.Main.Left : app.Main.RestoreBounds.Left;
            prefs.MainY = app.Main.WindowState == WindowState.Normal ? app.Main.Top : app.Main.RestoreBounds.Top;
            prefs.GptX = app.Gpt.Left; prefs.GptY = app.Gpt.Top;
            prefs.DeepX = app.Deep.Left; prefs.DeepY = app.Deep.Top;
            prefs.GptWidth = app.Gpt.Width; prefs.GptHeight = app.Gpt.Height; prefs.GptAutoHeight = app.Gpt.AutoHeight;
            prefs.DeepWidth = app.Deep.Width; prefs.DeepHeight = app.Deep.Height; prefs.DeepAutoHeight = app.Deep.AutoHeight;
            prefs.OpenAiX = app.OpenAi.Left; prefs.OpenAiY = app.OpenAi.Top;
            prefs.OpenAiWidth = app.OpenAi.Width; prefs.OpenAiHeight = app.OpenAi.Height; prefs.OpenAiAutoHeight = app.OpenAi.AutoHeight;
        }
    }
}
