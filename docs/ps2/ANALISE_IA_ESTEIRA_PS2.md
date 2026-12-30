# Análise: as diretrizes de hardware e as IAs sugeridas para a engine de PS2

**Feita em:** 2026-10-13, a pedido do usuário, sobre o arquivo dele `pipeline_de_c_digo_ps2_e_megaprompt_para_engine_pr_pria.md`. Ele traz:
1. regras de hardware para o código da engine de PS2;
2. uma lista de IAs locais para gerar código;
3. uma esteira de assets: TRELLIS / SD 1.5 → Blender → TIM2 → `.PS2GEO`.

A regra do projeto continua valendo: **nenhuma IA nova entra sem o aval do usuário.** Este documento existe para ele decidir.

## 1. As regras de hardware: o que a engine já cumpre e o que foi feito

| Regra do arquivo | Como estava | O que foi feito |
|---|---|---|
| Geometria pela VU1, por pacotes da VIF1 em DMA de cadeia | **Já existia.** O microprograma próprio (`engines/ps2/modelo3d/src/vu1.vsm`) e a cadeia da VIF1 (`engines/ps2/modelo3d/src/vu1.c`): UNPACK por referência (REF: os vértices não são copiados), buffer duplo na memória da VU1 e XGKICK para o GS (PATH1). Provado no gate (VU1TEST, a tela igual à do EE) | Nada a refazer. Esta é a "rotina de renderização de malha para a VU1 em modo cadeia" pedida |
| Envio ao GS sempre por DMA em cadeia, tags alinhadas a 16 bytes | Já era assim: pacotes do libpacket/libpacket2, `__attribute__((aligned(16/64/128)))` | — |
| Nada de malloc/free durante o laço do jogo | Os pacotes e os buffers eram reservados na partida. **O Lua alocava a cada quadro** (o coletor de lixo dele) | `engines/ps2/modelo3d/src/arena.c`: o Lua roda numa área fixa de 1 MB. Quando ela acaba, dá erro no Lua (provado no LUATEST) |
| Skin com 1 ou 2 ossos por vértice | O personagem com esqueleto (DT-96) estava sendo feito com até 4 | **Até 2**: o C# guarda os 2 maiores pesos (`Ps2Personagem.MaxPesos`); o personagem.c soma 2 |
| 32 a 48 ossos por malha | — | O PS2 aceita até 128 (o skin é no EE, não na VU1: o limite de 48 vem da memória da VU1). Fica como aviso no manual |
| Texturas de 4 ou 8 bits com paleta (CLUT) | Já são de 8 bits com paleta CSM1 (objetos, fonte, personagem) | 4 bits não foi feito: dá metade da VRAM, mas só 16 cores (pode entrar se o usuário quiser) |
| Scratchpad (SPR) para dados temporários | Não usado | Não foi preciso: o skin e o mixer cabem com folga no tempo do quadro. Fica como otimização futura |
| C++ sem RTTI e sem exceções | Já é assim (`-fno-exceptions -fno-rtti` no `mundo_gl.cpp`) | — |

**Duas afirmações do arquivo que não conferem:**
- "4 ossos por vértice estouram o microcódigo da VU1": só valeria para um skin feito na VU1, e mesmo assim depende do microprograma. Aqui o skin é no EE.
- O compilador "GCC 3.2.2": o ps2dev usado é o GCC 15. O 3.2.2 é o do SDK antigo da Sony.

O arquivo também sugere indexar os manuais da Sony num RAG. **Isso não pode:** os manuais são confidenciais, e a regra do projeto é não usar material da Sony. Só a documentação aberta do ps2sdk serviria.

## 2. As IAs sugeridas: benefícios e malefícios

Máquina do usuário: AMD Radeon RX 9060 XT (sem CUDA; o Windows não diz se é a de 8 ou a de 16 GB), 32 GB de RAM e Ryzen 7 5700X. O projeto já tem o llama.cpp (MIT) e o Qwen2.5-1.5B na esteira de Produção IA.

