using System.IO;
using NAudio.Wave;
using SileroVad;

namespace LocalVoiceAssistant.Services;

/// <summary>
/// Service responsible for microphone capture, Voice Activity Detection (VAD),
/// and audio playback using NAudio + SileroVad.
/// </summary>
public class AudioService : IDisposable
{
    private WaveInEvent? _waveIn;
    private WaveOutEvent? _waveOut;
    private BufferedWaveProvider? _waveProvider;
    private MemoryStream? _recordedStream;
    private Vad? _vad;
    private bool _isRecording;
    private bool _disposed;

    // Audio format: 16kHz mono 16-bit PCM (required by Whisper and Silero VAD)
    private const int SampleRate = 16000;
    private const int BitsPerSample = 16;
    private const int Channels = 1;
    private const int BytesPerSample = BitsPerSample / 8;

    /// <summary>Returns true if currently recording from the microphone.</summary>
    public bool IsRecording => _isRecording;

    /// <summary>Current status message for the UI.</summary>
    public string StatusMessage { get; private set; } = "Audio ready.";

    /// <summary>Event raised with float[] samples when recording stops (after push-to-talk release).</summary>
    public event Action<float[]>? RecordingCompleted;

    /// <summary>
    /// Initializes the VAD detector.
    /// </summary>
    public void InitializeVad()
    {
        _vad = new Vad();
        StatusMessage = "VAD initialized.";
    }

    /// <summary>
    /// Starts recording from the default microphone input device.
    /// </summary>
    public void StartRecording()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AudioService));
        if (_isRecording) return;

        try
        {
            _recordedStream = new MemoryStream();
            _waveIn = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, BitsPerSample, Channels),
                BufferMilliseconds = 50
            };

            _waveIn.DataAvailable += OnDataAvailable;
            _waveIn.RecordingStopped += OnRecordingStopped;

            _waveIn.StartRecording();
            _isRecording = true;
            StatusMessage = "Escutando...";
        }
        catch (Exception ex)
        {
            _isRecording = false;
            StatusMessage = $"Failed to start recording: {ex.Message}";
            throw;
        }
    }

    /// <summary>
    /// Stops recording and returns the captured audio as float samples.
    /// </summary>
    public float[] StopRecording()
    {
        if (!_isRecording || _waveIn == null)
            return Array.Empty<float>();

        _waveIn.StopRecording();
        // DataAvailable stops firing; RecordingStopped event handles the rest
        // But we also need to process synchronously for push-to-talk
        _isRecording = false;
        StatusMessage = "Processing audio...";

        // Process recorded data from stream
        float[] samples = ConvertStreamToFloatSamples(_recordedStream);
        _recordedStream?.Dispose();
        _recordedStream = null;

        StatusMessage = "Audio ready.";
        return samples;
    }

    /// <summary>
    /// Plays back WAV audio bytes through the default output device.
    /// </summary>
    /// <param name="wavBytes">WAV file bytes.</param>
    public void PlayAudio(byte[] wavBytes)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(AudioService));

        try
        {
            StopPlayback(); // Stop any current playback

            var ms = new MemoryStream(wavBytes);
            var reader = new WaveFileReader(ms);
            _waveProvider = new BufferedWaveProvider(reader.WaveFormat)
            {
                DiscardOnBufferOverflow = true
            };
            // Copy data into the buffered provider (use ReadExactly for exact reads)
            byte[] buffer = new byte[reader.Length];
            int totalRead = 0;
            while (totalRead < buffer.Length)
            {
                int read = reader.Read(buffer, totalRead, buffer.Length - totalRead);
                if (read == 0) break;
                totalRead += read;
            }
            _waveProvider.AddSamples(buffer, 0, totalRead);

            _waveOut = new WaveOutEvent();
            _waveOut.Init(_waveProvider);
            _waveOut.Play();

            StatusMessage = "Playing audio...";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Playback error: {ex.Message}";
        }
    }

    /// <summary>
    /// Stops any ongoing audio playback.
    /// </summary>
    public void StopPlayback()
    {
        _waveOut?.Stop();
        _waveOut?.Dispose();
        _waveOut = null;
    }

    /// <summary>
    /// Detects voice activity in audio samples and returns timestamps of speech segments.
    /// </summary>
    /// <param name="samples">Float audio samples at 16kHz.</param>
    /// <param name="threshold">Speech probability threshold (0.0 - 1.0).</param>
    /// <returns>List of detected speech segments with Start/End sample indices.</returns>
    public List<VadSpeech> DetectVoiceActivity(float[] samples, float threshold = 0.5f)
    {
        if (_vad == null)
            throw new InvalidOperationException("VAD not initialized. Call InitializeVad() first.");

        try
        {
            var spans = samples.AsSpan();
            return _vad.GetSpeechTimestamps(
                spans,
                threshold: threshold,
                min_speech_duration_ms: 250,
                max_speech_duration_s: 30f,
                min_silence_duration_ms: 500,
                window_size_samples: 512,
                speech_pad_ms: 100
            );
        }
        catch (Exception ex)
        {
            StatusMessage = $"VAD error: {ex.Message}";
            return new List<VadSpeech>();
        }
    }

    /// <summary>
    /// Checks if the recorded audio contains sufficient voice activity.
    /// A simple energy-based check (fallback if VAD is not available).
    /// </summary>
    /// <param name="samples">Audio samples.</param>
    /// <returns>True if the audio level exceeds the silence threshold.</returns>
    public bool HasVoiceActivity(float[] samples, float silenceThreshold = 0.01f)
    {
        if (samples.Length == 0) return false;
        float sum = 0f;
        for (int i = 0; i < samples.Length; i++)
            sum += Math.Abs(samples[i]);
        float avg = sum / samples.Length;
        return avg > silenceThreshold;
    }

    #region Private Helpers

    private void OnDataAvailable(object? sender, WaveInEventArgs e)
    {
        if (_recordedStream != null && e.BytesRecorded > 0)
        {
            _recordedStream.Write(e.Buffer, 0, e.BytesRecorded);
        }
    }

    private void OnRecordingStopped(object? sender, StoppedEventArgs e)
    {
        _isRecording = false;
        if (_recordedStream != null && _recordedStream.Length > 0)
        {
            // If this was triggered by StopRecording, the samples are already extracted.
            // If triggered by device stop, process here.
            if (_waveIn != null)
            {
                float[] samples = ConvertStreamToFloatSamples(_recordedStream);
                RecordingCompleted?.Invoke(samples);
                _recordedStream?.Dispose();
                _recordedStream = null;
            }
        }

        _waveIn?.Dispose();
        _waveIn = null;
    }

    /// <summary>
    /// Converts a MemoryStream of 16-bit PCM data to float samples normalized to [-1, 1].
    /// </summary>
    private static float[] ConvertStreamToFloatSamples(MemoryStream? stream)
    {
        if (stream == null || stream.Length == 0)
            return Array.Empty<float>();

        byte[] bytes = stream.ToArray();
        int sampleCount = bytes.Length / BytesPerSample;
        float[] samples = new float[sampleCount];

        for (int i = 0; i < sampleCount; i++)
        {
            short pcm = BitConverter.ToInt16(bytes, i * BytesPerSample);
            samples[i] = pcm / 32768f;
        }

        return samples;
    }

    #endregion

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        StopPlayback();
        if (_isRecording)
        {
            try { _waveIn?.StopRecording(); } catch { }
        }
        _waveIn?.Dispose();
        _recordedStream?.Dispose();
        _vad?.Dispose();
    }
}
