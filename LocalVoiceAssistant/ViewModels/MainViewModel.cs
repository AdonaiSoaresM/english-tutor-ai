using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Input;
using LocalVoiceAssistant.Models;
using LocalVoiceAssistant.Services;

namespace LocalVoiceAssistant.ViewModels;

/// <summary>
/// Main ViewModel connecting the UI to all services (Whisper, LLM, Kokoro TTS, Audio).
/// Implements MVVM pattern with INotifyPropertyChanged.
/// </summary>
public class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly WhisperService _whisper;
    private readonly LlamaService _llama;
    private readonly KokoroService _kokoro;
    private readonly AudioService _audio;
    private readonly AppSettings _settings;

    public MainViewModel()
    {
        _whisper = new WhisperService();
        _llama = new LlamaService();
        _kokoro = new KokoroService();
        _audio = new AudioService();
        _settings = new AppSettings();

        // Initialize VAD
        _audio.InitializeVad();
        _audio.RecordingCompleted += OnRecordingCompleted;

        // Wire up Kokoro events (Dispatcher ensures UI thread access)
        _kokoro.SpeechStarted += () =>
            System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusText = "Speaking...");
        _kokoro.SpeechCompleted += () =>
            System.Windows.Application.Current?.Dispatcher.Invoke(() => StatusText = "Ready.");

        // Commands
        ToggleRecordingCommand = new RelayCommand(_ => ToggleRecording(), _ => !IsProcessing);
        StartRecordingCommand = new RelayCommand(_ => StartRecording(), _ => !IsProcessing && !IsRecording);
        StopRecordingCommand = new RelayCommand(_ => StopRecording(), _ => IsRecording);
        CancelRecordingCommand = new RelayCommand(_ => CancelRecording(), _ => IsRecording);
        ClearChatCommand = new RelayCommand(_ => ClearChat());
    }

    #region Properties

    /// <summary>Collection of chat messages displayed in the UI.</summary>
    public ObservableCollection<ChatMessage> Messages { get; } = new();

    private string _statusText = "Welcome! Load models to begin.";
    public string StatusText
    {
        get => _statusText;
        set { _statusText = value; OnPropertyChanged(); }
    }

    private bool _isRecording;
    public bool IsRecording
    {
        get => _isRecording;
        set { _isRecording = value; OnPropertyChanged(); OnPropertyChanged(nameof(RecordButtonText)); }
    }

    private bool _isProcessing;
    public bool IsProcessing
    {
        get => _isProcessing;
        set { _isProcessing = value; OnPropertyChanged(); OnPropertyChanged(nameof(RecordButtonText)); }
    }

    /// <summary>Dynamic text for the record button (toggle mode).</summary>
    public string RecordButtonText =>
        _isProcessing ? "Aguarde..."
      : _isRecording  ? "⏹ Parar Gravação"
      : "🎤 Iniciar Gravação";

    /// <summary>Available TTS voice names for the combo box.
    /// ObservableCollection garante que a UI seja avisada quando a lista mudar.</summary>
    public ObservableCollection<string> VoiceOptions { get; } = new();

    private string _selectedVoice = "af_heart";
    public string SelectedVoice
    {
        get => _selectedVoice;
        set { _selectedVoice = value; _settings.SelectedVoice = value; OnPropertyChanged(); }
    }

    #region LLM Settings

    public float Temperature
    {
        get => _settings.Temperature;
        set { _settings.Temperature = value; OnPropertyChanged(); }
    }

    public int MaxTokens
    {
        get => _settings.MaxTokens;
        set { _settings.MaxTokens = value; OnPropertyChanged(); }
    }

    public int GpuLayerCount
    {
        get => _settings.GpuLayerCount;
        set { _settings.GpuLayerCount = value; OnPropertyChanged(); }
    }

    public float TtsSpeed
    {
        get => _settings.TtsSpeed;
        set { _settings.TtsSpeed = value; OnPropertyChanged(); }
    }

    /// <summary>VRAM usage info string for the status bar.</summary>
    public string VramInfo
    {
        get
        {
            if (_llama.VramUsageBytes > 0)
            {
                double mb = _llama.VramUsageBytes / (1024.0 * 1024.0);
                return $"VRAM: ~{mb:F0} MB";
            }
            return "VRAM: N/A";
        }
    }

    #endregion

    #endregion

    #region Commands

    public ICommand ToggleRecordingCommand { get; }
    public ICommand StartRecordingCommand { get; }
    public ICommand StopRecordingCommand { get; }
    public ICommand CancelRecordingCommand { get; }
    public ICommand ClearChatCommand { get; }

    #endregion

    #region Public Methods

    /// <summary>
    /// Loads all models (Whisper, LLM, Kokoro) from the specified paths.
    /// </summary>
    public void LoadModels(string whisperPath, string llamaPath, string kokoroModelPath, string kokoroVoicesPath)
    {
        try
        {
            StatusText = "Carregando modelos...";

            _whisper.LoadModel(whisperPath, useGpu: true);
            StatusText = "Whisper loaded. Loading LLM...";

            _llama.LoadModel(llamaPath, gpuLayerCount: _settings.GpuLayerCount, contextSize: _settings.ContextSize);
            StatusText = "LLM loaded. Loading Kokoro TTS...";

            _kokoro.LoadModel(kokoroModelPath, kokoroVoicesPath);

            // Reflete as vozes carregadas pelo Kokoro na ObservableCollection bindada
            VoiceOptions.Clear();
            foreach (var v in _kokoro.AvailableVoices)
                VoiceOptions.Add(v);

            if (VoiceOptions.Count > 0)
            {
                // Prefere a voz default das configurações; senão, a primeira disponível
                SelectedVoice = VoiceOptions.Contains(_settings.SelectedVoice)
                    ? _settings.SelectedVoice
                    : VoiceOptions[0];
            }

            _llama.ClearHistory();
            OnPropertyChanged(nameof(VramInfo));

            StatusText = "All models loaded. Ready!";
        }
        catch (Exception ex)
        {
            StatusText = $"Error loading models: {ex.Message}";
            System.Windows.MessageBox.Show(
                $"Failed to load models:\n{ex.Message}",
                "Model Loading Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Clears the chat history (UI + LLM context).
    /// </summary>
    public void ClearChat()
    {
        Messages.Clear();
        _llama.ClearHistory();
        StatusText = "Chat cleared. Ready.";
        OnPropertyChanged(nameof(VramInfo));
    }

    #endregion

    #region Recording Logic

    /// <summary>
    /// Starts microphone recording (push-to-talk pressed).
    /// </summary>
    private void StartRecording()
    {
        if (IsProcessing) return;
        try
        {
            _audio.StartRecording();
            IsRecording = true;
        }
        catch (Exception ex)
        {
            StatusText = $"Recording error: {ex.Message}";
        }
    }

    /// <summary>
    /// Cancels recording without processing the audio (e.g., mouse dragged off button).
    /// </summary>
    private void CancelRecording()
    {
        if (!IsRecording) return;
        IsRecording = false;

        try
        {
            _audio.StopRecording(); // Discard samples — just stop the device
            StatusText = "Recording cancelled. Ready.";
        }
        catch (Exception ex)
        {
            StatusText = $"Cancel error: {ex.Message}";
        }
    }

    /// <summary>
    /// Toggle: se não está gravando, começa. Se está gravando, para e mostra
    /// o modal de confirmação da transcrição.
    /// </summary>
    public async void ToggleRecording()
    {
        if (IsProcessing) return;

        if (!IsRecording)
        {
            StartRecording();
            return;
        }

        // --- Parar e transcrever ---
        IsRecording = false;
        IsProcessing = true;

        try
        {
            float[] samples = _audio.StopRecording();

            if (!_audio.HasVoiceActivity(samples, silenceThreshold: 0.002f))
            {
                StatusText = "No voice detected. Try again.";
                return;
            }

            StatusText = "Transcribing...";
            string userText = await _whisper.TranscribeAsync(samples);

            if (string.IsNullOrWhiteSpace(userText))
            {
                StatusText = "No speech recognized. Try again.";
                return;
            }

            // Modal: confirmar, refazer, ou cancelar
            var result = System.Windows.MessageBox.Show(
                $"Você disse:\n\n\"{userText}\"\n\n" +
                "[Sim] Enviar para a IA\n" +
                "[Não] Gravar de novo\n" +
                "[Cancelar] Descartar",
                "Confirmar mensagem",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.No)
            {
                // Regrava: limpa estado e abre o microfone de novo
                IsProcessing = false;
                StatusText = "Recording...";
                StartRecording();
                return;
            }

            if (result != MessageBoxResult.Yes)
            {
                StatusText = "Cancelado.";
                return;
            }

            // Confirmado: segue o pipeline LLM → TTS
            await ProcessConfirmedUserText(userText);
        }
        catch (Exception ex)
        {
            StatusText = $"Error: {ex.Message}";
            Messages.Add(new ChatMessage { Role = "Assistant", Content = $"[Error: {ex.Message}]" });
        }
        finally
        {
            if (!IsRecording) IsProcessing = false;
        }
    }

    /// <summary>
    /// Continua o pipeline depois que o usuário confirma a transcrição:
    /// adiciona ao chat, gera resposta do LLM, fala via Kokoro.
    /// </summary>
    private async Task ProcessConfirmedUserText(string userText)
    {
        Messages.Add(new ChatMessage { Role = "User", Content = userText });

        StatusText = "Pensando...";
        string assistantResponse = await _llama.GenerateResponseAsync(
            userText,
            temperature: _settings.Temperature,
            maxTokens: _settings.MaxTokens,
            topP: _settings.TopP);

        Messages.Add(new ChatMessage { Role = "Assistant", Content = assistantResponse });
        OnPropertyChanged(nameof(VramInfo));

        if (_kokoro.IsLoaded)
        {
            StatusText = "Speaking...";
            await Task.Run(() =>
            {
                _kokoro.Speak(assistantResponse, SelectedVoice, _settings.TtsSpeed);
            });
        }

        StatusText = "Ready.";
    }

    /// <summary>
    /// Mantido para o command StopRecordingCommand (chama ToggleRecording).
    /// </summary>
    private void StopRecording() => ToggleRecording();

    /// <summary>
    /// Called when recording completes via the event (for continuous/VAD mode).
    /// </summary>
    private void OnRecordingCompleted(float[] samples)
    {
        // For push-to-talk mode, we handle synchronously in StopRecording.
        // This event is for potential future VAD-based continuous listening mode.
    }

    #endregion

    #region INotifyPropertyChanged

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }

    #endregion

    #region IDisposable

    public void Dispose()
    {
        _kokoro.StopPlayback();
        _audio.Dispose();
        _kokoro.Dispose();
        _whisper.Dispose();
        _llama.Dispose();
    }

    #endregion
}

/// <summary>
/// Simple ICommand implementation for UI binding.
/// </summary>
public class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute == null || _canExecute(parameter);
    public void Execute(object? parameter) => _execute(parameter);

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}