| Ferramenta | Licença (conferida) | Benefício | Malefício | Recomendação |
|---|---|---|---|---|
| **Qwen2.5-Coder-14B-Instruct** (llama.cpp, Q4: ~9 GB) | Apache-2.0 (uso comercial livre) | Código C/C++ razoável, sem internet; dava para ligar ao Studio um "gerar script Lua do jogo a partir de uma frase", porque o Lua é seguro e o erro dele não derruba o jogo | 9 GB de download. Sem uma placa de 16 GB fica lento (minutos por resposta na CPU). Erra APIs do ps2sdk com frequência. Gerar C para o PS2 sem prova não serve (a regra 2 do projeto); só serviria com o gate depois | **Talvez**: só para scripts Lua no Studio, com o LUATEST/LUAJOGO conferindo |
| **Qwen2.5-Coder-32B** (Q4: ~20 GB) | Apache-2.0 | Melhor que o 14B | Não cabe numa placa de 16 GB: na CPU, muito lento. 20 GB de download | **Não** nesta máquina |
| **DeepSeek-Coder-V2-Lite-Instruct** (16B no total, 2,4B ativos; Q4: ~10 GB) | Código MIT; o modelo tem licença própria da DeepSeek, que permite uso comercial com regras de uso | Rápido (só 2,4B ativos), bom em código | Licença com restrições de uso para revisar. "Microcódigo de VU" é pouquíssimo representado no treino de qualquer modelo aberto: ele inventaria instruções. Os microprogramas da engine são pequenos e foram escritos e provados à mão | **Não** para microcódigo; empate com o Qwen-Coder para o resto |
| **Llama-3.1-8B-Instruct + RAG** | Llama 3.1 Community License (uso comercial com regras e o aviso "Built with Llama") | Buscar na documentação do ps2sdk em linguagem natural | Os manuais da Sony não podem entrar (confidenciais). A documentação aberta do ps2sdk já está ligada pelos documentos `docs/ps2/`. Licença mais restrita que a Apache | **Não** |
| **TRELLIS** (imagem → 3D com textura) | MIT (dois submódulos com outra licença) | Malhas 3D melhores que o TripoSR atual, já com textura | **Exige placa NVIDIA de 16 GB e CUDA, testado só no Linux**: não roda na placa AMD do usuário | **Não** nesta máquina |
| **Stable Diffusion 1.5** | CreativeML OpenRAIL-M (comercial com regras de uso) | Imagens e texturas | O projeto já usa o FLUX.1-schnell (Apache-2.0), que é melhor e tem licença mais simples | **Não** (seria trocar para pior) |
| **Blender sem janela** (diminuir malhas) | GPL (como ferramenta de fora não contamina o jogo) | Diminuição de malha muito boa | ~300 MB a mais. A engine já tem diminuição própria (`src/Ps1Engine.Core/Scene/MeshLod.cs`) e o limite de triângulos já é conferido no C# | **Não** agora; só se a diminuição atual não bastar |
| **TIM2** (formato de textura) | Formato da Sony | — | A engine já tem o formato dela (8 bits + CLUT CSM1, pronto para o GS) e o PACOTE.BIN alinhado. TIM2 não traria nada | **Não** |
| **`.PS2GEO`** (formato binário de malha) | — | — | É o que o `PACOTE.BIN` e o `personagem_ia.c` já fazem (dados alinhados a 16, prontos para o DMA) | **Não** (já existe) |

## 3. Resumo para decidir

- **Feito, porque as regras de hardware pedem:**
  - o Lua sem `malloc` no laço do jogo;
  - o skin com no máximo 2 ossos;
  - a renderização pela VU1 em cadeia, que já existia e foi conferida.
- **Implementado (2026-10-14, aval do usuário):** o Qwen2.5-Coder-14B gera o `scripts/jogo.lua` na janela de PS2 do Studio (`src/Ps1Engine.Core/Ps2/Ps2ScriptIa.cs`), conferido no Lua de 32 bits do PC (`tools/ps2_lua/validar.lua`) e no jogo (LUAJOGO). Ver [COMO_CRIAR_JOGOS_PS2.md](COMO_CRIAR_JOGOS_PS2.md), seção 9.
- **A única IA nova que vale a pena estudar:** o **Qwen2.5-Coder-14B** (Apache-2.0), para gerar **scripts Lua** dentro do Studio. A prova automática fica com o LUATEST/LUAJOGO no gate. Custo: ~9 GB de download e uma resposta lenta, se a placa for a de 8 GB.
- **As outras não compensam** nesta máquina ou neste projeto: TRELLIS (precisa de NVIDIA), SD 1.5 (o FLUX já é melhor), Llama com RAG (os manuais da Sony não podem entrar), Qwen-32B (não cabe), Blender e TIM2 (já temos o equivalente).

