# As IAs da placa AMD

O aval é de 2026-10-16. São três IAs a mais na Produção IA. Rodam no computador, sem internet depois de instaladas, e na placa **AMD Radeon RX 9060 XT** (16 GB) pelo PyTorch oficial da AMD para Windows.

| IA | Para que serve no projeto | Onde entra | Licença |
|---|---|---|---|
| **Stable Audio Open 1.0** | Efeito sonoro pela descrição em inglês (porta rangendo, trovão, passos na madeira) | PS1: aba 🔊 Sons, "Efeito por IA". PS2: janela do PS2, 🔊 Som → 💥 Efeitos e ambiente. CLI: `ps1cli ia efeito` | Stability AI Community License |
| **Stable Fast 3D** | 2º motor da Modelagem: a malha já vem com o UV aberto e a textura assada nele | 🤖 Criar com IA, Modelagem, "motor". CLI: `ps1cli ia objeto ... --modelagem sf3d` | Stability AI Community License |
| **Qwen3-Coder-30B-A3B** | Opção do gerador de scripts Lua do PS2 | Janela do PS2, 📜 Lógica (Lua). CLI: `ps1cli ps2 script ... --modelo qwen3` | Apache-2.0 |

## Licença da Stability AI (o que você precisa saber para vender)

- O uso comercial é **grátis enquanto a sua receita anual ficar abaixo de US$ 1 milhão**.
- Para isso, você precisa fazer o **registro** em stability.ai/community-license.
- O que a IA gera (o som, o modelo 3D) **é seu**.
- Nos créditos do jogo, ponha **"Powered by Stability AI"**. O Studio lembra disso ao gerar.
- Os pesos não vêm sozinhos. Antes de baixar, você precisa:
  1. aceitar a licença na página de cada modelo no Hugging Face;
  2. entrar com o seu token de leitura (`tools/ia/rocm/Scripts/hf.exe auth login`).

  Isso só você pode fazer; o Claude não digita senha nem token.

## Instalação

```
sh tools/ia_workers/instalar_amd.sh          # Python 3.12, PyTorch da AMD, Stable Fast 3D e, com o login, os pesos
sh tools/ia_workers/instalar_amd.sh qwen3    # e o Qwen3-Coder (18,6 GB, conferido pelo SHA-256)
```

Tudo fica em `tools/ia/`, fora do git:

| Pasta | O que tem |
|---|---|
| `python312/` | O Python 3.12.10, que não mexe no PATH nem nos outros Pythons |
| `rocm/` | O PyTorch 2.9.1 + ROCm 7.2.1, das rodas de repo.radeon.com. Pede o driver Adrenalin 26.2.2 ou mais novo |
| `sf3d/` | O código do Stable Fast 3D |
| `modelos/` | Os pesos |

### As extensões C++ do Stable Fast 3D

O texture_baker e o uv_unwrapper são compilados só para o processador, com o MSVC. A rede roda na placa; só o "assar" da textura fica no processador. Para compilar no Windows com a roda da AMD foram precisos três ajustes, todos guardados em [`tools/ia_workers/amd/`](../tools/ia_workers/amd/):

1. **[`sf3d_windows.patch`](../tools/ia_workers/amd/sf3d_windows.patch):** o build sem o ninja. O ninja quebra com o espaço em "vektor-engine-ps1-ps2".
2. **[`sf3d_build.cmd`](../tools/ia_workers/amd/sf3d_build.cmd):** as opções do compilador vão pela variável `CL`, porque o PyTorch 2.9 não as injeta no build sem o ninja. São estas: C++17, OpenMP e o nome do módulo `TORCH_EXTENSION_NAME=_C`. Ele roda pelo caminho curto (8.3) da pasta.
3. **[`sf3d_msvc_fix.h`](../tools/ia_workers/amd/sf3d_msvc_fix.h):** o `c10.dll` da AMD não exporta o construtor herdado de `c10::ValueError`. O `TORCH_CHECK_VALUE` passa a ser o `TORCH_CHECK`, e a única diferença é o tipo do erro no Python.

Prova, em 2026-10-16:
- `import texture_baker, uv_unwrapper` funciona;
- `torch.ops.texture_baker_cpp.rasterize` existe;
- `torch.cuda.get_device_name(0)` = `AMD Radeon RX 9060 XT`.

O aviso "Unknown command line argument 'SDK'" vem do detector de placa do ROCm, que se perde com o espaço no caminho. A placa é achada mesmo assim.

## Como cada uma entra nas engines

**Efeito sonoro** (`src/Ps1Engine.Core/Producao/IaEfeitos.cs`, trabalhador `tools/ia_workers/stableaudio_efeitos.py`):

- **PS1:** o WAV fica em `<projeto>/sons_ia/<nome>.wav` e aparece na lista da aba Sons como a amostra `ia:<nome>.wav`, na família "IA (Stable Audio Open)". O build dos sons (`GameSounds`) faz o VAG na taxa, no corte e no volume da vaga escolhida, como qualquer outra amostra.
- **PS2:** o WAV fica em `assets/sons_ia/`, para refazer. O VAG mono vai para `assets/sons/<nome>.vag`, a 22050 Hz (`Ps2Projeto.TaxaEfeitos`). No Lua, o som toca com `ps2.som("sons/<nome>")`.
- **Limites:** o nome tem até 12 letras minúsculas, números ou `_`; a duração vai de 0,5 a 8 s. Um som mudo é recusado.

