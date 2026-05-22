using KokoroSharp;
using KokoroSharp.Processing;
using Microsoft.ML.OnnxRuntime;

namespace LocalVoiceAssistant.Services;

/// <summary>
/// Service responsible for Text-to-Speech synthesis using KokoroSharp with GPU acceleration.
/// Uses the Kokoro-82M ONNX model.
/// Note: KokoroVoiceManager is a static class - all voice operations are static.
/// </summary>
public class KokoroService : IDisposable
{
    private KokoroTTS? _tts;
    private KokoroSharp.Utilities.KokoroWavSynthesizer? _synthesizer;
    private bool _isLoaded;
    private bool _disposed;
    private bool _usingGpu;
    private string _modelPath = string.Empty;

    /// <summary>Returns true if the model has been loaded successfully.</summary>
    public bool IsLoaded => _isLoaded;

    /// <summary>Current status message for the UI.</summary>
    public string StatusMessage { get; private set; } = "Kokoro TTS not loaded.";

    /// <summary>List of available voice names.</summary>
    public List<string> AvailableVoices { get; private set; } = new();

    /// <summary>Event raised when speech starts playing.</summary>
    public event Action? SpeechStarted;

    /// <summary>Event raised when speech finishes playing.</summary>
    public event Action? SpeechCompleted;

    /// <summary>
    /// Loads the Kokoro TTS model and voices from the specified paths.
    /// </summary>
    /// <param name="modelPath">Path to the Kokoro ONNX model file.</param>
    /// <param name="voicesPath">Path to the directory containing voice files.</param>
    public void LoadModel(string modelPath, string voicesPath)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(KokoroService));

        try
        {
            StatusMessage = "Loading Kokoro TTS model...";
            _modelPath = modelPath;

            // Tenta CUDA primeiro; se ONNX Runtime não conseguir carregar a CUDA EP
            // (cuDNN/zlibwapi/CUDA Toolkit faltando), faz fallback transparente pra CPU.
            SessionOptions sessionOptions;
            try
            {
                sessionOptions = SessionOptions.MakeSessionOptionWithCudaProvider();
                _usingGpu = true;
            }
            catch (Exception cudaEx)
            {
                System.Diagnostics.Debug.WriteLine(
                    $"[Kokoro] CUDA indisponível, usando CPU. Motivo: {cudaEx.Message}");
                sessionOptions = new SessionOptions();
                _usingGpu = false;
            }

            _tts = new KokoroTTS(modelPath, sessionOptions);

            // Sintetizador reaproveitado (evita recarregar o modelo a cada fala)
            _synthesizer = new KokoroSharp.Utilities.KokoroWavSynthesizer(modelPath, sessionOptions);

            // Load voices using the static KokoroVoiceManager
            if (System.IO.Directory.Exists(voicesPath))
            {
                KokoroVoiceManager.LoadVoicesFromPath(voicesPath);
            }

            // Wire up events
            _tts.OnSpeechStarted += _ => SpeechStarted?.Invoke();
            _tts.OnSpeechCompleted += _ => SpeechCompleted?.Invoke();

            // Enable audio post-processing for better quality
            _tts.NicifyAudio = true;

            // Populate available voices list from the static voice manager
            AvailableVoices = KokoroVoiceManager.Voices.Select(v => v.Name).ToList();

            _isLoaded = true;
            StatusMessage = $"Kokoro TTS loaded ({(_usingGpu ? "GPU" : "CPU")}). {AvailableVoices.Count} voices.";
        }
        catch (Exception ex)
        {
            _isLoaded = false;
            StatusMessage = $"Failed to load Kokoro TTS: {ex.Message}";
            throw;
        }
    }

    /// <summary>
    /// Synthesizes text to speech and returns the audio samples.
    /// </summary>
    /// <param name="text">Text to synthesize.</param>
    /// <param name="voiceName">Voice name (e.g., "af_bella").</param>
    /// <param name="speed">Speed multiplier (0.5 - 2.0).</param>
    /// <returns>Byte array of WAV audio data.</returns>
    public async Task<byte[]> SynthesizeAsync(string text, string voiceName = "af_bella", float speed = 1.0f)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(KokoroService));
        if (!_isLoaded || _tts == null || _synthesizer == null)
            throw new InvalidOperationException("Kokoro TTS model not loaded.");

        StatusMessage = "Synthesizing speech...";

        var voice = KokoroVoiceManager.GetVoice(voiceName)
            ?? KokoroVoiceManager.Voices.FirstOrDefault()
            ?? throw new InvalidOperationException($"Voice '{voiceName}' not found.");

        var config = new KokoroTTSPipelineConfig
        {
            Speed = speed,
            PreprocessText = true
        };

        // Reusa o sintetizador construído no LoadModel (sem recarregar o modelo a cada fala)
        byte[] audioBytes = await Task.Run(() =>
            _synthesizer.Synthesize(text, voice, config));

        StatusMessage = "Kokoro TTS ready.";
        return audioBytes;
    }

    /// <summary>
    /// Synthesizes and plays the speech directly using Kokoro's built-in playback.
    /// </summary>
    /// <param name="text">Text to speak.</param>
    /// <param name="voiceName">Voice name.</param>
    /// <param name="speed">Speed multiplier.</param>
    public void Speak(string text, string voiceName = "af_bella", float speed = 1.0f)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(KokoroService));
        if (!_isLoaded || _tts == null)
            throw new InvalidOperationException("Kokoro TTS model not loaded.");

        StatusMessage = "Speaking...";

        var voice = KokoroVoiceManager.GetVoice(voiceName)
            ?? KokoroVoiceManager.Voices.FirstOrDefault()
            ?? throw new InvalidOperationException($"Voice '{voiceName}' not found.");

        var config = new KokoroTTSPipelineConfig
        {
            Speed = speed,
            PreprocessText = true
        };

        _tts.SpeakFast(text, voice, config);
    }

    /// <summary>
    /// Stops any ongoing speech playback.
    /// </summary>
    public void StopPlayback()
    {
        _tts?.StopPlayback();
    }

    /// <summary>
    /// Sets the playback volume.
    /// </summary>
    /// <param name="volume">Volume level (0.0 - 1.0).</param>
    public void SetVolume(float volume)
    {
        _tts?.SetVolume(volume);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _synthesizer?.Dispose();
        _tts?.Dispose();
        _isLoaded = false;
    }
}
