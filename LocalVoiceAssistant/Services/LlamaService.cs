using System.IO;
using System.Reflection;
using System.Text;
using LLama;
using LLama.Common;
using LLama.Sampling;

namespace LocalVoiceAssistant.Services;

/// <summary>
/// Service responsible for LLM inference using LLamaSharp with CUDA acceleration.
/// Uses LLamaTemplate (template embutido no GGUF do Llama-3.1) + StatelessExecutor.
/// Mantém o histórico de conversa manualmente para enviar o prompt completo
/// formatado no template correto do modelo a cada turno.
/// </summary>
public class LlamaService : IDisposable
{
    private LLamaWeights? _weights;
    private LLamaContext? _context;
    private StatelessExecutor? _executor;
    private ModelParams? _modelParams;
    private readonly List<(string role, string content)> _history = new();
    private bool _isLoaded;
    private bool _disposed;

    /// <summary>Returns true if the model has been loaded successfully.</summary>
    public bool IsLoaded => _isLoaded;

    /// <summary>Current status message for the UI.</summary>
    public string StatusMessage { get; private set; } = "LLM not loaded.";

    /// <summary>Current VRAM usage estimate (if available).</summary>
    public long VramUsageBytes { get; private set; }

    /// <summary>
    /// System prompt de fallback, usado se prompt.txt não for encontrado ou estiver vazio.
    /// O prompt "oficial" mora em <c>prompt.txt</c> na raiz do projeto, lido dinamicamente
    /// a cada chamada — assim o usuário pode editar enquanto o app roda.
    /// </summary>
    private const string DefaultSystemPrompt =
        "You are a friendly English conversation tutor. Always reply in English. " +
        "Keep answers short and natural — they will be spoken aloud. " +
        "Use conversational language. No markdown, no lists, no headings. " +
        "Reply ONLY with the assistant message. Wait for the real user to speak again.";

    /// <summary>
    /// Lê o system prompt do arquivo <c>prompt.txt</c>. Procura, em ordem:
    /// 1) ao lado do executável (bin/Debug/...);
    /// 2) subindo a árvore de diretórios até achar prompt.txt (raiz do projeto).
    /// Se não achar nada (ou achar vazio), cai no <see cref="DefaultSystemPrompt"/>.
    /// </summary>
    private static string GetCurrentSystemPrompt()
    {
        try
        {
            var path = ResolvePromptFile();
            if (path != null)
            {
                var text = File.ReadAllText(path).Trim();
                if (!string.IsNullOrWhiteSpace(text))
                    return text;
            }
        }
        catch
        {
            // qualquer erro de IO → usa o default e segue o jogo
        }
        return DefaultSystemPrompt;
    }

    private static string? ResolvePromptFile()
    {
        var dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = Path.Combine(dir, "prompt.txt");
            if (File.Exists(candidate)) return candidate;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    /// <summary>
    /// Loads a GGUF language model from the specified path with GPU acceleration.
    /// </summary>
    /// <param name="modelPath">Path to the .gguf model file.</param>
    /// <param name="gpuLayerCount">Number of layers to offload to GPU. 0 = CPU only.
    /// Use um valor &gt;= número de camadas do modelo (ex.: 99) para full GPU offload.</param>
    /// <param name="contextSize">Maximum context size in tokens.</param>
    public void LoadModel(string modelPath, int gpuLayerCount = 99, uint? contextSize = 8192)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(LlamaService));

