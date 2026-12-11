using CustomReminder.Models;
using Microsoft.UI.Xaml;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Media.SpeechSynthesis;
using Windows.Storage;
using Windows.Storage.Streams;

namespace CustomReminder.Services;

/// <summary>One disposable audio session per alarm; preview and speech cannot stop other alarms.</summary>
public sealed class AudioService(SettingsService settings) : IDisposable
{
    private MediaPlayer? _player;
    private MediaPlayer? _speech;
    private MediaSource? _source;
    private MediaSource? _speechSource;
    private IRandomAccessStream? _speechStream;
    private DispatcherTimer? _fade;
    private DispatcherTimer? _cap;
    private DispatcherTimer? _fadeOut;
    private bool _fadingOut;
    private int _generation;
    public bool IsPlaying => _player?.PlaybackSession.PlaybackState == MediaPlaybackState.Playing;
    private TaskCompletionSource _soundEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private TaskCompletionSource _speechEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _hasSpeech;
    public async Task WaitForEndAsync()
    {
        if (_player is not null) await _soundEnded.Task;
        if (_hasSpeech) await _speechEnded.Task;
    }

    public Task PlayAlarmAsync(Reminder r) => PlayAsync(r, true);
    public Task PlayOnceAsync(Reminder r) => PlayAsync(r, false);
    public Task PreviewFileAsync(string path) => PlayOnceAsync(new Reminder { SoundPath = path });

    private async Task PlayAsync(Reminder r, bool loop)
    {
        Stop();
        if (settings.SuppressAudio(r)) return;
        var generation = _generation;
        try
        {
            _soundEnded = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var path = r.SoundPath;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                path = settings.Get("DefaultSound", "");
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                path = Path.Combine(AppContext.BaseDirectory, "Assets", "default_alarm.wav");
            var file = await StorageFile.GetFileFromPathAsync(path);
            if (generation != _generation) return;
            var volume = Math.Clamp(r.VolumeOverride ?? settings.Volume, 0, 100) / 100.0;
            _player = new MediaPlayer { Volume = r.Options.GradualVolume ? 0 : volume, IsLoopingEnabled = loop };
            _source = MediaSource.CreateFromStorageFile(file);
            _player.Source = _source;
            _player.MediaEnded += (_, _) => _soundEnded.TrySetResult();
            _player.MediaFailed += (_, _) => { _soundEnded.TrySetResult(); App.ReportError("Play alarm audio", new InvalidOperationException()); };
            _player.Play();
            if (r.Options.GradualVolume)
            {
                _fade = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                _fade.Tick += (_, _) =>
                {
                    if (_player is null) { _fade?.Stop(); return; }
                    _player.Volume = Math.Min(volume, _player.Volume + volume / 20);
                    if (_player.Volume >= volume) _fade?.Stop();
                };
                _fade.Start();
            }

            // Sound duration limit: alarm audio always ends after the
            // configured number of seconds (15–60), fading out smoothly
            // instead of cutting off when enabled.
            // Start the 3-second fade early so playback fully ends at the limit.
            var fadeLead = settings.SoundFadeOut ? 3 : 0;
            _cap = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(1, settings.SoundLimitSeconds - fadeLead)) };
            _cap.Tick += (_, _) =>
            {
                _cap?.Stop();
                BeginStop(settings.SoundFadeOut);
            };
            _cap.Start();
        }
        catch (Exception ex) { App.ReportError("Play alarm audio", ex); }
    }

    /// <summary>
    /// Stop playback. When fading is enabled the volume eases down over a few
    /// seconds first; otherwise playback stops immediately.
    /// </summary>
    public void BeginStop(bool fadeOut)
    {
        if (_player is null || !fadeOut) { Stop(); return; }
        if (_fadingOut) return;
        _fadingOut = true;
        _fade?.Stop(); _fade = null; // cancel any gradual volume ramp-in
        var startVolume = _player.Volume;
        if (startVolume <= 0.001) { Stop(); return; }
        var elapsed = 0.0;
        const double fadeSeconds = 3, stepMs = 100;
        _fadeOut = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(stepMs) };
        _fadeOut.Tick += (_, _) =>
        {
            elapsed += stepMs / 1000;
            var remaining = 1 - elapsed / fadeSeconds;
            if (_player is null || remaining <= 0)
            {
                _fadeOut?.Stop();
                Stop();
                return;
            }
            _player.Volume = startVolume * remaining;
        };
        _fadeOut.Start();
    }

    public async Task SpeakAsync(string text, Reminder? reminder = null)
    {
        if (string.IsNullOrWhiteSpace(text) || settings.SuppressAudio(reminder ?? new())) return;
        var generation = _generation;
        try
        {
            using var synth = new SpeechSynthesizer();
            var stream = await synth.SynthesizeTextToStreamAsync(text);
            if (generation != _generation) { stream.Dispose(); return; }
            _speech?.Dispose(); _speechSource?.Dispose(); _speechStream?.Dispose();
            _speechStream = stream;
            _speechEnded = new(TaskCreationOptions.RunContinuationsAsynchronously); _hasSpeech = true;
            _speechSource = MediaSource.CreateFromStream(stream, stream.ContentType);
            _speech = new MediaPlayer { Volume = (reminder?.VolumeOverride ?? settings.Volume) / 100.0, Source = _speechSource };
            _speech.MediaEnded += (_, _) => _speechEnded.TrySetResult();
            _speech.MediaFailed += (_, _) => _speechEnded.TrySetResult();
            _speech.Play();
        }
        catch (Exception ex) { App.ReportError("Speak reminder", ex); }
    }

    public void Stop()
    {
        _generation++;
        _soundEnded.TrySetResult(); _speechEnded.TrySetResult(); _hasSpeech = false;
        _fade?.Stop(); _fade = null;
        _cap?.Stop(); _cap = null;
        _fadeOut?.Stop(); _fadeOut = null;
        _fadingOut = false;
        _player?.Dispose(); _player = null;
        _speech?.Dispose(); _speech = null;
        _source?.Dispose(); _source = null;
        _speechSource?.Dispose(); _speechSource = null;
        _speechStream?.Dispose(); _speechStream = null;
    }
    public void Dispose() => Stop();
}
