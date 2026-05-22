using System.Windows;
using Microsoft.Win32;
using LocalVoiceAssistant.ViewModels;

namespace LocalVoiceAssistant;

/// <summary>
/// Interaction logic for MainWindow.xaml.
/// Handles push-to-talk events and model loading dialogs.
/// </summary>
public partial class MainWindow : Window
{
    private MainViewModel ViewModel => (MainViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();

        // Auto-scroll chat when new messages arrive
        ViewModel.Messages.CollectionChanged += (s, e) =>
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ChatScrollViewer.ScrollToEnd();
            }), System.Windows.Threading.DispatcherPriority.Background);
        };
    }

    // Toggle de gravação agora é via Command (ToggleRecordingCommand no ViewModel),
    // não precisa de handlers de mouse aqui. O click do botão alterna início/fim.

    #region Load Models

    /// <summary>
    /// Opens file dialogs for the user to select model files and loads all models.
    /// </summary>
    private void BtnLoadModels_Click(object sender, RoutedEventArgs e)
    {
        // Guide the user through selecting all required model files
        MessageBox.Show(
            "Please select the model files in the following dialogs:\n\n" +
            "1. Whisper model (e.g., ggml-base.bin)\n" +
            "2. LLM model (e.g., llama-3.2-8b.Q4_K_M.gguf)\n" +
            "3. Kokoro model (e.g., kokoro.onnx)\n" +
            "Voices folder is auto-detected.",
            "Load Models", MessageBoxButton.OK, MessageBoxImage.Information);

        // 1. Select Whisper model
        var whisperPath = SelectFile("Select Whisper Model", "Model files (*.bin;*.onnx)|*.bin;*.onnx|All files (*.*)|*.*");
        if (string.IsNullOrEmpty(whisperPath)) return;

        // 2. Select LLM model
        var llamaPath = SelectFile("Select LLM Model (GGUF)", "GGUF files (*.gguf)|*.gguf|All files (*.*)|*.*");
        if (string.IsNullOrEmpty(llamaPath)) return;

        // 3. Select Kokoro model
        var kokoroModelPath = SelectFile("Select Kokoro TTS Model", "ONNX files (*.onnx)|*.onnx|All files (*.*)|*.*");
        if (string.IsNullOrEmpty(kokoroModelPath)) return;

        // 4. Auto-detect voices folder (a que tiver mais arquivos .npy)
        string voicesPath = ResolveVoicesFolder(kokoroModelPath);
        if (!System.IO.Directory.Exists(voicesPath))
        {
            MessageBox.Show(
                "Voices folder not found. Searched in:\n" +
                "- Models/voices\n" +
                "- bin/.../voices\n\n" +
                "Please make sure the .npy voice files exist in one of these locations.",
                "Voices not found", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        // Load all models
        ViewModel.LoadModels(whisperPath, llamaPath, kokoroModelPath, voicesPath);
    }

    /// <summary>
    /// Auto-detecta a pasta voices procurando por arquivos .npy. Tenta, em ordem:
    /// 1) ./voices ao lado do executável (bin/Debug/.../voices) — onde KokoroSharp baixa
    /// 2) Models/voices na raiz do projeto
    /// 3) pasta voices ao lado do próprio kokoro.onnx selecionado
    /// </summary>
    private static string ResolveVoicesFolder(string kokoroModelPath)
    {
        var candidates = new List<string>();

        // 1) ao lado do executável (lugar padrão do KokoroSharp pós-download)
        var exeDir = System.IO.Path.GetDirectoryName(
            System.Reflection.Assembly.GetExecutingAssembly().Location);
        if (!string.IsNullOrEmpty(exeDir))
            candidates.Add(System.IO.Path.Combine(exeDir, "voices"));

        // 2) ao lado do kokoro.onnx
        var kokoroDir = System.IO.Path.GetDirectoryName(kokoroModelPath);
        if (!string.IsNullOrEmpty(kokoroDir))
            candidates.Add(System.IO.Path.Combine(kokoroDir, "voices"));

        // 3) Models/voices fixo
        candidates.Add(System.IO.Path.Combine(ModelsFolderPath, "voices"));

        // Retorna a primeira que tenha .npy de verdade
        foreach (var path in candidates)
        {
            if (System.IO.Directory.Exists(path) &&
                System.IO.Directory.GetFiles(path, "*.npy").Length > 0)
                return path;
        }

        // fallback: a primeira que pelo menos exista
        return candidates.FirstOrDefault(System.IO.Directory.Exists) ?? candidates[0];
    }

    /// <summary>Caminho fixo da pasta Models do projeto.</summary>
    private const string ModelsFolderPath =
        @"C:\Users\Adonai\Documents\Projetos\english-bot\LocalVoiceAssistant\Models";

    /// <summary>
    /// Resolve o caminho da pasta Models. Tenta:
    /// 1) o caminho fixo do projeto;
    /// 2) subir do bin/Debug até achar a pasta Models (caso o projeto seja movido);
    /// 3) Documents como último recurso.
    /// </summary>
    private static string ResolveModelsFolder()
    {
        if (System.IO.Directory.Exists(ModelsFolderPath))
            return ModelsFolderPath;

        // Sobe a partir do assembly procurando uma pasta Models
        var dir = System.IO.Path.GetDirectoryName(
            System.Reflection.Assembly.GetExecutingAssembly().Location);
        while (!string.IsNullOrEmpty(dir))
        {
            var candidate = System.IO.Path.Combine(dir, "Models");
            if (System.IO.Directory.Exists(candidate))
                return candidate;
            dir = System.IO.Path.GetDirectoryName(dir);
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    }

    /// <summary>
    /// Shows an OpenFileDialog with the given title and filter.
    /// </summary>
    private static string? SelectFile(string title, string filter)
    {
        var ofd = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            InitialDirectory = ResolveModelsFolder()
        };

        return ofd.ShowDialog() == true ? ofd.FileName : null;
    }

    #endregion

    /// <summary>
    /// Clean up ViewModel resources when window closes.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        ViewModel.Dispose();
        base.OnClosed(e);
    }
}
