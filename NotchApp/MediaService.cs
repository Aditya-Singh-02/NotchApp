using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace NotchApp
{
    public class MediaInfo
    {
        public string Title { get; set; } = "";
        public string Artist { get; set; } = "";
        public bool IsPlaying { get; set; }
        public BitmapImage? Thumbnail { get; set; }
        public bool HasMedia => !string.IsNullOrWhiteSpace(Title);
    }

    public class MediaService
    {
        private GlobalSystemMediaTransportControlsSessionManager? _manager;
        private GlobalSystemMediaTransportControlsSession? _currentSession;

        public event Action<MediaInfo>? MediaUpdated;

        public async Task InitializeAsync()
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (s, e) => AttachSession(_manager.GetCurrentSession());
            AttachSession(_manager.GetCurrentSession());
        }

        private void AttachSession(GlobalSystemMediaTransportControlsSession? session)
        {
            if (_currentSession != null)
            {
                _currentSession.MediaPropertiesChanged -= Session_Changed;
                _currentSession.PlaybackInfoChanged -= Session_Changed;
            }

            _currentSession = session;

            if (_currentSession != null)
            {
                _currentSession.MediaPropertiesChanged += Session_Changed;
                _currentSession.PlaybackInfoChanged += Session_Changed;
            }

            _ = RefreshAsync();
        }

        private void Session_Changed(GlobalSystemMediaTransportControlsSession sender, object args)
        {
            _ = RefreshAsync();
        }

        public async Task RefreshAsync()
        {
            if (_currentSession == null)
            {
                MediaUpdated?.Invoke(new MediaInfo());
                return;
            }

            try
            {
                var props = await _currentSession.TryGetMediaPropertiesAsync();
                var playback = _currentSession.GetPlaybackInfo();

                BitmapImage? thumb = null;
                if (props.Thumbnail != null)
                {
                    using var stream = await props.Thumbnail.OpenReadAsync();
                    using var ms = new MemoryStream();
                    await stream.AsStreamForRead().CopyToAsync(ms);
                    ms.Position = 0;

                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.StreamSource = ms;
                    bmp.EndInit();
                    bmp.Freeze(); // Safe to pass to the UI thread
                    thumb = bmp;
                }

                MediaUpdated?.Invoke(new MediaInfo
                {
                    Title = props.Title ?? "",
                    Artist = props.Artist ?? "",
                    IsPlaying = playback?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing,
                    Thumbnail = thumb
                });
            }
            catch
            {
                // Ignore transient errors when a media app closes mid-read
            }
        }

        public async Task PlayPauseAsync()
        {
            if (_currentSession != null) await _currentSession.TryTogglePlayPauseAsync();
        }

        public async Task NextAsync()
        {
            if (_currentSession != null) await _currentSession.TrySkipNextAsync();
        }

        public async Task PreviousAsync()
        {
            if (_currentSession != null) await _currentSession.TrySkipPreviousAsync();
        }
    }
}