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

## Personalizando o tutor

O system prompt fica em [`prompt.txt`](./prompt.txt) na raiz do projeto. O `LlamaService` relê esse arquivo **a cada mensagem**, então você pode editar o prompt enquanto o app está rodando — a próxima resposta da IA já usa a nova versão. Se o arquivo for deletado, o serviço cai num prompt default embutido no código.

## Consumo de VRAM

Com os três modelos carregados em GPU simultaneamente, o pico observado foi **~13 GB de VRAM**:

- **Llama-3.1-8B Q5_K_M** (32 layers full offload, contexto 8192) — ~7 GB
- **Whisper Large-V3-Turbo** (CUDA) — ~2 GB
- **Kokoro-82M** (ONNX CUDA) — ~1 GB
- **KV cache + buffers de inferência + ONNX session overhead** — ~3 GB

Em placas com menos VRAM dá pra ajustar:

- `GpuLayerCount` em `AppSettings.cs` (reduzir layers do Llama na GPU — cada uma economiza ~200 MB)
- `ContextSize` (8192 → 4096 corta metade do KV cache)
- Trocar o Llama Q5_K_M (~5.7 GB) por **Q4_K_M (~4.9 GB)** ou **IQ3_M (~3.8 GB)**

## Setup de desenvolvimento

Esse projeto foi desenvolvido e testado nesta máquina:

- **GPU:** NVIDIA RTX 5060 Ti 16 GB
- **CPU:** AMD Ryzen 5 5600
- **RAM:** 32 GB
- **OS:** Windows 11
