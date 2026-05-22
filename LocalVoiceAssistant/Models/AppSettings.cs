namespace LocalVoiceAssistant.Models;

/// <summary>
/// Application settings for LLM inference and voice configuration.
/// </summary>
public class AppSettings
{
    /// <summary>LLM temperature (0.0 - 2.0). Higher = more creative.</summary>
    public float Temperature { get; set; } = 0.7f;

    /// <summary>Maximum tokens to generate in the response.</summary>
    public int MaxTokens { get; set; } = 512;

    /// <summary>GpuLayerCount: how many layers to offload to GPU. 0 = CPU only.
    /// Valor alto (>= número de camadas do modelo) = full GPU offload.
    /// Llama-3.1-8B tem 32 camadas; 99 garante que tudo vá pra VRAM.</summary>
    public int GpuLayerCount { get; set; } = 99;

    /// <summary>Tamanho máximo do contexto em tokens (KV cache).
    /// Default do modelo Llama-3.1 é 131072, o que aloca VRAM demais.
    /// 8192 é mais que suficiente pra conversação curta.</summary>
    public uint ContextSize { get; set; } = 8192;

    /// <summary>Top-p sampling parameter.</summary>
    public float TopP { get; set; } = 0.9f;

    /// <summary>Selected Kokoro voice name for TTS.</summary>
    public string SelectedVoice { get; set; } = "af_heart";

    /// <summary>TTS speech speed (0.5 - 2.0).</summary>
    public float TtsSpeed { get; set; } = 1.0f;
}
