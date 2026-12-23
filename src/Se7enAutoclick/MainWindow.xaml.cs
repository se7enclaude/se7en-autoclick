using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using Se7enAutoclick.ViewModels;
using Forms = System.Windows.Forms;

namespace Se7enAutoclick;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly Forms.NotifyIcon _tray;
    private readonly OverlayWindow _overlay;
    private bool _exiting, _trayHintShown;
    private bool _snapshotting = false; // captures de vérification (build Debug)

    /// <summary>Le modèle de la fenêtre (le gestionnaire de plantage s'en sert pour tout arrêter).</summary>
    public MainViewModel ViewModel => _vm;

    public MainWindow(bool startMinimized)
    {
        InitializeComponent();
        _vm = new MainViewModel { WindowVisible = !startMinimized };
        DataContext = _vm;
        _vm.Notify += ShowToast;

        _overlay = new OverlayWindow { DataContext = _vm };
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(MainViewModel.Busy) or nameof(MainViewModel.Status)) UpdateOverlay();
            if (e.PropertyName == nameof(MainViewModel.SelectedMacro)) RenameBox.Text = _vm.SelectedMacro?.Name ?? "";
        };
        RenameBox.Text = _vm.SelectedMacro?.Name ?? "";

        // Icône près de l'horloge
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Ouvrir se7en Autoclick", null, (_, _) => ShowFromTray());
        menu.Items.Add("Autoclic : démarrer / arrêter", null, (_, _) => _vm.ToggleClicker());
        menu.Items.Add("Lire la macro / arrêter", null, (_, _) => _vm.TogglePlayback(fromWindow: true));
        menu.Items.Add("Tout arrêter", null, (_, _) => _vm.StopAll(null));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quitter", null, (_, _) => ExitApp());
        _tray = new Forms.NotifyIcon
        {
            Text = "se7en Autoclick",
            Icon = LoadTrayIcon(),
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) ShowFromTray(); };

        // toute saisie dans la fenêtre peut changer un réglage : enregistrement différé (voir MarkDirty)
        PreviewMouseUp += (_, _) => _vm.MarkDirty();
        PreviewKeyUp += (_, _) => _vm.MarkDirty();
        PreviewMouseWheel += (_, _) => _vm.MarkDirty();
        LostKeyboardFocus += (_, _) => _vm.MarkDirty();
        IsVisibleChanged += (_, _) => UpdateVisibility();

        // navigation façon console : liseré de focus au clavier seulement, Ctrl + Tab / Ctrl + 1…3 pour les onglets
        Controls.ConsoleNav.Attach(this);
        PreviewKeyDown += OnNavKey;
        // fenêtre étroite : on range les keycaps de l'aide pour que la barre système tienne
        SizeChanged += (_, _) => TabKeys.Visibility = ActualWidth < 1180 ? Visibility.Collapsed : Visibility.Visible;

        Closing += OnClosing;
        if (startMinimized)
        {
            _trayHintShown = true;
            new WindowInteropHelper(this).EnsureHandle();
        }
        else
        {
            Show();
        }
    }

    private static System.Drawing.Icon LoadTrayIcon()
    {
        var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
        return stream != null ? new System.Drawing.Icon(stream, Forms.SystemInformation.SmallIconSize) : System.Drawing.SystemIcons.Application;
    }

    private void UpdateOverlay()
    {
        bool show = _vm.Settings.ShowOverlay && _vm.Busy;
        if (show && !_overlay.IsVisible) _overlay.ShowAtTop();
        else if (!show && _overlay.IsVisible) _overlay.Hide();
    }

    private void Overlay_Click(object sender, RoutedEventArgs e) => UpdateOverlay();

    // ---------- Fenêtre ----------

    public void ShowFromTray()
    {
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_exiting && _vm.Settings.MinimizeToTray)
        {
            e.Cancel = true;
            Hide();
            if (!_trayHintShown)
            {
                _trayHintShown = true;
                _tray.ShowBalloonTip(4000, "se7en Autoclick tourne toujours",
                    "Tes raccourcis restent actifs. Clic droit sur l'icône près de l'horloge pour quitter.", Forms.ToolTipIcon.Info);
            }
            return;
        }
        _overlay.Close();
        _tray.Visible = false;
        _tray.Dispose();
        _vm.Dispose();
        Application.Current.Shutdown();
    }

    private void ExitApp()
    {
        _exiting = true;
        Close();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdateVisibility() => _vm.WindowVisible = IsVisible && WindowState != WindowState.Minimized;

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        UpdateVisibility();
        // Sans bordure Windows, une fenêtre maximisée déborde un peu de l'écran.
        BorderThickness = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
    }

    private int _tab;

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (PageClicker == null) return;
        int tab = TabMacros.IsChecked == true ? 1 : TabSettings.IsChecked == true ? 2 : 0;
        if (tab == _tab) return;
        int dir = tab > _tab ? 1 : -1;
        _tab = tab;
        PageClicker.Visibility = tab == 0 ? Visibility.Visible : Visibility.Collapsed;
        PageMacros.Visibility = tab == 1 ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = tab == 2 ? Visibility.Visible : Visibility.Collapsed;
        // nouvel écran : glissé du côté de l'onglet choisi + fondu
        Controls.ConsoleNav.SlideIn(tab switch { 1 => PageMacros, 2 => PageSettings, _ => PageClicker }, dir);
    }

    private void SelectTab(int tab)
    {
        var target = tab switch { 1 => TabMacros, 2 => TabSettings, _ => TabClicker };
        target.IsChecked = true;
        if (Controls.ConsoleNav.GetKeyNav(this)) target.Focus();
    }

    /// <summary>Ctrl + Tab / Ctrl + Maj + Tab : onglet suivant / précédent ; Ctrl + 1, 2, 3 : onglet direct.</summary>
    private void OnNavKey(object sender, KeyEventArgs e)
    {
        if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
        switch (e.Key)
        {
            case Key.Tab:
                Controls.ConsoleNav.SetKeyNav(this, true);
                SelectTab((_tab + (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 2 : 1)) % 3);
                break;
            case Key.D1: case Key.NumPad1: SelectTab(0); break;
            case Key.D2: case Key.NumPad2: SelectTab(1); break;
            case Key.D3: case Key.NumPad3: SelectTab(2); break;
            default: return;
        }
        e.Handled = true;
    }

    // ---------- Autoclic ----------

    private async void ToggleClicker_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.ClickerRunning) { _vm.StopClicker(); return; }
        // lancé depuis la fenêtre : on la réduit et on laisse 2 s pour viser, sinon on cliquerait sur le bouton
        ShowToast($"Clics dans 2 secondes · {_vm.ClickerKey} pour arrêter");
        WindowState = WindowState.Minimized;
        await Task.Delay(2000);
        _vm.StartClicker();
    }

    private void StopAll_Click(object sender, RoutedEventArgs e) => _vm.StopAll(null);
    private void CaptureClickKey_Click(object sender, RoutedEventArgs e) => _vm.CaptureClickKey();
    private void PickPoint_Click(object sender, RoutedEventArgs e) => _vm.PickPoint(replace: _vm.Click.Position != Core.ClickPosition.Points);
    private void AddPoint_Click(object sender, RoutedEventArgs e) => _vm.PickPoint(replace: false);
    private void ClearPoints_Click(object sender, RoutedEventArgs e) => _vm.Points.Clear();

    // ---------- Macros ----------

    private void Record_Click(object sender, RoutedEventArgs e) => _vm.ToggleRecording(byClick: true);

    private void Play_Click(object sender, RoutedEventArgs e) => _vm.TogglePlayback(fromWindow: true);

    private void OpenFolder_Click(object sender, RoutedEventArgs e) => _vm.OpenMacrosFolder();

    private void RenameMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMacro is { } m && RenameBox.Text.Trim() is { Length: > 0 } name) _vm.RenameMacro(m, name);
    }

    private void RenameBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) RenameMacro_Click(sender, e);
    }

    private void DuplicateMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMacro is { } m) _vm.DuplicateMacro(m);
    }

    private void DeleteMacro_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedMacro is not { } m) return;
        if (MessageBox.Show(this, $"Supprimer la macro « {m.Name} » ?", "se7en Autoclick", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _vm.DeleteMacro(m);
    }

    private void PickConditionColor_Click(object sender, RoutedEventArgs e) => _vm.PickConditionColor();

    // ---------- Éditeur, enchaînement, anti-AFK ----------

    private void Undo_Click(object sender, RoutedEventArgs e) => _vm.Undo();
    private void TrimBefore_Click(object sender, RoutedEventArgs e) => _vm.TrimBefore();
    private void TrimAfter_Click(object sender, RoutedEventArgs e) => _vm.TrimAfter();
    private void DeleteStep_Click(object sender, RoutedEventArgs e) => _vm.DeleteStep();
    private void WaitColor_Click(object sender, RoutedEventArgs e) => _vm.InsertWaitColor(untilGone: false);
    private void WaitColorGone_Click(object sender, RoutedEventArgs e) => _vm.InsertWaitColor(untilGone: true);
    private void AddToChain_Click(object sender, RoutedEventArgs e) => _vm.AddToChain();
    private void TestAfk_Click(object sender, RoutedEventArgs e) => _vm.TestAfk();

    private void RemoveFromChain_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ChainItem c) _vm.RemoveFromChain(c);
    }

    private void ChainUp_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ChainItem c) _vm.MoveInChain(c, -1);
    }

    private void ChainDown_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ChainItem c) _vm.MoveInChain(c, +1);
    }

    /// <summary>Entrée valide un champ numérique (sinon la valeur ne part qu'en quittant le champ).</summary>
    private void Number_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is System.Windows.Controls.TextBox t)
            t.GetBindingExpression(System.Windows.Controls.TextBox.TextProperty)?.UpdateSource();
    }

    // ---------- Réglages ----------

    private void CaptureBinding_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is BindingItem b) _vm.CaptureBinding(b);
    }

    private void ClearBinding_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is BindingItem b) _vm.ClearBinding(b);
    }

    private void ResetBindings_Click(object sender, RoutedEventArgs e) => _vm.ResetBindings();

