using Whisper.net;

namespace LocalVoiceAssistant.Services;

/// <summary>
/// Service responsible for Speech-to-Text transcription using Whisper.net with CUDA acceleration.
/// </summary>
public class WhisperService : IDisposable
{
    private WhisperFactory? _whisperFactory;
    private WhisperProcessor? _processor;
    private bool _isLoaded;
    private bool _disposed;

    /// <summary>Returns true if the model has been loaded successfully.</summary>
    public bool IsLoaded => _isLoaded;

    /// <summary>Current status message for the UI.</summary>
    public string StatusMessage { get; private set; } = "Whisper not loaded.";

    /// <summary>
    /// Loads a Whisper ONNX model from the specified path, with optional CUDA acceleration.
    /// </summary>
    /// <param name="modelPath">Path to the whisper model file (e.g., ggml-base.bin or .onnx).</param>
    /// <param name="useGpu">Enable CUDA GPU acceleration.</param>
    /// <param name="gpuDevice">GPU device index (usually 0).</param>
    public void LoadModel(string modelPath, bool useGpu = false, int gpuDevice = 0)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WhisperService));

        try
        {
            StatusMessage = "Loading Whisper model...";
            var options = new WhisperFactoryOptions
            {
                UseGpu = useGpu,
                GpuDevice = gpuDevice
            };
            _whisperFactory = WhisperFactory.FromPath(modelPath, options);
            _processor = _whisperFactory.CreateBuilder()
                .WithLanguage("en")
                .Build();
            _isLoaded = true;
            StatusMessage = $"Whisper loaded. GPU: {(useGpu ? "enabled" : "disabled")}";
        }
        catch (Exception ex)
        {
            _isLoaded = false;
            StatusMessage = $"Failed to load Whisper model: {ex.Message}";
            throw;
        }
    }

    /// <summary>
    /// Transcribes audio samples to English text.
    /// </summary>
    /// <param name="samples">Float audio samples (16kHz mono recommended).</param>
    /// <returns>Transcribed text, or empty string if not loaded.</returns>
    public async Task<string> TranscribeAsync(float[] samples)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(WhisperService));
        if (!_isLoaded || _processor == null)
            throw new InvalidOperationException("Whisper model not loaded.");

        StatusMessage = "Transcribing...";
        var segments = _processor.ProcessAsync(samples, CancellationToken.None);
        var results = new List<string>();
        await foreach (var segment in segments)
        {
            if (!string.IsNullOrWhiteSpace(segment.Text))
                results.Add(segment.Text.Trim());
        }
        StatusMessage = "Whisper ready.";
        return string.Join(" ", results).Trim();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _processor?.Dispose();
        _whisperFactory?.Dispose();
        _isLoaded = false;
    }
}
