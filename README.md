# English Tutor AI

Desktop voice assistant em WPF (.NET 10) que funciona como tutor de conversação em inglês — tudo rodando **local** na GPU, sem API externa.

## Pipeline

`🎤 Microfone → Whisper (STT) → Llama-3.1-8B (LLM) → Kokoro (TTS) → 🔊 Áudio`

## Stack

- **STT:** [Whisper.net](https://github.com/sandrohanea/whisper.net) — `ggml-large-v3-turbo.bin`
- **LLM:** [LLamaSharp](https://github.com/SciSharp/LLamaSharp) + CUDA 12 — `Meta-Llama-3.1-8B-Instruct-Q5_K_M.gguf`
- **TTS:** [KokoroSharp](https://github.com/Lyrcaxis/KokoroSharp) (ONNX Runtime CUDA) — `kokoro.onnx`
- **VAD:** [SileroVad](https://github.com/snakers4/silero-vad)
- **Áudio:** NAudio

## Requisitos

- Windows 10/11
- .NET 10 SDK
- GPU NVIDIA com CUDA 12.x + cuDNN 9.x (a pasta `bin` do cuDNN precisa estar no `PATH`)
- ~10 GB de espaço em disco para os modelos

## Modelos

Os arquivos de modelo **não estão no repositório** (`.gitignore` os exclui). Coloque manualmente em `LocalVoiceAssistant/Models/`:

- `ggml-large-v3-turbo.bin` — [Hugging Face](https://huggingface.co/ggerganov/whisper.cpp)
- `Meta-Llama-3.1-8B-Instruct-Q5_K_M.gguf` — [Hugging Face](https://huggingface.co/bartowski/Meta-Llama-3.1-8B-Instruct-GGUF)
- `kokoro.onnx` — [GitHub Release](https://github.com/taylorchu/kokoro-onnx/releases/download/v0.2.0/kokoro.onnx)

As vozes (`.npy`) do Kokoro são baixadas automaticamente no primeiro run.

## Como rodar

```powershell
dotnet build
dotnet run --project LocalVoiceAssistant
```

Na UI, clique em **Load Models** e selecione os três arquivos. A pasta `voices/` é auto-detectada.
