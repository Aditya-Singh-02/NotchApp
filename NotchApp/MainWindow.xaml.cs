using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Application = System.Windows.Application;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;

namespace NotchApp
{
    public partial class MainWindow : Window
    {
        private const double CollapsedWidth = 210;
        private const double CollapsedHeight = 32;
        private const double ExpandedWidth = 460;
        private const double ExpandedHeight = 148;

        private bool _isExpanded = false;
        private bool _manuallyHidden = false;
        private bool _hasActiveMedia = false;

        private readonly DispatcherTimer _collapseTimer;
        private readonly DispatcherTimer _systemTimer;
        private readonly MediaService _mediaService = new();
        private Forms.NotifyIcon? _trayIcon;

        public MainWindow()
        {
            InitializeComponent();

            _collapseTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
            _collapseTimer.Tick += (s, e) =>
            {
                _collapseTimer.Stop();
                SetExpanded(false);
            };

            _systemTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _systemTimer.Tick += SystemTimer_Tick;
            _systemTimer.Start();

            SetupTrayIcon();
        }

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
            Top = 0;

            var hwnd = new WindowInteropHelper(this).Handle;
            int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, exStyle | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

            UpdateClock();

            _mediaService.MediaUpdated += OnMediaUpdated;
            await _mediaService.InitializeAsync();
        }

        private void OnMediaUpdated(MediaInfo info)
        {
            Dispatcher.Invoke(() =>
            {
                _hasActiveMedia = info.HasMedia;

                if (info.HasMedia)
                {
                    SongTitleText.Text = info.Title;
                    SongArtistText.Text = string.IsNullOrWhiteSpace(info.Artist) ? "Unknown Artist" : info.Artist;
                    PlayPauseBtn.Content = info.IsPlaying ? "⏸" : "▶";
                    CollapsedText.Text = info.Title;

                    AlbumArtBrush.ImageSource = info.Thumbnail;
                    MiniArtBrush.ImageSource = info.Thumbnail;
                    MiniArtBorder.Visibility = info.Thumbnail != null ? Visibility.Visible : Visibility.Collapsed;
                    IdleDot.Visibility = info.Thumbnail != null ? Visibility.Collapsed : Visibility.Visible;
                }
                else
                {
                    SongTitleText.Text = "Nothing Playing";
                    SongArtistText.Text = "Play music in Spotify or Chrome";
                    PlayPauseBtn.Content = "▶";
                    AlbumArtBrush.ImageSource = null;
                    MiniArtBorder.Visibility = Visibility.Collapsed;
                    IdleDot.Visibility = Visibility.Visible;
                    UpdateClock();
                }
            });
        }

        private async void Prev_Click(object sender, RoutedEventArgs e) => await _mediaService.PreviousAsync();
        private async void PlayPause_Click(object sender, RoutedEventArgs e) => await _mediaService.PlayPauseAsync();
        private async void Next_Click(object sender, RoutedEventArgs e) => await _mediaService.NextAsync();

        private void Notch_MouseEnter(object sender, MouseEventArgs e)
        {
            _collapseTimer.Stop();
            SetExpanded(true);
        }

        private void Notch_MouseLeave(object sender, MouseEventArgs e)
        {
            _collapseTimer.Start();
        }

        private void SetExpanded(bool expand)
        {
            if (_isExpanded == expand) return;
            _isExpanded = expand;

            var duration = TimeSpan.FromMilliseconds(expand ? 240 : 190);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

            NotchBorder.BeginAnimation(WidthProperty, new DoubleAnimation(expand ? ExpandedWidth : CollapsedWidth, duration) { EasingFunction = ease });
            NotchBorder.BeginAnimation(HeightProperty, new DoubleAnimation(expand ? ExpandedHeight : CollapsedHeight, duration) { EasingFunction = ease });

            CollapsedView.BeginAnimation(OpacityProperty, new DoubleAnimation(expand ? 0 : 1, TimeSpan.FromMilliseconds(120)));
            ExpandedView.BeginAnimation(OpacityProperty, new DoubleAnimation(expand ? 1 : 0, TimeSpan.FromMilliseconds(160)));
            ExpandedView.IsHitTestVisible = expand;
        }

        private void SystemTimer_Tick(object? sender, EventArgs e)
        {
            if (!_hasActiveMedia) UpdateClock();

            if (_manuallyHidden) return;

            bool fullscreen = IsForegroundFullscreen();
            if (fullscreen && Visibility == Visibility.Visible)
                Visibility = Visibility.Hidden;
            else if (!fullscreen && Visibility != Visibility.Visible)
                Visibility = Visibility.Visible;
        }

        private void UpdateClock()
        {
            CollapsedText.Text = DateTime.Now.ToString("h:mm tt");
        }

        private void SetupTrayIcon()
        {
            _trayIcon = new Forms.NotifyIcon
            {
                Icon = System.Drawing.SystemIcons.Application,
                Visible = true,
                Text = "NotchApp"
            };

            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Toggle Notch", null, (s, e) =>
            {
                _manuallyHidden = !_manuallyHidden;
                Visibility = _manuallyHidden ? Visibility.Hidden : Visibility.Visible;
            });
            menu.Items.Add("Exit", null, (s, e) =>
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                Application.Current.Shutdown();
            });

            _trayIcon.ContextMenuStrip = menu;
        }

        private bool IsForegroundFullscreen()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero) return false;

            var ownHwnd = new WindowInteropHelper(this).Handle;
            if (fg == ownHwnd) return false;

            var className = new StringBuilder(256);
            GetClassName(fg, className, className.Capacity);
            string cls = className.ToString();
            if (cls == "Progman" || cls == "WorkerW" || cls == "Shell_TrayWnd")
                return false;

            if (!GetWindowRect(fg, out RECT rect)) return false;

            int screenW = GetSystemMetrics(SM_CXSCREEN);
            int screenH = GetSystemMetrics(SM_CYSCREEN);

            return rect.Left <= 0 && rect.Top <= 0 && rect.Right >= screenW && rect.Bottom >= screenH;
        }

        #region Win32 Interop
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int SM_CXSCREEN = 0;
        private const int SM_CYSCREEN = 1;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
        }

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
        #endregion
    }
}