## Feito em 2026-10-14

- **Depth-Anything V2 Small** (Apache-2.0, ONNX do onnx-community, 99.060.839 bytes, SHA-256
  `afb6a5c28f3b6bf1618c6e43f02073ef9dfdc70e937502d51603e57b0a1df10c`): o relevo do terreno a partir de uma foto, no
  onnxruntime do Python da Produção IA, ~1 s no processador (`src/Ps1Engine.Core/Ps2/Ps2Relevo.cs`,
  `tools/ia_workers/relevo_depth.py`). As variantes Base e Large têm licença não comercial (CC-BY-NC-4.0) e **não** são
  usadas.
- O pontilhado ordenado (Bayer 4x4) das texturas de 4 bits é o da própria esteira (`IaPosProcesso.Pixelate`): nenhuma IA
  nova.

## Ficou para decidir

**Decisão do usuário (2026-10-17, DT-99):** seguir com o **TripoSR** (as malhas) e o **FLUX.1-schnell** (as imagens e as
texturas), e com o **Stable Fast 3D** quando os pesos chegarem (DT-117: a licença no Hugging Face e o registro na
Stability são do usuário). **Sem o TRELLIS** (pede placa NVIDIA; a desta máquina é AMD) e **sem o FreeMoCap** (licença
AGPL-3.0). O resto da tabela abaixo fica como está: o SD 1.5/ComfyUI, o Blender sem janela e o TIM2/.PS2MDL só entram se
aparecer um caso que a esteira de hoje não resolva.

| Ferramenta | Por que não entrou | Caminhos para decidir |
|---|---|---|
| **TRELLIS** (Microsoft, malha 3D a partir de imagem) | Precisa de placa NVIDIA (CUDA; usa bibliotecas como o spconv e o nvdiffrast); a placa desta máquina é uma AMD RX 9060 XT | **Decidido (2026-10-17): não usar.** Segue o TripoSR (MIT, já na esteira) e o Stable Fast 3D quando os pesos chegarem |
| **FreeMoCap** (animação a partir de vídeo) | Licença **AGPL-3.0** (usar como programa à parte é possível, mas o código não pode entrar no projeto) e saída em BVH, que precisaria ser reaproveitada no nosso esqueleto (retargeting) | **Decidido (2026-10-17): não usar** (AGPL) |
| **Stable Diffusion 1.5 / ComfyUI** | O FLUX.1-schnell (Apache-2.0) já gera as imagens e as texturas | Só se o usuário quiser um estilo que o FLUX não alcança |
| **Blender sem janela** (redução de malhas) | O `MeshLod` próprio já reduz as malhas para o limite do PS2 | Só se aparecer um caso que o `MeshLod` não resolva |
| **TIM2 / .PS2MDL** | O projeto já tem os formatos dele: o C gerado (`modelos_ia.c`) e o `PACOTE.BIN` do disco | Só se for preciso trocar arquivos com outras ferramentas |

**Conferência no código (2026-10-19, DT-99):** tudo o que foi decidido já está no código; nada novo a fazer.
- **TripoSR e FLUX.1-schnell:** são a esteira de hoje (`src/Ps1Engine.Core/Producao/IaFerramentas.cs`; os modelos em
  `tools/ia/modelos/triposr` e `flux1-schnell-Q4_K_S.gguf`).
- **Stable Fast 3D quando os pesos chegarem:** o motor automático já escolhe o SF3D sozinho quando os arquivos dele existem
  (`IaFerramentas.MotorModelagem`; a escolha à mão fica no `config.ini`, DT-121). Os pesos ainda não estão no PC: falta o
  usuário aceitar a licença no Hugging Face e entrar com o `hf auth login` (DT-117).
- **Sem TRELLIS:** nenhuma linha do TRELLIS no código.
- **Sem FreeMoCap dentro do projeto:** o código dele não entrou. Depois, em 17/10, o usuário aprovou usá-lo como programa
  de fora, instalado no PC (DT-141, `src/Ps1Engine.Core/Ps2/Captura/CapturaPc.cs`, `FreeMoCapPonte`): isso não contradiz a
  DT-99, que era sobre pôr o FreeMoCap (AGPL) na esteira.