        try
        {
            StatusMessage = "Loading LLM model (GPU)...";

            _modelParams = new ModelParams(modelPath)
            {
                GpuLayerCount = gpuLayerCount,
                ContextSize = contextSize,
                MainGpu = 0
            };

            _weights = LLamaWeights.LoadFromFile(_modelParams);
            _context = _weights.CreateContext(_modelParams);

            // StatelessExecutor processa o prompt completo a cada chamada — perfeito
            // para usarmos LLamaTemplate + history próprio sem state inconsistente.
            _executor = new StatelessExecutor(_weights, _modelParams);

            _history.Clear();

            if (gpuLayerCount > 0)
            {
                long modelSize = (long)_weights.SizeInBytes;
                float offloadRatio = Math.Min(1.0f, (float)gpuLayerCount / 32f);
                VramUsageBytes = (long)(modelSize * offloadRatio);
            }

            _isLoaded = true;
            StatusMessage = gpuLayerCount >= 32
                ? $"LLM loaded. Full GPU offload ({gpuLayerCount} layers)."
                : $"LLM loaded. Partial GPU ({gpuLayerCount} layers).";
        }
        catch (Exception ex)
        {
            _isLoaded = false;
            StatusMessage = $"Failed to load LLM model: {ex.Message}";
            throw;
        }
    }

    /// <summary>
    /// Clears the conversation history.
    /// </summary>
    public void ClearHistory()
    {
        _history.Clear();
    }

    /// <summary>
    /// Generates a response from the LLM based on the user's message and conversation history.
    /// </summary>
    public async Task<string> GenerateResponseAsync(
        string userMessage,
        float temperature = 0.7f,
        int maxTokens = 512,
        float topP = 0.9f)
    {
        if (_disposed) throw new ObjectDisposedException(nameof(LlamaService));
        if (!_isLoaded || _executor == null || _weights == null)
            throw new InvalidOperationException("LLM model not loaded.");

        StatusMessage = "Pensando...";

        // Adiciona a fala do usuário ao histórico ANTES de montar o prompt
        _history.Add(("user", userMessage));

        // Monta o prompt usando o template embutido no GGUF (Llama-3.1 chat template).
        // LLamaTemplate.Apply() retorna os bytes UTF-8 já com TOKENS ESPECIAIS no formato certo.
        var template = new LLamaTemplate(_weights)
        {
            AddAssistant = true
        };
        // Lê o prompt.txt a cada chamada — permite editar o prompt sem reiniciar o app.
        template.Add("system", GetCurrentSystemPrompt());
        foreach (var (role, content) in _history)
            template.Add(role, content);

        var promptSpan = template.Apply();
        string prompt = Encoding.UTF8.GetString(promptSpan.ToArray());

        var inferenceParams = new InferenceParams
        {
            MaxTokens = maxTokens,
            // O modelo agora emite <|eot_id|> de verdade ao fim do turno → antiprompt pega.
            AntiPrompts = new List<string>
            {
                "<|eot_id|>",
                "<|end_of_text|>",
                "<|start_header_id|>"
            },
            SamplingPipeline = new DefaultSamplingPipeline
            {
                Temperature = temperature,
                TopP = topP
            }
        };

        var sb = new StringBuilder();
        await foreach (var token in _executor.InferAsync(prompt, inferenceParams))
        {
            sb.Append(token);
        }
        string response = sb.ToString().Trim();

        // Defensivo: limpa qualquer vazamento de role label / token especial
        response = StripLeadingRoleLabel(response);
        response = TruncateAtFirstRoleMarker(response).TrimEnd();

        // Se o modelo respondeu vazio, removemos o turno do usuário do histórico
        // pra não envenenar o contexto futuro
        if (string.IsNullOrWhiteSpace(response))
        {
            _history.RemoveAt(_history.Count - 1);
            StatusMessage = "Empty response.";
            return string.Empty;
        }

        _history.Add(("assistant", response));

        StatusMessage = "LLM ready.";
        return response;
    }

    /// <summary>
    /// Remove prefixos tipo "Assistant:", "System:" do começo da resposta, caso vazem.
    /// </summary>
    private static string StripLeadingRoleLabel(string text)
    {
        string[] labels = { "Assistant:", "assistant:", "System:", "system:", "<|eot_id|>", "<|start_header_id|>" };
        bool stripped;
        do
        {
            stripped = false;
            text = text.TrimStart();
            foreach (var label in labels)
            {
                if (text.StartsWith(label, StringComparison.OrdinalIgnoreCase))
                {
                    text = text.Substring(label.Length).TrimStart();
                    stripped = true;
                    break;
                }
            }
        } while (stripped);
        return text;
    }

    /// <summary>
    /// Trunca a resposta no primeiro marcador de role/EOS encontrado.
    /// </summary>
    private static string TruncateAtFirstRoleMarker(string text)
    {
        string[] markers =
        {
            "<|eot_id|>", "<|end_of_text|>", "<|start_header_id|>",
            "\nUser:", "\nuser:", "\nAssistant:", "\nassistant:", "\nSystem:", "\nsystem:"
        };
        int min = -1;
        foreach (var m in markers)
        {
            int idx = text.IndexOf(m, StringComparison.OrdinalIgnoreCase);
            if (idx >= 0 && (min == -1 || idx < min)) min = idx;
        }
        return min >= 0 ? text.Substring(0, min) : text;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _executor = null;
        _context?.Dispose();
        _weights?.Dispose();
        _isLoaded = false;
    }
}
