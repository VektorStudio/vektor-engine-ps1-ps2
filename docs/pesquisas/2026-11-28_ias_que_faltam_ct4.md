# As IAs que faltam (CT4, 28/11/2026)

Três buscas, pelo roteiro da seção 6 do `MAQUINA_E_IAS.md`:
- o modelo 3D que sai em partes separadas (a regra 14);
- uma voz em português expressiva;
- a animação do rosto pela fala.

A placa é a RX 9060 XT (RDNA4, 16 GB, ROCm no Windows, com o bug do fp32 grande, `2026-11-02_bug_rocm_rdna4.md`). O
jogo é comercial: a licença dos pesos conta, e a que exclui países também. **Nada foi baixado.** As medidas na placa
esperam o sim do usuário para baixar; até lá ficam "não medido" no `IA_LOCAL_MAPA.md`.

## 1. O modelo 3D em partes

| Modelo | O que entrega | Placa | Licença dos pesos | Para o projeto |
|---|---|---|---|---|
| PartPacker (NVIDIA, NeurIPS 2025) | da imagem, a forma com as partes inteiras e separadas (GLB), sem textura; pesos de 2,5 GB + 0,7 GB | CUDA (testado em 3090/4090) | **NVIDIA Non-Commercial** | fora: sem uso comercial |
| Hunyuan3D-Part (X-Part e P3-SAM, Tencent) | divide uma malha pronta em partes (P3-SAM) e refaz cada parte inteira (X-Part) | CUDA | Tencent Community License: **não vale na União Europeia, no Reino Unido e na Coreia do Sul** | fora pela regra do país (a mesma razão do Hunyuan-Paint em 02/11) |
| OmniPart (2025) | as caixas das partes e a forma de cada uma, sobre o TRELLIS | CUDA (herda o TRELLIS) | não achada; conferir o `LICENSE` do repositório | a conferir |
| HoloPart (2025) | completa as partes de uma malha já segmentada | CUDA | não achada; conferir | a conferir |
| PartCrafter (2025) | forma dividida em peças, sobre o TripoSG | CUDA, ≥ 8 GB | código MIT; pesos a conferir (já anotado em 02/11) | a conferir |

**Conclusão:** nenhuma IA aberta de partes tem hoje, ao mesmo tempo, os pesos com uso comercial claro e relato em AMD.
O caminho continua o da regra 14: a malha da IA (TRELLIS.2) como referência e as peças feitas à mão no Blender, pelo
MCP. **Próximo passo, com o sim do usuário:** abrir o `LICENSE` do OmniPart, do HoloPart e dos pesos do PartCrafter;
se algum for MIT ou Apache, medir na placa um objeto (o tempo, a VRAM e se as partes saem fechadas).

## 2. A voz em português expressiva

Hoje é o Kokoro (Apache-2.0, na CPU): vozes fixas em pt-BR, sem emoção à escolha e sem clonar.

| Modelo | O que entrega | Placa | Licença | Para o projeto |
|---|---|---|---|---|
| **Qwen3-TTS** (Alibaba, 01/2026; 0,6B e 1,7B) | português entre as 10 línguas; clonar a voz; desenhar a voz pela descrição em texto (a emoção) | 4 a 8 GB publicados (o 1,7B pede até 16 GB em uma fonte) | **Apache-2.0** (código e pesos) | **o 1º a medir** |
| Chatterbox Multilingual (Resemble AI) | português; o controle de exagero da emoção; clonar | CUDA; CPU possível | MIT | o 2º a medir; uma fonte diz que o projeto parou (conferir) |
| CosyVoice 2 (Alibaba) | multilíngue, clonar | CUDA | Apache-2.0 (fonte secundária; conferir) | reserva |
| IndexTTS2 (bilibili) | a melhor emoção publicada | CUDA | licença própria da bilibili: uso comercial só abaixo de limites e com contato | fora |
| XTTS-v2, F5-TTS pt-BR, Fish Speech | — | — | sem uso comercial (CPML / CC-BY-NC) | fora |

**Próximo passo, com o sim do usuário:** baixar o Qwen3-TTS 0,6B (o menor) e medir na placa:
- o tempo de uma fala de 5 s;
- a VRAM;
- se o ROCm aguenta, ou se fica na CPU;
- a mesma frase pela voz desenhada "assustada", "calma" e "gritando", ouvida pelo usuário.

## 3. O rosto pela fala

O que o console aguenta decide: o PS1 troca a boca por um quadro (sprite ou textura da boca); o PS2 pode mexer 5 a 9
formas da boca (blendshapes ou ossos) por quadro. Não precisa de IA pesada.

| Ferramenta | O que entrega | Placa | Licença | Para o projeto |
|---|---|---|---|---|
| **Rhubarb Lip Sync** | do WAV, as 6 a 9 bocas (A a H, X) com o tempo, em JSON; o modo `phonetic` serve para o português (menos preciso que o inglês) | CPU | MIT (conferir o `LICENSE` original) | **o 1º a medir**: serve o PS1 e o PS2 |
| NVIDIA Audio2Face-3D (v2.3 e v3.0) | do áudio, o rosto inteiro em blendshapes (compatível com o ARKit) e a emoção | ONNX-TensorRT (NVIDIA) | SDK MIT; pesos NVIDIA Open Model License (uso comercial permitido); o Audio2Emotion com licença própria | o rosto do PS2 em cena gravada; o TensorRT não roda na AMD: só a CPU pelo ONNX (conferir) |
| SadTalker e as cabeças falantes 2D | vídeo do rosto | CUDA | variadas | fora: vídeo, não animação para o console |

**Próximo passo, com o sim do usuário:** baixar o Rhubarb (~20 MB) e medir:
- o tempo de uma fala de 10 s do Kokoro;
- quantas bocas saem certas, conferidas a olho, contra a fala.

Se servir, o resultado vira a trilha de bocas da cena (o PS1, um quadro por boca; o PS2, o peso de cada forma).

## Fontes

- [PartPacker no Hugging Face (a licença)](https://huggingface.co/nvidia/PartPacker) e [a página da NVIDIA](https://research.nvidia.com/labs/cosmos-lab/partpacker/)
- [Hunyuan3D-Part no Hugging Face](https://huggingface.co/tencent/Hunyuan3D-Part)
- [OmniPart](https://omnipart.github.io) e [o artigo](https://arxiv.org/abs/2507.06165); [HoloPart](https://arxiv.org/abs/2504.07943)
- [Qwen3-TTS (o README)](https://raw.githubusercontent.com/QwenLM/Qwen3-TTS/HEAD/README.md) e [o cartão do modelo](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-1.7B-CustomVoice/blob/main/README.md)
- [IndexTTS (o repositório)](https://github.com/index-tts/index-tts) e [a licença da bilibili](https://scancode-licensedb.aboutcode.org/bilibili-model-ula-2025-09-09.html)
- [O guia de TTS aberto de 2026](https://tts.ai/blog/open-source-text-to-speech-guide-2026/)
- [NVIDIA Audio2Face-3D](https://github.com/NVIDIA/Audio2Face-3D) e [o v3.0 no Hugging Face](https://huggingface.co/nvidia/Audio2Face-3D-v3.0)
- [Rhubarb Lip Sync (espelho com a documentação)](https://github.com/wzpan/rhubarb-lip-sync)