**Modelagem pelo Stable Fast 3D** (`IaOrquestrador.ModelarAsync`, trabalhador `tools/ia_workers/sf3d_malha.py`):

- **A malha:** a IA recebe o número de vértices do tipo (as faces do tipo ÷ 2). Assim a malha já chega no limite do console, com a UV de cada canto.
- **A UV no low-poly:** quando o Y é invertido, os cantos 2 e 3 do triângulo trocam de lugar, e a UV troca junto (`IaPosProcesso.LowPoly`).
- **O arquivo:** o `malha.obj` passa a levar `vt` e `f v/vt` (`Obj`/`LerObj`). Por isso todo lugar que lê a malha, no PS1 e no PS2, recebe a UV.
- **A textura:** a textura assada vira a do console: PS1 com 64×64 e 16 cores (TIM de 4 bits); PS2 no lado do tipo, com 256 cores.
- **Escolha do motor:** o automático usa o Stable Fast 3D quando ele está instalado; senão, o TripoSR, como antes.
- **Fundo da imagem:** é recortado pelo branco, sem o rembg, porque o modelo padrão do rembg (BRIA RMBG-2.0) é não comercial.
- **Na ficha:** o `objeto.json` guarda o motor usado em `motorModelagem`.

**Modelagem pelo Hunyuan3D-2mini** (DT-140; `IaOrquestrador.HunyuanAsync`, trabalhador `tools/ia_workers/hunyuan_forma.py`):

- **Só escolhido à mão** (o 4º item do "motor" na aba, `ia_motor_modelagem = hunyuan` no config.ini ou `ps1cli ia objeto ... --modelagem hunyuan`): a licença da Tencent (Tencent Hunyuan 3D 2.0 Community License) não vale na União Europeia, no Reino Unido e na Coreia do Sul, e quem distribuir leva o NOTICE. O automático continua o Stable Fast 3D ou o TripoSR.
- **Só a forma:** a textura do Hunyuan pede uma extensão CUDA. O trabalhador grava a malha em JSON (`--json`) nos eixos do TripoSR; o Studio pinta cada vértice pela imagem da vista (`IaHumano.CoresPelaVista`: a caixa da malha vista de frente casa com a caixa da maior peça da imagem) e reduz como os outros. No personagem por IA (PS2), a textura sai da projeção da imagem, como no TripoSR.
- **A memória:** o Studio liga `TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL=1` (a atenção que economiza memória da AMD). Sem ela, a rodada pediu 18,8 GB na placa de 16 GB e levou 51 min.

## Medições

**Hunyuan3D-2mini na RX 9060 XT** (2026-10-19, a placa sem nenhuma outra sessão; 5 passos, resolução 256; o modelo já carregado uma vez antes na máquina):

| Rodada | Tempo no trabalhador | Tempo total (com o Python subindo) | Placa (pico alocado / reservado) | RAM (pico) | Malha |
|---|---|---|---|---|---|
| O barco do Farol, a atenção padrão | 3.066 s (51 min) | 3.088 s | 13.974 / 18.814 MB | 10.303 MB | 158.146 faces |
| O barco, com `TORCH_ROCM_AOTRITON_ENABLE_EXPERIMENTAL=1` | 129 s | 188 s | 4.523 / 5.044 MB | 8.892 MB | 158.282 faces |
| Uma bola e uma caixa (a conferência dos eixos), com a variável | 88 s | 143 s | 4.523 / 5.044 MB | 11.710 MB | 289.384 faces |
| O barco de novo, com a variável | 90 s | 114 s | 4.523 / 5.044 MB | 11.915 MB | 158.282 faces |

A difusão em si leva 3 s com a variável (77 s por passo sem ela). A rodada de verdade pela Produção IA (`ps1cli ia objeto barco ... --etapas modelagem --modelagem hunyuan`) levou 2 min 51 s e deu 1.918 faces. Uma rodada sem a variável, antes desta medida, caiu logo depois de carregar o modelo, sem mensagem.

**Gerador de scripts do PS2.** A comparação foi em 2026-10-16, com 6 pedidos iguais pelo `ps1cli ps2 script`:

| Modelo | Passaram na conferência | Tentativas no total | Tempo por pedido |
|---|---|---|---|
| Qwen2.5-Coder-14B (Q4_K_M, todo na placa) | **6 de 6** | 7 | 21 a 38 s |
| Qwen3-Coder-30B-A3B (Q4_K_M, `--n-cpu-moe 4`) | 5 de 6 | 10 | 63 a 297 s |

Decisão: o **Qwen2.5 continua o padrão**. O Qwen3 fica como opção.

**Stable Audio Open e Stable Fast 3D:** ⏳ **ainda sem medição na placa**. Os pesos dependem do aceite da licença e do login no Hugging Face (DT-117). As engines e os testes estão prontos:
- `tests/Ps1Engine.Tests/IaAmdTests.cs` e `tests/Ps2Engine.Tests/Ps2IaAmdTests.cs` usam o executor falso;
- o tempo e a memória de verdade entram aqui depois da primeira geração.
