using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace rans0m
{
    public class ConfigWindow : Window
    {
        private bool _loaded = false;

        private readonly CheckBox cb_spawnAutomatically, cb_a90, cb_crashOnDeath, cb_cmdOnDeath;
        private readonly TextBox tb_minSpawnDelay, tb_maxSpawnDelay, tb_duration, tb_cmd, tb_ransomAmount, tb_crucChance, tb_honeyChance;
        private readonly RadioButton rb_userFolderMode, rb_drawerMode;

        public ConfigWindow()
        {
            Title = "Configuration";
            Width = 286;
            Height = 560;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            Grid g = new Grid
            {
                Background = Ui.Vertical(("#FF230062", 0), ("#FF30005B", 0.283), ("#FFB5A87B", 1)),
            };

            Image starlight = Ui.Place(Ui.Img("Starlight.png"), 10, 10, 107, 110);
            starlight.RenderTransform = new RotateTransform(7.721);
            g.Children.Add(starlight);
            Image face = Ui.Place(Ui.Img("ransom_idle.png"), 44, 46, 45, 44);
            face.RenderTransform = new RotateTransform(-13.004);
            g.Children.Add(face);

            g.Children.Add(Ui.Place(new TextBlock
            {
                Text = "Ransom's Configuration",
                TextWrapping = TextWrapping.Wrap,
                FontWeight = FontWeight.Bold,
                FontFamily = Ui.Fancy,
                FontSize = 25,
                Foreground = Ui.Vertical(("#FFFEDF77", 0), ("#FEFEE17F", 0.398), ("#FFFFF2C6", 0.5), ("#FFFFFFFF", 1)),
            }, 118, 34, 164, 68));

            // ---- Behavior ----
            Group(g, "Behavior", 13, 118, 259, 136);
            cb_spawnAutomatically = Check(g, "Spawn Automatically", 23, 138);
            cb_a90 = Check(g, "A-90 Mode", 161, 138);
            Label(g, "Minimum Delay", 23, 160);
            tb_minSpawnDelay = Ui.NumericOnly(Text(g, 23, 177, 115, 6));
            Label(g, "Maximum Delay", 147, 160);
            tb_maxSpawnDelay = Ui.NumericOnly(Text(g, 147, 177, 115, 6));
            Label(g, "Ransom Duration", 23, 206);
            tb_duration = Ui.NumericOnly(Text(g, 23, 223, 115, 5));

            Button btn_spawn = Ui.Place(new Button
            {
                Content = "Spawn Manually",
                Background = Brushes.White,
                Foreground = Brushes.Black,
                FontSize = 12,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            }, 147, 223, 115, 24);
            btn_spawn.Click += btn_spawn_Click;
            g.Children.Add(btn_spawn);

            // ---- Death ----
            Group(g, "Death Consequences", 13, 258, 259, 92);
            cb_crashOnDeath = Check(g, "Shut down on death", 23, 276);
            cb_cmdOnDeath = Check(g, "Custom command on death", 23, 297);
            tb_cmd = Text(g, 23, 320, 242, 500);

            // ---- Items ----
            Group(g, "Items", 13, 354, 259, 150);
            rb_userFolderMode = Radio(g, "Spawns in your own folders", 23, 372);
            rb_drawerMode = Radio(g, "Spawns in \"drawers\"", 23, 392);
            Label(g, "Ransom Amount", 23, 414);
            tb_ransomAmount = Ui.NumericOnly(Text(g, 23, 431, 242, 7));
            Label(g, "Crucifix Chance", 23, 458);
            tb_crucChance = Ui.NumericOnly(Text(g, 23, 475, 115, 5));
            Label(g, "Honeypot Chance", 147, 458);
            tb_honeyChance = Ui.NumericOnly(Text(g, 147, 475, 115, 5));

            g.Children.Add(Ui.Place(new TextBlock
            {
                Text = "Made by Ixar  ·  Linux port",
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                FontFamily = Ui.Fancy,
                TextAlignment = TextAlignment.Center,
                Foreground = Ui.Vertical(("#FF4200FF", 0), ("#FE942EFF", 0.398), ("#FF611BFF", 0.5), ("#FF000000", 1)),
            }, 10, 520, 262, 24));

            Content = g;

            foreach (CheckBox cb in new[] { cb_spawnAutomatically, cb_a90, cb_crashOnDeath, cb_cmdOnDeath })
                cb.IsCheckedChanged += (_, _) => FieldUpdated();
            foreach (RadioButton rb in new[] { rb_userFolderMode, rb_drawerMode })
                rb.IsCheckedChanged += (_, _) => FieldUpdated();
            foreach (TextBox tb in new[] { tb_minSpawnDelay, tb_maxSpawnDelay, tb_duration, tb_cmd, tb_ransomAmount, tb_crucChance, tb_honeyChance })
                tb.TextChanged += (_, _) => FieldUpdated();

            Opened += Window_Loaded;
        }

        // ---- tiny layout helpers ----

        private static void Group(Grid g, string header, double x, double y, double w, double h)
        {
            g.Children.Add(Ui.Place(new Border
            {
                BorderBrush = Ui.Hex("#80FFFFFF"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
            }, x, y + 8, w, h - 8));
            g.Children.Add(Ui.Place(new TextBlock { Text = header, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeight.SemiBold }, x + 8, y - 2));
        }

        private static void Label(Grid g, string text, double x, double y) =>
            g.Children.Add(Ui.Place(new TextBlock { Text = text, Foreground = Brushes.White, FontSize = 12 }, x, y));

        private static CheckBox Check(Grid g, string text, double x, double y)
        {
            CheckBox cb = Ui.Place(new CheckBox { Content = text, Foreground = Brushes.White, FontSize = 12, Padding = new Thickness(4, 0, 0, 0) }, x, y);
            g.Children.Add(cb);
            return cb;
        }

        private static RadioButton Radio(Grid g, string text, double x, double y)
        {
            RadioButton rb = Ui.Place(new RadioButton { Content = text, GroupName = "CoinsMode", Foreground = Brushes.White, FontSize = 12, Padding = new Thickness(4, 0, 0, 0) }, x, y);
            g.Children.Add(rb);
            return rb;
        }

        private static TextBox Text(Grid g, double x, double y, double w, int maxLength)
        {
            TextBox tb = Ui.Place(new TextBox
            {
                MaxLength = maxLength,
                AcceptsReturn = false,
                FontSize = 12,
                Padding = new Thickness(3, 1),
                MinHeight = 0,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            }, x, y, w, 22);
            g.Children.Add(tb);
            return tb;
        }

        // ---- logic (same as the WPF version) ----

        private void Window_Loaded(object? sender, EventArgs e)
        {
            cb_spawnAutomatically.IsChecked = Config.SpawnAutomatically;
            cb_a90.IsChecked = Config.a90Mode;
            tb_minSpawnDelay.Text = Config.MinSpawnDelay.ToString();
            tb_maxSpawnDelay.Text = Config.MaxSpawnDelay.ToString();
            tb_duration.Text = Config.InfectionDuration.ToString();

            cb_crashOnDeath.IsChecked = Config.CrashOnDeath;
            cb_cmdOnDeath.IsChecked = Config.ExecCMDOnDeath;
            tb_cmd.Text = Config.CMDOnDeath;

            rb_userFolderMode.IsChecked = !Config.UseDrawerMode;
            rb_drawerMode.IsChecked = Config.UseDrawerMode;
            tb_ransomAmount.Text = Config.RansomAmount.ToString();

            tb_cmd.IsEnabled = cb_cmdOnDeath.IsChecked ?? false;
            tb_minSpawnDelay.IsEnabled = cb_spawnAutomatically.IsChecked ?? false;
            tb_maxSpawnDelay.IsEnabled = cb_spawnAutomatically.IsChecked ?? false;
            tb_crucChance.Text = Config.CrucChance.ToString();
            tb_honeyChance.Text = Config.HoneypotChance.ToString();

            _loaded = true;
            // First run: write the defaults so the config window doesn't pop up again next time
            if (!Config.ConfigExists()) FieldUpdated();
        }

        private void FieldUpdated()
        {
            if (!_loaded) return;

            tb_cmd.IsEnabled = cb_cmdOnDeath.IsChecked ?? false;
            tb_minSpawnDelay.IsEnabled = cb_spawnAutomatically.IsChecked ?? false;
            tb_maxSpawnDelay.IsEnabled = cb_spawnAutomatically.IsChecked ?? false;

            (bool, int, int) spawnBefore = (Config.SpawnAutomatically, Config.MinSpawnDelay, Config.MaxSpawnDelay);
            Config.SpawnAutomatically = cb_spawnAutomatically.IsChecked ?? false;
            Config.a90Mode = cb_a90.IsChecked ?? false;
            Config.MinSpawnDelay = ParseClamped(tb_minSpawnDelay.Text, Config.MinSpawnDelay, 0, 86400);
            Config.MaxSpawnDelay = ParseClamped(tb_maxSpawnDelay.Text, Config.MaxSpawnDelay, 0, 86400);
            Config.InfectionDuration = ParseClamped(tb_duration.Text, Config.InfectionDuration, 5, 86400);

            Config.CrashOnDeath = cb_crashOnDeath.IsChecked ?? false;
            Config.ExecCMDOnDeath = cb_cmdOnDeath.IsChecked ?? false;
            Config.CMDOnDeath = tb_cmd.Text ?? "";

            Config.UseDrawerMode = rb_drawerMode.IsChecked ?? false;
            Config.RansomAmount = ParseClamped(tb_ransomAmount.Text, Config.RansomAmount, 1, 1000000);
            Config.CrucChance = ParseClamped(tb_crucChance.Text, Config.CrucChance, 0, 100);
            Config.HoneypotChance = ParseClamped(tb_honeyChance.Text, Config.HoneypotChance, 0, 100);

            try { Config.SaveConfig(); } catch (Exception ex) { Log.Write("couldn't save config: " + ex.Message); }

            // New spawn settings take effect right away instead of after the old countdown
            if (spawnBefore != (Config.SpawnAutomatically, Config.MinSpawnDelay, Config.MaxSpawnDelay))
                Global.overlayWindow?.ConfigChanged();
        }

        private static int ParseClamped(string? text, int fallback, int min, int max)
        {
            int value = Int32.TryParse(text, out int parsed) ? parsed : fallback;
            return Math.Clamp(value, min, max);
        }

        private void btn_spawn_Click(object? sender, RoutedEventArgs e)
        {
            if (Global.overlayWindow == null) return;
            _ = Global.overlayWindow.SpawnRansom();
            // Cuts the current spawn delay
            Global.overlayWindow.RetriggerSpawnLoop();
        }
    }
}
