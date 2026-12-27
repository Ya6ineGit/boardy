using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Boardy.Models;

namespace Boardy.Controls;

public partial class VideoBoardControl : UserControl
{
    private static readonly Geometry PlayGeom = Geometry.Parse("M6,4 L20,12 L6,20 Z");
    private static readonly Geometry PauseGeom = Geometry.Parse("M6,4 H10 V20 H6 Z M14,4 H18 V20 H14 Z");
    private static readonly Geometry SoundOnGeom = Geometry.Parse("M11,5 L6,9 H2 V15 H6 L11,19 Z M15.5,8.5 A5,5 0 0 1 15.5,15.5 M18.5,5.5 A9,9 0 0 1 18.5,18.5");
    private static readonly Geometry SoundOffGeom = Geometry.Parse("M11,5 L6,9 H2 V15 H6 L11,19 Z M16,9 L22,15 M22,9 L16,15");

    private readonly VideoElement _element;
    private readonly string? _sourcePath;
    private readonly DispatcherTimer _timer;
    private bool _isPlaying;
    private bool _isSeeking;
    private bool _initializing;
    private TimeSpan _duration = TimeSpan.Zero;

    public event EventHandler<string>? FullscreenRequested;

    public VideoBoardControl(VideoElement element, string? resolvedPath)
    {
        // Assign fields BEFORE InitializeComponent so XAML ValueChanged events never see null _element
        _element = element;
        _sourcePath = resolvedPath;
        _initializing = true;

        InitializeComponent();

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _timer.Tick += Timer_Tick;

        LoopBtn.IsChecked = element.Loop;
        VolumeSlider.Value = Math.Clamp(element.Volume, 0, 1);
        Player.Volume = Math.Clamp(element.Volume, 0, 1);
        Player.IsMuted = element.IsMuted;
        MuteIcon.Data = element.IsMuted ? SoundOffGeom : SoundOnGeom;
        _initializing = false;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_sourcePath) && File.Exists(_sourcePath))
        {
            try
            {
                Player.Source = new Uri(_sourcePath, UriKind.Absolute);
                Player.Play();
                _isPlaying = true;
                PlayPauseIcon.Data = PauseGeom;
                _timer.Start();
            }
            catch (Exception ex)
            {
                StatusText.Text = $"Video error: {ex.Message}";
                StatusText.Visibility = Visibility.Visible;
            }
        }
        else
        {
            StatusText.Text = "Video file not found.";
            StatusText.Visibility = Visibility.Visible;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _timer.Stop();
        try { Player.Stop(); } catch { }
    }

    public void DisposePlayer()
    {
        _timer.Stop();
        try { Player.Stop(); Player.Close(); } catch { }
    }

    private void Player_MediaOpened(object sender, RoutedEventArgs e)
    {
        StatusText.Visibility = Visibility.Collapsed;
        if (Player.NaturalDuration.HasTimeSpan)
        {
            _duration = Player.NaturalDuration.TimeSpan;
            TimelineSlider.Maximum = Math.Max(0.1, _duration.TotalSeconds);
        }
    }

    private void Player_MediaEnded(object sender, RoutedEventArgs e)
    {
        if (_element.Loop)
        {
            Player.Position = TimeSpan.Zero;
            Player.Play();
        }
        else
        {
            _isPlaying = false;
            PlayPauseIcon.Data = PlayGeom;
        }
    }

    private void Player_MediaFailed(object sender, ExceptionRoutedEventArgs e)
    {
        string detail = e.ErrorException?.Message ?? "Format unsupported by Windows codecs.";
        StatusText.Text = $"Could not play video:\n{detail}";
        StatusText.Visibility = Visibility.Visible;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_isSeeking || _duration.TotalSeconds <= 0 || TimelineSlider == null || TimeLbl == null) return;
        TimelineSlider.Value = Math.Clamp(Player.Position.TotalSeconds, 0, TimelineSlider.Maximum);
        TimeLbl.Text = $"{(int)Player.Position.TotalMinutes}:{Player.Position.Seconds:D2}";
    }

    private void PlayPause_Click(object sender, RoutedEventArgs e) => TogglePlay();

    private void Player_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2 && !string.IsNullOrEmpty(_sourcePath))
            FullscreenRequested?.Invoke(this, _sourcePath);
    }

    private void TogglePlay()
    {
        if (Player == null || PlayPauseIcon == null) return;
        if (_isPlaying)
        {
            try { Player.Pause(); } catch { }
            _isPlaying = false;
            PlayPauseIcon.Data = PlayGeom;
        }
        else
        {
            try { Player.Play(); } catch { }
            _isPlaying = true;
            PlayPauseIcon.Data = PauseGeom;
        }
    }

    private void Timeline_MouseDown(object sender, MouseButtonEventArgs e) => _isSeeking = true;

    private void Timeline_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _isSeeking = false;
        if (Player == null) return;
        try { Player.Position = TimeSpan.FromSeconds(TimelineSlider.Value); } catch { }
    }

    private void Timeline_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing || !_isSeeking || TimeLbl == null) return;
        var pos = TimeSpan.FromSeconds(e.NewValue);
        TimeLbl.Text = $"{(int)pos.TotalMinutes}:{pos.Seconds:D2}";
    }

    private void Mute_Click(object sender, RoutedEventArgs e)
    {
        if (Player == null || MuteIcon == null) return;
        _element.IsMuted = !_element.IsMuted;
        Player.IsMuted = _element.IsMuted;
        MuteIcon.Data = _element.IsMuted ? SoundOffGeom : SoundOnGeom;
    }

    private void Volume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_initializing || Player == null) return;
        _element.Volume = e.NewValue;
        Player.Volume = e.NewValue;
    }

    private void Loop_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing || LoopBtn == null) return;
        _element.Loop = LoopBtn.IsChecked == true;
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(_sourcePath))
            FullscreenRequested?.Invoke(this, _sourcePath);
    }
}