#if DEBUG
    /// <summary>Captures de chaque écran (vérification de la DA), fenêtre hors de l'écran : rien ne bouge chez l'utilisateur.</summary>
    internal async Task RunSnapshots(string dir, double width, double height)
    {
        System.IO.Directory.CreateDirectory(dir);
        _snapshotting = true;
        _tray.Visible = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -20000; Top = -20000; Width = width; Height = height;
        ShowActivated = false;
        Show();
        async Task Shot(string name)
        {
            await Task.Delay(700);
            UpdateLayout();
            var root = (FrameworkElement)Content;
            double dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(root.ActualWidth * dpi), (int)(root.ActualHeight * dpi), 96 * dpi, 96 * dpi, System.Windows.Media.PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
            enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
            using var f = System.IO.File.Create(System.IO.Path.Combine(dir, $"{name}-{(int)width}x{(int)height}.png"));
            enc.Save(f);
        }
        static T? Find<T>(DependencyObject d) where T : DependencyObject
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = System.Windows.Media.VisualTreeHelper.GetChild(d, i);
                if (c is T t) return t;
                if (Find<T>(c) is { } r) return r;
            }
            return null;
        }
        try
        {
            string[] names = ["1-autoclic", "2-macros", "3-reglages"];
            FrameworkElement[] pages = [PageClicker, PageMacros, PageSettings];
            for (int i = 0; i < 3; i++)
            {
                SelectTab(i);
                await Shot(names[i]);
                if (Find<System.Windows.Controls.ScrollViewer>(pages[i]) is { } sv && sv.ScrollableHeight > 0)
                {
                    sv.ScrollToEnd();
                    await Shot(names[i] + "-bas");
                    sv.ScrollToHome();
                }
            }
            // focus clavier façon console : Tab jusqu'au 2e onglet
            SelectTab(0);
            Controls.ConsoleNav.SetKeyNav(this, true);
            TabMacros.Focus();
            await Shot("4-focus-onglet");
            if (Find<System.Windows.Controls.Primitives.ToggleButton>(PageClicker) is { } sw) { sw.Focus(); await Shot("5-focus-interrupteur"); }
            if (Find<System.Windows.Controls.Button>(PageClicker) is { } b) { b.Focus(); await Shot("6-focus-bouton"); }
            // animation de lancement, rendue hors écran à la fin de son déroulé
            var splash = new LaunchSplash { WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
            splash.Show();
            await Task.Delay(2150);
            var sroot = (FrameworkElement)splash.Content;
            var sb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)sroot.ActualWidth, (int)sroot.ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            sb.Render(sroot);
            var se = new System.Windows.Media.Imaging.PngBitmapEncoder();
            se.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(sb));
            using (var sf = System.IO.File.Create(System.IO.Path.Combine(dir, "0-lancement.png"))) se.Save(sf);
            ShowToast("Clics dans 2 secondes · F6 pour arrêter");
            await Task.Delay(150);
            await Shot("7-toast");
        }
        finally
        {
            Environment.Exit(0); // sans rien enregistrer
        }
    }
#endif

    // ---------- Toast ----------

    private void ShowToast(string message)
    {
        ToastText.Text = message;
        var anim = new DoubleAnimationUsingKeyFrames();
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(200)), new CubicEase { EasingMode = EasingMode.EaseOut }));
        anim.KeyFrames.Add(new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3400))));
        anim.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(3700)), new CubicEase { EasingMode = EasingMode.EaseIn }));
        Toast.BeginAnimation(OpacityProperty, anim);
        if (!Controls.ConsoleNav.ReducedMotion)
            ToastShift.BeginAnimation(System.Windows.Media.TranslateTransform.YProperty,
                new DoubleAnimation(14, 0, new Duration(TimeSpan.FromMilliseconds(320))) { EasingFunction = Controls.BezierEase.Spring });
        if (!_snapshotting) _overlay.Flash(message);
    }
}
