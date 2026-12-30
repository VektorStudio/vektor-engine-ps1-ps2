"""
tools/verify/ps2.py - gate "ps2": a engine de PS2 (engines/ps2, separada da do PS1) compila e roda.

Numa cópia limpa de engines/ps2 (só arquivos do git), compila o modelo3d com o ps2dev e roda no emulador Play! três vezes:
  1. o modelo como vem (sem objetos da Produção IA): MODELTEST SKIP e TEXTEST SKIP;
  2. com dois objetos de teste gerados aqui em src/modelos_ia.c: uma pirâmide com textura de 8 bits (xadrez magenta e
     ciano, paleta na ordem CSM1 do GS) e uma pirâmide só com cores: MODELTEST OK 2 e TEXTEST OK 1; e um som de
     teste em src/sons_ia.c (1 s de ADPCM a 24000 Hz, no formato APCM do audsrv): SOMTEST OK (o SPU2 tocou o som até
     o fim no tempo certo). Na rodada 1, SOMTEST SKIP.
  3. o disco: um objeto da Produção IA de verdade (malha.obj, textura.png e uma fala em VAG, montados aqui) vai em
     assets/ia; o "ps1cli ps2 iso" compila o build do disco (assets fora do ELF) e grava a ISO9660 com o PACOTE.BIN, que
     é relida aqui por um leitor próprio (o Primary Volume Descriptor, os diretórios, o SYSTEM.CNF com o BOOT2, o
     JOGO.ELF igual ao compilado e o arquivo de teste); o Play! dá boot pelo disco (--disc) e o jogo tem de vir de
     cdrom0:, dar DISCOTEST OK (leu o arquivo do disco, todos os bytes certos) e PACOTETEST OK (1 objeto e 1 som do
     pacote), e o MODELTEST, o TEXTEST e o SOMTEST com o que veio do pacote. Nas rodadas 1 e 2, que rodam o ELF de fora
     do disco, DISCOTEST e PACOTETEST dão SKIP.
A VU1: o modelo desenha pela VU1 (microprograma próprio, src/vu1.vsm) o que está inteiro na tela; as rodadas exigem
VU1TEST OK (triângulos pela VU1). A rodada 2 roda de novo com DESENHO=ee (tudo pelo recorte do EE, VU1TEST SKIP) e a tela
tem de sair igual (no máximo 0,5% dos pixels diferentes em mais de 8 num canal). E de novo com DESENHO=ps2gl (a
biblioteca ps2gl, LGPL-2.1): os mesmos autotestes, as cores exatas da textura e do texto, e no máximo 5% dos pixels
diferentes da VU1 (o ps2gl arredonda as bordas de outro jeito).
Em cada rodada lê host:ps2engine.log e exige os autotestes (BOOT_OK, INIT_GS_OK, VRAMTEST, MATHTEST, CARTAOTEST,
TEXTOLOAD, TEXTOTEST, JOGADORTEST, ANIMTEST (o personagem animado do jogador), LUATEST, PADTEST, DRAWTEST, TELATEST, FRAME 300) sem nenhum FAIL. O Lua: na rodada 1
o modelo não tem script (LUAJOGO SKIP). A música: MUSICATEST (o mixer próprio com um seno de teste: o tom de 2 notas,
o silêncio no fim e o custo de 16 vozes) em todas as rodadas; a 3ª põe o MIDI e o SoundFont de teste do modelo em
assets/musica (o Ps2Musica do C# gera o musica_ia.c; com o FluidR3_GM baixado, só o MIDI, e o piano vem do SoundFont livre
padrão) e o jogo tem de dar MUSICA OK (6 eventos, as zonas, notas tocadas e
som saindo para o audsrv). O vídeo: VIDEOTEST (o clipe de teste em Theora, decodificado no EE, 30
quadros com as 3 cores certas) em todas as rodadas; MPEGTEST (o clipe de teste em MPEG-2, 128x96, decodificado no IPU:
24 quadros, o libmpeg não entrega o último, e a cor do meio) e MPEGGRANDE (640x448: 1120 macroblocos, a conversão de cor
em 2 pedaços; a cor do meio e a do último macrobloco) em todas (no ps2gl o quadro sai do IPU em linhas e vira uma
textura do ps2gl: "MPEG-2 no IPU + ps2gl"); a rodada 2 (e a do
desenho ee e a do PCSX2) toca uma intro em MPEG (INTRO OK 24 quadros, MPEG no IPU), a do ps2gl uma em Theora, e a 3ª põe
o clipe Theora como intro do projeto (assets/video/intro.ogv, que vai para VIDEO/INTRO.OGV no disco: INTRO OK 30); o som
das intros (Vorbis no EE, pelo fluxo do audsrv): o .ogg de teste junto do MPEG e o Vorbis dentro do .ogv ("com som");
VIDEOSOM (o Vorbis do clipe de teste: 24000 Hz, ~1 s, lá 440 Hz) em todas as rodadas; na 2 o gate escreve o src/script_jogo.c e na 3 põe o scripts/jogo.lua para o
gerador do C# (Ps2Projeto.GerarScript); nas duas o script lê o jogador no quadro 30 (tem de ser 0, 0, -4, no chão) e
escreve no registro, e o jogo dá LUAJOGO OK (60 quadros sem erro de Lua). O JOGADORTEST registra a posição
do jogador em 8 pontos de um roteiro fixo; este gate refaz o roteiro com as mesmas regras (jogador.h) em Python e compara
com 1 cm de folga. O TEXTOTEST desenha um texto em amarelo
puro e conta, na tela lida da VRAM, os pixels amarelos: têm de ser os pixels de cor cheia que o Studio contou no atlas. O TELATEST é o jogo lendo a própria tela de volta da VRAM do GS e
gravando host:ps2tela.ppm; este gate abre as duas imagens e confere: 640x448, não é uma cor só, e a da rodada 2 tem
pixels diferentes da rodada 1 na região onde as pirâmides ficam (foram desenhadas de verdade) e as duas cores da
textura, exatas, aparecem na tela (a textura e a paleta chegaram à VRAM e o GS as usou).

4ª rodada (opcional), o PCSX2: se o PCSX2 estiver instalado e tiver a BIOS do console do usuário, o mesmo jogo da
rodada 2 roda nele também (pelo "ps1cli ps2 run --emulador pcsx2", com a pasta de dados da engine). Antes, o cartão de
memória do PCSX2 é formatado pelo leitor próprio da engine (Ps2Cartao.cs, reescrito do mymc) e recebe um save gravado
por ele (DOPC.SAV); o jogo, pela BIOS de verdade, tem de ler esse save (CARTAOPC OK) e deixar o PROVA.SAV, que o
"ps1cli ps2 cartao" lê depois e confere byte a byte. O PCSX2 da engine liga um teclado e um mouse USB: o USBTEST tem de
ver o teclado aberto e 1 mouse (no Play!, que não emula USB, basta a pilha USB subir). O IOPPATCH tem de dar OK (a BIOS
de verdade precisa do remendo do LOADFILE para carregar os módulos de dentro do ELF). Exige os mesmos autotestes e as
cores exatas da textura na tela.
Sem o PCSX2 ou sem a BIOS, a rodada não roda e o motivo vai nos detalhes (o PCSX2 é opcional; o Play! é o obrigatório).

Ferramentas (tools/ps2, instaladas por tools/ps2_setup/instalar.sh): sem elas o gate dá SKIP (nunca PASS).
"""
from __future__ import annotations

import ctypes
import os
import re
import json
import shutil
import subprocess
import time
from pathlib import Path

ESPERA_MAX = 300      # segundos, no total, por rodada
SEM_PROGRESSO = 30    # segundos sem nenhuma linha nova no registro = o jogo travou
MARCAS = ["BOOT_OK", "INIT_GS_OK", "VRAMTEST OK", "MATHTEST OK", "JOGADORTEST OK", "ANIMTEST OK", "RECORTETEST OK", "CARTAOTEST OK", "TEXTOLOAD OK", "TEXTOTEST OK", "LUATEST OK", "MUSICATEST OK", "USBTEST OK", "VIDEOTEST OK", "VIDEOSOM OK", "PADTEST OK", "DRAWTEST OK", "TELATEST OK", "FRAME 300"]

# o script Lua de teste: lê a posição do jogador no quadro 30 (o começo é 0, 0, -4) e escreve no registro e no HUD;
# um erro de Lua daria LUAJOGO FAIL
LUA_TESTE = '''local q0
function iniciar() q0 = ps2.quadro() end
function quadro(n)
  if n == 30 then
    local x, y, z, chao = ps2.jogador()
    ps2.log(string.format("gate %s x=%.1f y=%.1f z=%.1f chao=%s botao_x=%s", NOME, x, y, z, tostring(chao), tostring(ps2.botao("x"))))
    -- longe da faixa e da cor do TEXTOTEST (amarelo, y=64); PM6: quebrado em 400 px e centralizado, com a sombra (a foto mostra)
    ps2.texto(3, 120, 290, "Lua " .. NOME .. ": o texto do HUD quebrado e centralizado", 90, 110, 128, 400, true)
    -- o sprite de um atlas que o jogo não tem (nil) e o som pelo nome (o "teste/tom" é o 0 nas rodadas com objetos)
    ps2.log(string.format("gate2 %s sprite=%s som=%s", NOME, tostring(ps2.sprite("nao_existe", 0, 0, 0)), tostring(ps2.som_id("teste/tom"))))
    -- a camada 2D: o retângulo e a barra guardados (e apagados logo, para não cobrir a tela dos testes); a imagem de um atlas que não existe recusada
    local ret, bar, img = ps2.retangulo(31, 0, 0, 4, 4, 255, 0, 0), ps2.barra(30, 0, 0, 4, 4, 0.5, 0, 255, 0), ps2.imagem2d(29, "nao_existe", 0, 0, 0)
    ps2.camada2d_limpar()
    ps2.log(string.format("gate3 %s ret=%s barra=%s img=%s", NOME, tostring(ret), tostring(bar), tostring(img)))
    -- os avisos de terceiros (as licenças) que o jogo põe nos créditos
    local av = ps2.creditos_avisos()
    ps2.log(string.format("gate4 %s avisos=%d %s", NOME, #av, av[1]))
    -- o HTTPS pelo Lua (RM2): sem HTTPS=sim, nil e o porquê; com, o pedido abre e, sem a rede ligada, vira erro no quadro seguinte
    HID, HERR = ps2.https_pedir("https://example.com/")
    ps2.log(string.format("gate5 %s https_pedir=%s %s", NOME, tostring(HID), tostring(HERR)))
    -- o WebSocket pelo Lua (RM3): o mesmo caminho, no lugar seguinte
    WID, WERR = ps2.ws_abrir("wss://exemplo.org/lobby")
    ps2.log(string.format("gate7 %s ws_abrir=%s %s", NOME, tostring(WID), tostring(WERR)))
    -- o ENet pelo Lua (RM4): sem a rede ligada, recusado com o porquê (com e sem a rede no build)
    local ok, emsg = ps2.enet_conectar("192.168.0.10", 27300)
    local est = ps2.enet_estado()
    ps2.log(string.format("gate9 %s enet_conectar=%s estado=%s %s", NOME, tostring(ok), est, emsg))
  end
  if n == 33 and HID then
    local e, cod, msg = ps2.https_estado(HID)
    ps2.log(string.format("gate6 %s https_estado=%s codigo=%d %s", NOME, e, cod, msg))
    ps2.https_soltar(HID)
  end
  if n == 33 and WID then
    local e, _, msg = ps2.https_estado(WID)
    ps2.log(string.format("gate8 %s ws_estado=%s mandar=%s receber=%s %s", NOME, e, tostring(ps2.ws_mandar(WID, "oi")), tostring(ps2.ws_receber(WID)), msg))
    ps2.ws_fechar(WID)
  end
end
'''


# as faixas da música da rodada do disco (item 49i): a troca para a "tema_chefe" (composta pelo ps1cli) com meio segundo de fade
LUA_MUSICA = '''local quadro_cine = quadro
function quadro(n)
  quadro_cine(n)
  if n == 125 then ps2.log("MUSICALUA trocou " .. tostring(ps2.musica("tema_chefe", true, 0.5))) end
  if n == 180 then ps2.log("MUSICALUA atual=" .. tostring(ps2.musica_atual()) .. " faixas=" .. #ps2.musica_faixas()) end
  -- a faixa em áudio (item 42a): o Vorbis do disco no lugar do MIDI
  if n == 240 then ps2.musica("zz_audio", true, 0) end
  if n == 290 then ps2.log("MUSICALUA audio atual=" .. tostring(ps2.musica_atual())) end
end
'''


# o morph do personagem da rodada do disco (DT-102): os alvos do GLB de teste pelo Lua; no quadro 60 o "esticar" e o 2º
# ligados (2 quadros desenhados pela entrada de morph da VU1) e desligados no 62
LUA_MORPH = '''local quadro_morph = quadro
function quadro(n)
  quadro_morph(n)
  if n == 60 then
    ps2.log("MORPHLUA morphs=" .. table.concat(ps2.morphs(), ",") .. " esticar=" .. tostring(ps2.morph("esticar", 0.7)) ..
            " nada=" .. tostring(ps2.morph("nada", 1)) .. " n2=" .. tostring(ps2.morph(2, 0.3)) .. " n9=" .. tostring(ps2.morph(9, 1)) ..
            " pesos=" .. tostring(ps2.morph_pesos({esticar = 0.7, alargar = 0.3})))
  end
  if n == 62 then ps2.morph("esticar", 0) ps2.morph(2, 0) end
end
'''


# item 53 (o editor de personagem): o script da rodada do editor. No quadro 90 a paleta do jogador (4 na VRAM: a base e
# 3 variações) e a de um ator criado na hora (3 paletas); os valores fora da faixa têm de ser recusados
LUA_EDITOR = """function iniciar() ps2.fantasma("gravar") end
function quadro(n)
  -- F62: o fantasma só desenha com o jogador importado (o skin pela VU1): a fita dos quadros 0 a 60 tocada no lugar dele
  if n == 60 then ps2.fantasma("tocar") end
  if n == 150 then ps2.log("FANTASMAED desenhos=" .. ps2.fantasma("desenhos")); ps2.fantasma("parar") end
  -- F60: o 1o osso que solta um membro (o pedaco sai da junta); no quadro seguinte o corpo volta
  if n == 100 then
    local t = 0
    for b = 2, 60 do t = ps2.soltar_membro(b); if t > 0 then break end end
    ps2.log("MEMBROED tris=" .. t)
  end
  if n == 101 then ps2.log("MEMBROED volta=" .. ps2.soltar_membro(-1)) end
  if n == 90 then
    local e = ps2.entidade("npc", 0, 0, 4)
    local ok_ator = e ~= nil and ps2.entidade_ator(e, "npc")
    ps2.log("EDITORLUA paletas=" .. tostring(ps2.paleta()) .. " trocou=" .. tostring(ps2.paleta(2)) .. " fora=" .. tostring(ps2.paleta(9)) ..
            " ator=" .. tostring(ok_ator) .. " npc2=" .. tostring(e ~= nil and ps2.entidade_paleta(e, 2)) ..
            " npc7=" .. tostring(e ~= nil and ps2.entidade_paleta(e, 7)) .. " base=" .. tostring(ps2.paleta(0)))
    if e then ps2.entidade_apagar(e) end
  end
end
"""


# a cena cinematográfica da rodada do disco (item 49h): a "gate" do cinematicas.json, tocada pelo Lua no quadro 205
LUA_CINE = '''local quadro_gate = quadro
function quadro(n)
  quadro_gate(n)
  if n == 205 then ps2.log("CINELUA tocou " .. tostring(cinematica_tocar("gate"))) end
end
function cinematica_fim(nome) ps2.log("CINELUA fim " .. nome .. " tocando=" .. tostring(ps2.cinematica_tocando())) end
'''


def _intro_c(video: bytes, formato: int, som: bytes = b"") -> str:
    """O src/video_intro.c com a intro (o mesmo formato do Ps2Projeto.GerarVideos): formato 0 = Theora, 1 = MPEG; som: o
    Ogg Vorbis que acompanha o MPEG (vazio = mudo)."""
    s = som or b"\0"
    return ("#include \"tela_video.h\"\n\nconst unsigned char g_VideoIntro[%d] __attribute__((aligned(64))) = {%s};\n"
            "const int g_VideoIntroTamanho = %d;\nconst int g_VideoIntroFormato = %d;\n"
            "const unsigned char g_VideoIntroSom[%d] __attribute__((aligned(64))) = {%s};\nconst int g_VideoIntroSomTamanho = %d;\n"
            % (len(video), ",".join(str(x) for x in video), len(video), formato, len(s), ",".join(str(x) for x in s), len(som)))


def _script_c(lua: str) -> str:
    """O src/script_jogo.c com o script (o mesmo formato do Ps2Projeto.GerarScript)."""
    b = lua.encode("utf-8")
    return ("#include \"script.h\"\n\nconst char g_ScriptJogo[%d] = {%s};\nconst int g_ScriptJogoTamanho = %d;\n"
            % (len(b) + 1, ",".join(str(x) for x in list(b) + [0]), len(b)))
L, A = 640, 448

# pirâmide de base 1 m e altura 1,5 m, uma cor forte por face (Y para cima, como o modelos_ia.c gerado pelo Studio)
_B = [(-0.5, 0.0, -0.5), (0.5, 0.0, -0.5), (0.5, 0.0, 0.5), (-0.5, 0.0, 0.5)]
_T = (0.0, 1.5, 0.0)
_FACES = [((_B[0], _B[1], _T), (1.0, 0.1, 0.1)), ((_B[1], _B[2], _T), (0.1, 1.0, 0.1)),
          ((_B[2], _B[3], _T), (0.1, 0.1, 1.0)), ((_B[3], _B[0], _T), (1.0, 1.0, 0.1)),
          ((_B[0], _B[2], _B[1]), (1.0, 0.1, 1.0)), ((_B[0], _B[3], _B[2]), (1.0, 0.1, 1.0))]


MAGENTA, CIANO = (255, 0, 255), (0, 255, 255)
TEX_LADO = 16


def _clut_csm1(cores: list[tuple[int, int, int]]) -> list[int]:
    """A paleta de 256 cores na ordem do GS (CSM1, 32 bits): em cada grupo de 32, as entradas 8-15 e 16-23 trocam de
    lugar (os bits 3 e 4 do índice trocam). Alfa 0x80."""
    out = [0] * 256
    for i in range(256):
        r, g, b = cores[i] if i < len(cores) else (0, 0, 0)
        p = (i & 0xE7) | ((i & 0x08) << 1) | ((i & 0x10) >> 1)
        out[p] = r | (g << 8) | (b << 16) | (0x80 << 24)
    return out


SOM_TAXA, SOM_SEGUNDOS = 24000, 1.0


def _sons_teste() -> str:
    """Um som de 1 s: blocos ADPCM do SPU (16 bytes: filtro/shift, flags, 14 bytes de amostras), uma onda quadrada
    baixa com shift 12 e filtro 0 (cada nibble é a amostra direto); o último bloco tem a flag 1 (fim, sem repetir),
    que liga o ENDX do SPU2. Cabeçalho APCM do audsrv: "APCM", versão 1, 1 canal, sem laço, pitch = taxa*4096/48000."""
    import struct
    blocos = int(SOM_TAXA * SOM_SEGUNDOS) // 28

    def som(alto: int, baixo: int) -> bytes:
        corpo = bytearray()
        for b in range(blocos):
            nib = alto if (b // 20) % 2 == 0 else baixo
            corpo += bytes([0x0C, 0x01 if b == blocos - 1 else 0x00]) + bytes([nib | (nib << 4)] * 14)
        cab = b"APCM" + bytes([1, 1, 0, 0]) + struct.pack("<II", SOM_TAXA * 4096 // 48000, blocos * 28)
        return cab + bytes(corpo)
    dados = som(0x2, 0xE)  # +2 e -2: um tom grave e baixo
    # "teste/tom~": a cópia abafada do mesmo som (DT-181; o ABAFADOSOM confere que o som 3D atrás da parede toca ela)
    abaf = som(0x1, 0xF)
    return ("/* gerado pelo gate ps2 do verify.py: um som de teste e a cópia abafada dele */\n#include \"som.h\"\n\n"
            f"static const unsigned char s_som0[] __attribute__((aligned(64))) = {{{','.join(map(str, dados))}}};\n"
            f"static const unsigned char s_som1[] __attribute__((aligned(64))) = {{{','.join(map(str, abaf))}}};\n\n"
            f"const Ps2SomIa g_SonsIa[2] = {{\n    {{ \"teste/tom\", s_som0, {len(dados)}, {SOM_TAXA}, {blocos * 28} }},\n"
            f"    {{ \"teste/tom~\", s_som1, {len(abaf)}, {SOM_TAXA}, {blocos * 28} }},\n}};\n"
            "const int g_SonsIaCount = 2;\n")


def _fita_demo(trechos: list[tuple[int, int]]) -> bytes:
    """Uma fita do PS2 ("PS2FITA2", o fita.c) de (quadros, botões): a DEMO.BIN da rodada da demonstração."""
    import struct
    ent = b"".join(struct.pack("<HHI4b12s8s", rep, 0, bot, 0, 0, 0, 0, bytes(12), bytes(8)) for rep, bot in trechos)
    return b"PS2FITA2" + struct.pack("<IIII", len(trechos), sum(r for r, _ in trechos), 0, 0) + ent


def _png_liso(arq: Path, largura: int, altura: int, cor: tuple[int, int, int]) -> None:
    """Um PNG de uma cor só (RGB de 8 bits), sem biblioteca de imagem: a imagem da abertura em fases do gate."""
    import struct
    import zlib

    def bloco(tipo: bytes, dados: bytes) -> bytes:
        return struct.pack(">I", len(dados)) + tipo + dados + struct.pack(">I", zlib.crc32(tipo + dados) & 0xFFFFFFFF)

    linha = b"\x00" + bytes(cor) * largura
    arq.write_bytes(b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", largura, altura, 8, 2, 0, 0, 0))
                    + bloco(b"IDAT", zlib.compress(linha * altura)) + bloco(b"IEND", b""))


def _terreno_teste(pasta: Path) -> None:
    """O terreno de teste do disco (assets/terreno/altura.png, 64x64 em tons de cinza): um morro redondo de raio 6 m em
    (0, +10) m, na frente da câmera; o resto em 0 (o jogador começa no plano, como o LUA gate espera)."""
    import struct, zlib
    pasta.mkdir(parents=True, exist_ok=True)
    def v(x, y):
        dx, dz = (x / 63.0 - 0.5) * 32.0, (y / 63.0 - 0.5) * 32.0 - 10.0
        return max(0, min(255, int(255 * (1.0 - (dx * dx + dz * dz) ** 0.5 / 6.0))))
    linhas = b"".join(b"\x00" + bytes(c for x in range(64) for c in (v(x, y),) * 3) for y in range(64))
    def bloco(tp, d):
        return struct.pack(">I", len(d)) + tp + d + struct.pack(">I", zlib.crc32(tp + d) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", 64, 64, 8, 2, 0, 0, 0)) + bloco(b"IDAT", zlib.compress(linhas)) + bloco(b"IEND", b"")
    (pasta / "altura.png").write_bytes(png)


def _relevo_extremo(pasta: Path) -> None:
    """DT-110: o terreno de relevo extremo (assets/terreno/altura.png, 64x64): uma rampa do preto ao branco em z; com
    "terrenoAltura": 3290 num terreno de 40 m, a câmera que segue ficava dentro do morro e o SOMBRATEST e o TELATEST falhavam."""
    import struct, zlib
    pasta.mkdir(parents=True, exist_ok=True)
    linhas = b"".join(b"\x00" + bytes([min(255, 255 * y // 63)] * 3 * 64) for y in range(64))
    def bloco(tp, d):
        return struct.pack(">I", len(d)) + tp + d + struct.pack(">I", zlib.crc32(tp + d) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", 64, 64, 8, 2, 0, 0, 0)) + bloco(b"IDAT", zlib.compress(linhas)) + bloco(b"IEND", b"")
    (pasta / "altura.png").write_bytes(png)


def _objeto_ia_teste(pasta: Path, cores: tuple = ((240, 200, 40), (40, 40, 200)), lote_pronto: bool = False) -> None:
    """Um objeto da Produção IA de verdade (os arquivos que a esteira grava), para o disco levar no PACOTE.BIN: uma caixa
    de 1 m (malha.obj, eixos do Studio com Y para baixo e a cor por vértice), uma textura PNG de 128x128 em xadrez de 32 (o
    lado 128 vai arrumado para o GS no PACOTE.BIN v2: o TEXGS confere na tela) e uma fala
    de 1 s em VAG (o mesmo tom do som de teste, a 24000 Hz)."""
    import json, struct, zlib
    pasta.mkdir(parents=True, exist_ok=True)
    v = [(x, y, z) for x in (-0.5, 0.5) for y in (-1.0, 0.0) for z in (-0.5, 0.5)]
    faces = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
    obj = "".join(f"v {x} {y} {z} 0.2 0.6 0.9\n" for x, y, z in v) + "".join(f"f {a + 1} {b + 1} {c + 1}\n" for a, b, c in faces)
    (pasta / "malha.obj").write_text(obj, encoding="ascii")
    linhas = b"".join(b"\x00" + bytes(c for x in range(128) for c in (cores[0] if (x // 32 + y // 32) % 2 else cores[1])) for y in range(128))
    def bloco(t, d):
        return struct.pack(">I", len(d)) + t + d + struct.pack(">I", zlib.crc32(t + d) & 0xFFFFFFFF)
    png = b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", 128, 128, 8, 2, 0, 0, 0)) + bloco(b"IDAT", zlib.compress(linhas)) + bloco(b"IEND", b"")
    (pasta / "textura.png").write_bytes(png)
    blocos = int(SOM_TAXA * SOM_SEGUNDOS) // 28
    corpo = bytearray()
    for b in range(blocos):
        nib = 0x2 if (b // 20) % 2 == 0 else 0xE
        corpo += bytes([0x0C, 0x01 if b == blocos - 1 else 0x00]) + bytes([nib | (nib << 4)] * 14)
    cab = b"VAGp" + struct.pack(">IIII", 3, 0, len(corpo), SOM_TAXA) + bytes(12) + b"FALA1".ljust(16, b"\x00")
    (pasta / "fala1.vag").write_bytes(cab + bytes(corpo))
    (pasta / "objeto.json").write_text(json.dumps({
        "versao": 1, "pasta": pasta.name, "nome": "Caixa do gate", "tipo": "Objeto", "alturaMetros": 1,
        "malha": "malha.obj", "textura": "textura.png", "faces": len(faces),
        "falas": [{"id": "fala1", "texto": "teste", "vag": "fala1.vag", "wav": "", "segundos": SOM_SEGUNDOS}], "lotePronto": lote_pronto,
        "etapas": ["Ideacao", "Imagens", "Modelagem", "Audio"]}), encoding="utf-8")


def _parede_teste(pasta: Path) -> None:
    """Uma parede de 4 x 3 x 0,2 m da Produção IA (malha.obj, eixos do Studio com Y para baixo), para a porta recortada
    (item 52c): o ps1cli corta a porta nela como o editor de cena do PS2."""
    import json
    pasta.mkdir(parents=True, exist_ok=True)
    v = [(x, y, z) for x in (-2.0, 2.0) for y in (-3.0, 0.0) for z in (-0.1, 0.1)]
    faces = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
    obj = "".join(f"v {x} {y} {z} 0.7 0.7 0.7\n" for x, y, z in v) + "".join(f"f {a + 1} {b + 1} {c + 1}\n" for a, b, c in faces)
    (pasta / "malha.obj").write_text(obj, encoding="ascii")
    (pasta / "objeto.json").write_text(json.dumps({"versao": 1, "pasta": pasta.name, "nome": "Parede do gate", "tipo": "Objeto",
                                                   "alturaMetros": 3, "malha": "malha.obj", "faces": len(faces), "etapas": ["Modelagem"]}),
                                       encoding="utf-8")


def _modelos_teste() -> str:
    """Duas pirâmides: a 0 com a textura xadrez (índices 0 e 1, cor neutra 1.0), a 1 só com as cores por face."""
    pos, cor0, cor1, st = [], [], [], []
    for tri, c in _FACES:
        for k, v in enumerate(tri):
            pos += [f"{x:.4f}f" for x in v]
            cor0 += ["1.0f"] * 3
            cor1 += [f"{x:.4f}f" for x in c]
            st += [f"{x:.4f}f" for x in ((0.0, 0.0), (2.0, 0.0), (1.0, 2.0))[k]]  # 2 repetições por face
    n = len(pos) // 3
    tex = [((x // 4 + y // 4) & 1) for y in range(TEX_LADO) for x in range(TEX_LADO)]  # quadrados de 4x4
    clut = _clut_csm1([MAGENTA, CIANO])
    return ("/* gerado pelo gate ps2 do verify.py: duas pirâmides de teste (com e sem textura) */\n#include \"modelos_ia.h\"\n\n"
            f"static const float s_pos[] = {{{','.join(pos)}}};\n"
            f"static const float s_cor0[] = {{{','.join(cor0)}}};\n"
            f"static const float s_cor1[] = {{{','.join(cor1)}}};\n"
            f"static const float s_st0[] = {{{','.join(st)}}};\n"
            f"static const unsigned char s_tex0[] __attribute__((aligned(16))) = {{{','.join(map(str, tex))}}};\n"
            f"static const unsigned int s_clut0[256] __attribute__((aligned(16))) = {{{','.join(f'0x{c:08X}u' for c in clut)}}};\n\n"
            f"const Ps2ModeloIa g_ModelosIa[2] = {{\n"
            f"    {{ \"Piramide com textura\", {n}, s_pos, s_cor0, s_st0, {TEX_LADO}, s_tex0, s_clut0, 8 }},\n"
            f"    {{ \"Piramide colorida\", {n}, s_pos, s_cor1, 0, 0, 0, 0, 0 }},\n}};\n"
            "const int g_ModelosIaCount = 2;\n")


def _curto(p: Path) -> str:
    """Caminho sem espaços (nome curto 8.3 do Windows): o make não aceita espaços."""
    s = str(p.resolve())
    if " " in s and os.name == "nt":
        buf = ctypes.create_unicode_buffer(1024)
        n = ctypes.windll.kernel32.GetShortPathNameW(s, buf, 1024)
        if 0 < n < 1024 and " " not in buf.value:
            s = buf.value
    if " " in s:
        raise RuntimeError(f"caminho com espaço e sem nome curto: {s}")
    return s.replace("\\", "/")


def _pasta_play() -> Path:
    return Path(os.path.expanduser("~")) / "Documents" / "Play Data Files"


def _config_play() -> None:
    """Vulkan com leitura da VRAM ligada (o OpenGL do Play! só devolve 32x32): o mesmo que Ps2Projeto.GarantirConfigPlay."""
    import xml.etree.ElementTree as ET
    arq = _pasta_play() / "config.xml"
    raiz = None
    if arq.exists():
        try:
            raiz = ET.parse(arq).getroot()
        except ET.ParseError:
            raiz = None
    if raiz is None:
        raiz = ET.Element("Config")
    # ui.pausewhenfocuslost: o Play! pausa quando a janela perde o foco (um clique em outro programa congela o teste)
    for nome, tipo, valor in (("video.gshandler", "integer", "1"), ("renderer.ramreads.enabled", "boolean", "true"),
                              ("ui.pausewhenfocuslost", "boolean", "false")):
        e = next((x for x in raiz.findall("Preference") if x.get("Name") == nome), None)
        if e is None:
            e = ET.SubElement(raiz, "Preference", Name=nome)
        e.set("Type", tipo)
        e.set("Value", valor)
    arq.parent.mkdir(parents=True, exist_ok=True)
    # a declaração com aspas duplas: o leitor de XML do Play! não aceita a de aspas simples do ElementTree e volta
    # tudo ao padrão (OpenGL), sem avisar
    ET.indent(raiz)
    arq.write_bytes(b'<?xml version="1.0" encoding="UTF-8"?>\n' + ET.tostring(raiz, encoding="utf-8", xml_declaration=False) + b"\n")


def _fechar_play() -> None:
    if os.name == "nt":
        subprocess.run(["taskkill", "/IM", "Play.exe", "/F"], capture_output=True)
        time.sleep(1)


def _ler_ppm(p: Path) -> bytes | None:
    if not p.exists():
        return None
    d = p.read_bytes()
    cab = f"P6\n{L} {A}\n255\n".encode()
    if not d.startswith(cab) or len(d) != len(cab) + L * A * 3:
        return None
    return d[len(cab):]


# --- referência do JOGADORTEST: as mesmas regras de engines/ps2/modelo3d/src/jogador.h, escritas de novo aqui ---
J_RAIO, J_ALT, J_VEL, J_G, J_PULO, J_DT = 0.3, 1.7, 3.0, 9.8, 4.0, 1 / 60
J_ARENA = [((-1.0, 0.0, -1.0), (1.0, 2.0, 1.0)), ((1.5, 0.0, -3.0), (3.0, 0.5, -2.0))]
J_ROTEIRO = [(90, 1, 0, 0), (150, 0, 1, 0), (210, 1, 0, 0), (270, 0, -1, 0), (330, 0, -1, 0), (331, 0, -1, 1), (345, 0, -1, 0),
             (390, 0, 0, 0), (450, 0, -1, 0)]
J_PONTOS = (90, 150, 210, 270, 330, 345, 390, 450)


def _jogador_referencia() -> dict[int, tuple[float, float, float, int]]:
    """O roteiro do JOGADORTEST passo a passo: a posição (x, y, z) e se está no chão em cada ponto."""
    x, y, z, vy, no_chao = -3.0, 0.0, 0.5, 0.0, True
    na_alt = lambda y, c: y < c[1][1] - 0.01 and y + J_ALT > c[0][1]
    perto = lambda x, z, c: (min(max(x, c[0][0]), c[1][0]), min(max(z, c[0][2]), c[1][2]))

    def dentro(x, z, c):  # F22: o corpo é um círculo no chão (o ponto da caixa mais perto a menos do raio)
        px, pz = perto(x, z, c)
        return (x - px) ** 2 + (z - pz) ** 2 < (J_RAIO - 1e-4) ** 2

    def empurrar(x, z, c):  # pelo ponto mais perto; com o centro dentro, pelo lado de menor penetração
        px, pz = perto(x, z, c)
        d2 = (x - px) ** 2 + (z - pz) ** 2
        if d2 > 1e-10:
            k = J_RAIO / d2 ** 0.5
            return px + (x - px) * k, pz + (z - pz) * k
        e = [x - c[0][0], c[1][0] - x, z - c[0][2], c[1][2] - z]
        lado = e.index(min(e))
        return [(c[0][0] - J_RAIO, z), (c[1][0] + J_RAIO, z), (x, c[0][2] - J_RAIO), (x, c[1][2] + J_RAIO)][lado]

    pontos, k = {}, 0
    for q in range(1, 451):
        while q > J_ROTEIRO[k][0]:
            k += 1
        _, dx, dz, pular = J_ROTEIRO[k]
        x += dx * J_VEL * J_DT
        z += dz * J_VEL * J_DT
        for _volta in range(3 if dx or dz else 0):
            bateu = False
            for c in J_ARENA:
                if na_alt(y, c) and dentro(x, z, c):
                    x, z = empurrar(x, z, c)
                    bateu = True
            if not bateu:
                break
        if pular and no_chao:
            vy = J_PULO
        antes = y
        vy -= J_G * J_DT
        y += vy * J_DT
        chao = max([0.0] + [c[1][1] for c in J_ARENA if dentro(x, z, c) and c[1][1] <= antes + 0.01])
        if y <= chao:
            y, vy, no_chao = chao, 0.0, True
        else:
            no_chao = False
        if q in J_PONTOS:
            pontos[q] = (x, y, z, int(no_chao))
    return pontos


def _conferir_jogador(nome: str, linhas: list[str]) -> list[str]:
    """Os pontos que o jogo registrou (PS2ENGINE:JOGADOR q=.. x=.. y=.. z=.. chao=..) contra a referência, com 1 cm."""
    import re
    ref, vistos, problemas = _jogador_referencia(), {}, []
    for l in linhas:
        m = re.match(r"PS2ENGINE:JOGADOR q=(\d+) x=(-?[\d.]+) y=(-?[\d.]+) z=(-?[\d.]+) chao=(\d)", l)
        if m:
            vistos[int(m.group(1))] = (float(m.group(2)), float(m.group(3)), float(m.group(4)), int(m.group(5)))
    for q in J_PONTOS:
        if q not in vistos:
            problemas.append(f"{nome}: o jogo não registrou o ponto {q} do JOGADORTEST")
            continue
        e, g = ref[q], vistos[q]
        if any(abs(a - b) > 0.01 for a, b in zip(e[:3], g[:3])) or e[3] != g[3]:
            problemas.append(f"{nome}: JOGADOR q={q} deu {g}, a referência dá ({e[0]:.4f}, {e[1]:.4f}, {e[2]:.4f}, {e[3]})")
    return problemas


def _ler_iso(iso: Path) -> dict[str, bytes]:
    """Leitor ISO9660 independente do gravador do C#: do Primary Volume Descriptor (setor 16) desce pelos diretórios
    e devolve {"PASTA/ARQ.EXT": bytes} (sem o ";1"). Erro claro se a estrutura estiver errada."""
    import struct
    d = iso.read_bytes()
    S = 2048
    pvd = d[16 * S:17 * S]
    if pvd[0] != 1 or pvd[1:6] != b"CD001" or pvd[8:19] != b"PLAYSTATION":
        raise ValueError("setor 16 não é o Primary Volume Descriptor do PlayStation")
    total = struct.unpack_from("<I", pvd, 80)[0]
    if total * S != len(d) or struct.unpack_from(">I", pvd, 84)[0] != total:
        raise ValueError(f"tamanho do volume {total} setores não bate com o arquivo ({len(d)} bytes)")
    if d[17 * S] != 255 or d[17 * S + 1:17 * S + 6] != b"CD001":
        raise ValueError("falta o terminador no setor 17")
    out: dict[str, bytes] = {}

    def pasta(lba: int, tam: int, prefixo: str, nivel: int) -> None:
        if nivel > 8:
            raise ValueError("diretórios fundos demais")
        o, fim = lba * S, lba * S + tam
        while o < fim:
            n = d[o]
            if n == 0:  # o resto do setor está vazio: o próximo registro começa no setor seguinte
                o = (o // S + 1) * S
                continue
            ext, size = struct.unpack_from("<I", d, o + 2)[0], struct.unpack_from("<I", d, o + 10)[0]
            if struct.unpack_from(">I", d, o + 6)[0] != ext or struct.unpack_from(">I", d, o + 14)[0] != size:
                raise ValueError(f"registro em {o} com o LBA ou o tamanho diferente nas duas ordens de bytes")
            flags, ln = d[o + 25], d[o + 32]
            ident = d[o + 33:o + 33 + ln]
            if ident not in (b"\x00", b"\x01"):
                nome = ident.decode("ascii")
                if flags & 2:
                    pasta(ext, size, prefixo + nome + "/", nivel + 1)
                else:
                    if not nome.endswith(";1"):
                        raise ValueError(f"arquivo {nome} sem a versão ;1")
                    out[prefixo + nome[:-2]] = d[ext * S:ext * S + size]
            o += n

    raiz = pvd[156:156 + 34]
    pasta(struct.unpack_from("<I", raiz, 2)[0], struct.unpack_from("<I", raiz, 10)[0], "", 0)
    return out


def _ps1cli(root: Path) -> Path | None:
    """O ps1cli mais novo (o build Debug ou o publicado em tools/bin): um velho não tem os comandos novos."""
    achados = [p for p in (root / "src" / "Ps1Engine.Cli" / "bin" / "Debug" / "net8.0" / "ps1cli.exe", root / "tools" / "bin" / "ps1cli.exe")
               if p.exists() and p.with_suffix(".dll").exists()]
    return max(achados, key=lambda p: p.with_suffix(".dll").stat().st_mtime) if achados else None


def _salvar(nome: str, px: bytes | None, linhas: list[str]) -> None:
    """A tela (PNG, sem bibliotecas de fora) e o registro de cada rodada em tools/verify/saida/ (evidência para conferir)."""
    import struct, zlib
    saida = Path(__file__).resolve().parent / "saida"
    saida.mkdir(parents=True, exist_ok=True)
    base = "ps2_" + "".join(c if c.isalnum() else "_" for c in nome)
    (saida / (base + ".log")).write_text("\n".join(linhas) + "\n", encoding="utf-8")
    if px is None:
        return
    def bloco(t, dados):
        return struct.pack(">I", len(dados)) + t + dados + struct.pack(">I", zlib.crc32(t + dados) & 0xFFFFFFFF)
    raw = b"".join(b"\x00" + px[y * L * 3:(y + 1) * L * 3] for y in range(A))
    (saida / (base + ".png")).write_bytes(b"\x89PNG\r\n\x1a\n" + bloco(b"IHDR", struct.pack(">IIBBBBB", L, A, 8, 2, 0, 0, 0))
                                         + bloco(b"IDAT", zlib.compress(raw, 6)) + bloco(b"IEND", b""))


# A escolha das rodadas pelo que mudou (22/11/2026, o usuário: "evite" repetir o gate inteiro a cada mudança). None =
# todas. A rodada fora da escolha reaproveita o registro e a tela da última vez que rodou (tools/verify/saida/), com as
# mesmas conferências; sem registro salvo, ela roda.
SELECAO: set[str] | None = None
REAPROVEITADAS: list[str] = []

# o arquivo mudado -> os pedaços do nome das rodadas que ele afeta (minúsculos); o arquivo da engine que não está aqui
# afeta todas (vai compilado em todas as variações)
_AFETA = (
    (("engines/ps2/modelo3d/src/mundo_gl.",), ("modelo3d", "ps2gl")),
    (("engines/ps2/modelo3d/src/mpeg.", "engines/ps2/modelo3d/src/imagem.", "engines/ps2/modelo3d/src/video.",
      "engines/ps2/modelo3d/src/som_video.", "engines/ps2/modelo3d/src/tela_video.", "engines/ps2/modelo3d/src/video_intro."),
     ("modelo3d", "com objetos da ia", "ps2gl", "disco", "pcsx2")),
    (("engines/ps2/modelo3d/src/rede", "engines/ps2/modelo3d/src/online.", "engines/ps2/modelo3d/src/lobby.",
      "engines/ps2/modelo3d/src/luta_rede."), ("modelo3d", "pcsx2")),
    (("engines/ps2/modelo3d/src/https.", "engines/ps2/modelo3d/src/raizes_mozilla.", "engines/ps2/modelo3d/src/enet_jogo."), ("modelo3d", "https")),
    (("engines/ps2/modelo3d/src/fita.",), ("modelo3d", "fita")),
    (("engines/ps2/modelo2d/",), ("2d",)),
    (("engines/ps2/bancada/", "engines/ps2/prds/"), ()),  # ferramentas de fora do gate ps2
)
# as rodadas que passam pelo ps1cli (a ISO, o editor, o Filme 3D, a demo): afetadas pelo C# do PS2
_RODADAS_CLI = ("modelo3d", "disco", "editor", "filme", "demo", "porta", "relevo", "2d", "opl", "pcsx2")


def rodadas_por_mudanca(root: Path) -> tuple[set[str] | None, bool, list[str]]:
    """Pelo git (o que mudou desde o último commit, com os arquivos novos): (os pedaços dos nomes das rodadas, ou None para
    todas; se os testes .NET do PS2 rodam; os arquivos que pesaram)."""
    r = subprocess.run(["git", "status", "--porcelain", "-uall"], cwd=str(root), capture_output=True, text=True,
                       encoding="utf-8", errors="replace")
    rodadas: set[str] = set()
    dotnet = False
    pesaram: list[str] = []
    for linha in r.stdout.splitlines():
        f = linha[3:].split(" -> ")[-1].strip().strip('"').replace("\\", "/")
        fl = f.lower()
        if "/bin2/" in fl or "/bin/" in fl or "/obj/" in fl or "/.avalonia-build-tasks/" in fl:
            continue
        if fl == "tools/verify/verify.py" or (fl.startswith("tools/verify/ps2") and fl.endswith(".py")):
            return None, True, [f]
        if fl.startswith("engines/ps2/"):
            achou = next((alvos for prefixos, alvos in _AFETA if fl.startswith(prefixos)), None)
            if achou is None:
                return None, True, [f]
            rodadas.update(achou)
            pesaram.append(f)
        elif fl.startswith(("src/ps1engine.core/ps2/", "src/ps1engine.cli/")):
            rodadas.update(_RODADAS_CLI)
            dotnet = True
            pesaram.append(f)
        elif fl.startswith(("src/", "tests/ps2engine.tests/")):
            dotnet = True
            pesaram.append(f)
    return rodadas, dotnet, pesaram


def _selecionada(nome: str) -> bool:
    return SELECAO is None or any(p in nome.lower() for p in SELECAO)


def _ja_rodou(nome: str) -> bool:
    """A rodada fora da escolha e com o registro salvo: o preparo dela (o ps1cli ps2 build, o editor, o Filme 3D) pula,
    e o _rodada reaproveita o registro."""
    saida = Path(__file__).resolve().parent / "saida"
    return not _selecionada(nome) and (saida / ("ps2_" + "".join(c if c.isalnum() else "_" for c in nome) + ".log")).exists()


def _ler_png(p: Path) -> bytes | None:
    """A tela salva pelo _salvar (PNG RGB de 8 bits, filtro 0 em toda linha) de volta para os pixels."""
    import zlib
    try:
        b = p.read_bytes()
    except OSError:
        return None
    i, dados = 8, b""
    while i < len(b):
        n = int.from_bytes(b[i:i + 4], "big")
        if b[i + 4:i + 8] == b"IDAT":
            dados += b[i + 8:i + 8 + n]
        i += 12 + n
    try:
        raw = zlib.decompress(dados)
    except zlib.error:
        return None
    linha = L * 3 + 1
    if len(raw) != linha * A:
        return None
    return b"".join(raw[y * linha + 1:(y + 1) * linha] for y in range(A))


def _reaproveitar(nome: str, marcas: list[str] | None) -> tuple[list[str], list[str], bytes | None] | None:
    """A rodada fora da escolha: o registro e a tela da última vez, com as mesmas conferências do _rodada_uma."""
    saida = Path(__file__).resolve().parent / "saida"
    base = "ps2_" + "".join(c if c.isalnum() else "_" for c in nome)
    log = saida / (base + ".log")
    if not log.exists():
        return None
    linhas = [l for l in log.read_text(encoding="utf-8", errors="replace").splitlines() if l]
    px = _ler_png(saida / (base + ".png"))
    quando = time.strftime("%d/%m %H:%M", time.localtime(log.stat().st_mtime))
    REAPROVEITADAS.append(f"{nome}: reaproveitada (não mudou nada que ela usa; o registro de {quando})")
    problemas = [f"{nome}: falta o autoteste PS2ENGINE:{m}" for m in (MARCAS if marcas is None else marcas)
                 if not any(l.startswith("PS2ENGINE:" + m) for l in linhas)]
    problemas += [f"{nome}: {l}" for l in linhas if " FAIL" in l or l.startswith("PS2ENGINE:AVISO o registro encheu")]
    if px is None:
        problemas.append(f"{nome}: a tela salva da última vez não foi lida ({base}.png)")
    return problemas, linhas, px


REPETIDAS: list[str] = []  # as rodadas repetidas porque o teclado do PC apertou botões no emulador
AVISOS_ROBO: list[str] = []  # os quadros lentos que o robô de QA anotou andando (item 52a; não reprovam)


def _com_botoes(linhas: list[str]) -> str | None:
    """A linha ENTRADA do jogo se ele viu botões apertados até o quadro 120 (o teclado do PC com a janela do emulador em
    foco: a câmera muda e a comparação das telas não vale)."""
    return next((l for l in linhas if l.startswith("PS2ENGINE:ENTRADA") and not l.startswith("PS2ENGINE:ENTRADA botoes 0x0000")), None)


def _sem_script(nome: str, g) -> list[str]:
    """(I1, 11/11/2026) O ps1cli ps2 build avisa e segue quando o script passa de 64 KB (Ps2Projeto.ScriptMax): o jogo vai
    sem script e o que falha depois são os marcadores do Lua, longe da causa. O gate reprova na hora, com a causa."""
    texto = (g.stdout or "") + (g.stderr or "")
    return [f"{nome}: o script passou do máximo e o jogo foi sem script ({l.strip()[:160]})" for l in texto.splitlines() if "vai sem script" in l]


def _mapa_vu1(src: Path) -> tuple[list[str], str]:
    """P10 (14/11/2026): o vu1.vsm lê a luz em endereços fixos escritos à mão (lq VFxx,1016(VI00)...), porque o dvp-as não
    tem pré-processador; o mapa da memória da VU1 é o do vu1.h. Confere que todo endereço fixo do microprograma cai na área
    da luz do vu1.h (VU1_LUZ .. VU1_LUZ + VU1_LUZ_QW), depois da paleta de ossos, e devolve (problemas, resumo)."""
    h = (src / "vu1.h").read_text(encoding="utf-8", errors="replace")
    vsm = (src / "vu1.vsm").read_text(encoding="utf-8", errors="replace")
    d = {k: int(v) for k, v in re.findall(r"^#define\s+(VU1_PALETA|VU1_OSSOS|VU1_LUZ|VU1_LUZ_QW|VU1_QWORDS)\s+(\d+)\b", h, re.M)}
    faltam = [k for k in ("VU1_PALETA", "VU1_OSSOS", "VU1_LUZ", "VU1_LUZ_QW", "VU1_QWORDS") if k not in d]
    if faltam:
        return [f"mapa da VU1: o vu1.h não define {', '.join(faltam)}"], ""
    fixos = sorted({int(n) for l in vsm.splitlines() for n in re.findall(r"(-?\d+)\(VI00\)", l.split(";")[0])})
    luz = range(d["VU1_LUZ"], d["VU1_LUZ"] + d["VU1_LUZ_QW"])
    probl = []
    fora = [a for a in fixos if a not in luz]
    if fora:
        probl.append(f"mapa da VU1: o vu1.vsm usa endereços fixos fora da área da luz do vu1.h ({luz.start}..{luz.stop - 1}): {fora}")
    if d["VU1_PALETA"] + 4 * d["VU1_OSSOS"] > d["VU1_LUZ"] or luz.stop > d["VU1_QWORDS"]:
        probl.append(f"mapa da VU1: a paleta ({d['VU1_PALETA']} + 4x{d['VU1_OSSOS']}) ou a luz ({luz.start}..{luz.stop - 1}) "
                     f"não cabe nos {d['VU1_QWORDS']} qwords")
    return probl, f"MAPA_VU1 OK endereços fixos do vu1.vsm {fixos} dentro da luz {luz.start}..{luz.stop - 1} do vu1.h; paleta {d['VU1_PALETA']}..{d['VU1_PALETA'] + 4 * d['VU1_OSSOS'] - 1}"


def _rodada_robo_mj14(tmp: Path, base: Path, cli: Path | None, root: Path, env: dict, make: str, play: Path, run, tail,
                      segundos: int) -> tuple[list[str], list[str]]:
    """MJ14 (04/12/2026): o projeto de teste do gate para o robô de QA e a rota (no lugar do Farol, que saiu de todo
    teste): 3 salas em fila (sala_a, sala_b, sala_c) com 2 caixas cada (o objeto da Produção IA do gate), as portas de ida
    e volta, um inimigo por sala e a tabela PERCURSO; o percurso, o robô e a rota juntados ao jogo.lua, pelo disco."""
    nome = "robo e rota (MJ14)"
    if cli is None:
        return ([f"{nome}: falta o ps1cli"] if _selecionada(nome) else []), []
    import json
    prj = tmp / "engines" / "ps2" / "robo_mj14"
    shutil.copytree(base, prj, ignore=shutil.ignore_patterns("build"))
    # F54 (07/12/2026): a oclusão com o lightmap e uma lâmpada na sala_a: o caminho inteiro do lightmap (o Studio assa, o
    # console monta o atlas e desenha o 2º passe) com o custo no PERCURSO
    (prj / "ps2projeto.json").write_text(json.dumps({"plataforma": "PS2", "tipo": "3D", "nome": "TesteRobo", "modelo": "modelo3d",
                                                     "oclusao": {"ligada": True, "luzMapa": True}}), encoding="utf-8")
    salas = ("sala_a", "sala_b", "sala_c")
    cena = []
    for s, sala in enumerate(salas):
        objs = []
        for i, x in enumerate((-5, 5)):
            pasta = prj / "assets" / "ia" / f"caixa_{sala}_{i}"
            _objeto_ia_teste(pasta, ((40 + 60 * s, 200, 60 + 40 * i), (220, 30 + 50 * s, 180)))
            meta = json.loads((pasta / "objeto.json").read_text(encoding="utf-8"))
            meta["nome"] = f"Caixa {sala} {i}"
            (pasta / "objeto.json").write_text(json.dumps(meta), encoding="utf-8")
            objs.append({"modelo": meta["nome"], "x": x, "y": 0, "z": 7})
        cena.append({"nome": sala, "objetos": objs, "luzes": [{"x": 0, "y": 2.5, "z": 7, "alcance": 7}] if s == 0 else []})
    (prj / "cena.json").write_text(json.dumps(cena), encoding="utf-8")
    (prj / "scripts").mkdir(exist_ok=True)
    jogo = '''PERCURSO = {
  { sala = "sala_a", x0 = -3, x1 = 3, z0 = -3, z1 = 3, passo = 6, y = 1 },
  { sala = "sala_b", x0 = -3, x1 = 3, z0 = -3, z1 = 3, passo = 6, y = 1 },
  { sala = "sala_c", x0 = -3, x1 = 3, z0 = -3, z1 = 3, passo = 6, y = 1 },
}
-- F62: a fita do fantasma gravada na sala_a, tocada na sala_b e contada na sala_c; F39 e F51 na sala_b
function iniciar() ps2.fantasma("gravar") end
-- as portas em fila (a de ida na direita, x 9 a 10; a de volta na esquerda) e um inimigo longe do caminho
function entrar_sala(nome)
  if nome ~= "sala_a" then ps2.porta(-10, 0, -1, -9, 2, 1, nome == "sala_b" and "sala_a" or "sala_b", 0, 0, 0) end
  if nome ~= "sala_c" then ps2.porta(9, 0, -1, 10, 2, 1, nome == "sala_a" and "sala_b" or "sala_c", 0, 0, 0) end
  ps2.entidade("mob", 0, 0, -9)
  if nome == "sala_b" then ps2.log("FANTASMA CHAVES " .. ps2.fantasma("tocar")) end
  if nome == "sala_b" then ps2.log("CASCAS " .. tostring(ps2.cascas(1, 6, 0.12, 1))) end
  if nome == "sala_b" then ps2.log("DIVIDIDA LIGOU " .. tostring(ps2.tela_dividida(true, 0, 4, -8, 0, 1, 0))) end
  if nome == "sala_c" then ps2.log("FANTASMA DESENHOS " .. ps2.fantasma("desenhos")) end
  if nome == "sala_c" then ps2.log("DIVIDIDA METADES " .. ps2.tela_dividida()); ps2.tela_dividida(false) end
end
'''
    with open(prj / "scripts" / "jogo.lua", "w", encoding="utf-8") as fl:
        fl.write(jogo + "\n" + _percurso_lua(root, jogo))
        for t in ("robo.lua", "rota.lua"):
            fl.write("\n" + (root / "engines" / "ps2" / "modelo3d" / "teste" / t).read_text(encoding="utf-8"))
    p, linhas, _ = _rodada(nome, prj, env, make, play, run, tail, segundos * 2, ps1cli=cli, ate="PS2ENGINE:LUA ROTA FIM",
                           espera_max=ESPERA_PERCURSO)
    if p or not linhas:
        return p, linhas
    p += [f"{nome}: {x}" for x in _conferir_percurso(linhas, cenario=False)]
    p += [f"{nome}: {x}" for x in _conferir_robo(linhas, prj / "cache" / "robo_qa.txt", AVISOS_ROBO, cenario=False)]
    p += [f"{nome}: {x}" for x in _conferir_rota(linhas, AVISOS_ROBO)]
    # F62: a fita do fantasma da sala_a com chaves (o boneco desenhado é conferido no editor de personagem: aqui o jogador
    # não é importado e o fantasma, que usa o skin dele, não desenha)
    import re
    fch = [int(x) for l in linhas for x in re.findall(r"LUA FANTASMA CHAVES (\d+)", l)]
    if not fch or fch[0] < 2:
        p.append(f"{nome}: esperava a fita do fantasma com chaves (F62): chaves {fch[:1]}")
    # F51: a tela dividida na sala_b (as duas vistas no último quadro dela; o FPS no PERCURSO da sala_b)
    if not any("LUA DIVIDIDA LIGOU true" in l for l in linhas) or not any("LUA DIVIDIDA METADES 2" in l for l in linhas):
        p.append(f"{nome}: esperava a tela dividida ligada na sala_b e 2 vistas no quadro (F51)")
    # F39: as cascas no 1º objeto da sala_b (o FPS dela entra no PERCURSO de cima)
    if not any("LUA CASCAS true" in l for l in linhas):
        p.append(f"{nome}: esperava 'CASCAS true' na sala_b (F39: as cascas no 1º objeto)")
    # F54: a sala_a com o lightmap: o LUZPC certo com os objetos no atlas e nenhum de fora
    lm = [l for l in linhas if l.startswith("PS2ENGINE:LUZPC") and "sala=sala_a" in l]
    m_lm = re.search(r"lightmap=(\d+) fora_do_atlas=(\d+)", lm[0]) if lm else None
    if not lm or not lm[0].startswith("PS2ENGINE:LUZPC OK") or not m_lm or int(m_lm.group(1)) < 1 or int(m_lm.group(2)) != 0:
        p.append(f"{nome}: esperava 'LUZPC OK' da sala_a com o lightmap (F54): {lm[0][:200] if lm else 'sem a linha'}")
    # HT2: a tabela por mapa (o FPS, o pior quadro, os tempos, as trocas de textura e o tempo da troca de sala)
    import sys
    sys.path.insert(0, str(root / "tools" / "ps2_relatorio"))
    import orcamento_quadro as oq
    salas = oq.por_sala("\n".join(linhas))
    (Path(__file__).resolve().parent / "saida" / "ps2_mapa_mj14.md").write_text(oq.markdown_salas(salas), encoding="utf-8")
    if sorted(s[0] for s in salas) != ["sala_a", "sala_b", "sala_c"] or any(s[11] is None for s in salas):
        p.append(f"{nome}: a tabela por mapa (HT2) sem as 3 salas ou sem o SALATROCA de alguma: {[(s[0], s[11]) for s in salas]}")
    return p, linhas


HE3_POR_SALA = 4   # caixas por sala, cada uma com a sua textura de 128 px (~14 KB na VRAM: 4 cabem em 64 KB, 8 não)
HE3_VRAM_KB = 64   # a região da VRAM da sala no mínimo (Ps2ProjetoInfo.VramSalaKbMinimo): cabe uma sala, não as duas


def _rodada_salas_he3(tmp: Path, base: Path, cli: Path | None, env: dict, make: str, play: Path, run, tail,
                      segundos: int) -> tuple[list[str], list[str]]:
    """HE3 (28/11/2026): as texturas por área na VRAM, num projeto de teste próprio pelo disco. Duas salas no modo sala
    (o pacoteSalaKb), cada uma com HE3_POR_SALA caixas de textura própria, e a região da VRAM da sala em HE3_VRAM_KB: as
    texturas das duas juntas não cabem nela, as de uma cabem. O script vai de A para B e de volta para A; cada entrada tem
    de dar o PACOTESALA OK sem textura sem lugar, dentro da região, e a 2ª entrada em A usa a mesma VRAM da 1ª."""
    nome = "salas no disco (HE3)"
    if cli is None:
        return ([f"{nome}: falta o ps1cli"] if _selecionada(nome) else []), []
    import json
    prj = tmp / "engines" / "ps2" / "salas_he3"
    shutil.copytree(base, prj, ignore=shutil.ignore_patterns("build"))
    (prj / "ps2projeto.json").write_text(json.dumps({"plataforma": "PS2", "tipo": "3D", "nome": "TesteSalas", "modelo": "modelo3d",
                                                     "pacoteSalaKb": 1024, "vramSalaKb": HE3_VRAM_KB}), encoding="utf-8")
    cena = []
    for s, sala in enumerate(("sala_a", "sala_b")):
        objs = []
        for i in range(HE3_POR_SALA):
            k = s * HE3_POR_SALA + i
            pasta = prj / "assets" / "ia" / f"caixa_{sala}_{i}"
            _objeto_ia_teste(pasta, ((40 + 17 * k, 200 - 11 * k, 60 + 13 * k), (220 - 9 * k, 30 + 7 * k, 180 - 5 * k)))
            meta = json.loads((pasta / "objeto.json").read_text(encoding="utf-8"))
            meta["nome"] = f"Caixa {sala} {i}"
            (pasta / "objeto.json").write_text(json.dumps(meta), encoding="utf-8")
            objs.append({"modelo": meta["nome"], "x": -5 + 2 * i, "y": 0, "z": 6})
        cena.append({"nome": sala, "objetos": objs})
    (prj / "cena.json").write_text(json.dumps(cena), encoding="utf-8")
    (prj / "scripts").mkdir(exist_ok=True)
    vizinhos = ", ".join(f'"Caixa sala_b {i}"' for i in range(HE3_POR_SALA))
    # a 1a sala depois dos autotestes do boot (o fade da troca escureceria a tela do TELATEST)
    (prj / "scripts" / "jogo.lua").write_text('''function iniciar() end
-- HE2 etapa 3: na sala_a, os objetos da sala_b lidos em segundo plano (só na 1a vez)
function entrar_sala(nome)
  if nome == "sala_a" and not PEDIU then
    PEDIU = true
    ps2.log("SALAVIZINHA pedidos " .. ps2.sala_vizinha({ ''' + vizinhos + ''' }, "sala_b"))
  end
end
function quadro(n)
  if n == 400 then ps2.ir_para("sala_a", 0, 0, 0) end
  if n == 600 then ps2.ir_para("sala_b", 0, 0, 0) end
  if n == 800 then ps2.ir_para("sala_a", 0, 0, 0) end
  if n == 1000 then ps2.log("SALASHE3 fim") end
end
''', encoding="utf-8")
    p, linhas, _ = _rodada(nome, prj, env, make, play, run, tail, segundos * 3, ps1cli=cli, ate="PS2ENGINE:LUA SALASHE3 fim",
                           marcas=["BOOT_OK", "INIT_GS_OK", "LUA SALASHE3 fim"])
    if p or not linhas:
        return p, linhas
    pmm, lmm = _memoria_por_modulo(prj, linhas, nome)  # HE13 no modo sala: a região da sala e o heap depois de cada uma
    p += pmm
    linhas = linhas + [f"HE3: {l}" for l in lmm]
    rx = re.compile(r"PS2ENGINE:PACOTESALA (OK|FAIL) sala (\S+): (\d+) objeto.*?(\d+) textura\(s\) na VRAM e (\d+) repetida\(s\), VRAM (\d+) de (\d+) KB \(pico (\d+), (\d+) sem lugar\)")
    salas = [m.groups() for l in linhas if (m := rx.search(l))]
    ordem = [s[1] for s in salas]
    if ordem[:3] != ["sala_a", "sala_b", "sala_a"]:
        return [f"{nome}: esperava o PACOTESALA de sala_a, sala_b e sala_a de novo; veio {ordem}"], linhas
    for veredito, sala, objetos, texturas, _rep, uso, cap, _pico, sem in salas[:3]:
        if veredito != "OK" or int(sem) or int(uso) > int(cap) or int(texturas) != HE3_POR_SALA or int(objetos) != HE3_POR_SALA:
            p.append(f"{nome}: a {sala} deu {veredito} com {objetos} objetos, {texturas} texturas, VRAM {uso} de {cap} KB e {sem} sem lugar")
    a1, b, a2 = salas[:3]
    # HE2 etapa 3: a sala_b veio inteira do buffer vizinho (pedida na sala_a); as outras entradas, do disco
    viz = [int(m.group(1)) for l in linhas if "PACOTESALA" in l and (m := re.search(r"; (\d+) do buffer vizinho", l))][:3]
    if len(viz) == 3 and viz != [0, HE3_POR_SALA, 0]:
        p.append(f"{nome}: do buffer vizinho vieram {viz} objetos (esperava 0 na sala_a, {HE3_POR_SALA} na sala_b e 0 na volta)")
    # o pedaço 3: a troca para a sala_b (o buffer inteiro pronto) é direta, sem o fade; as da sala_a, com
    dir_ = [int(m.group(1)) for l in linhas if "PACOTESALA" in l and (m := re.search(r"troca direta (\d)", l))][:3]
    if len(dir_) == 3 and dir_ != [0, 1, 0]:
        p.append(f"{nome}: as trocas diretas (sem o fade) foram {dir_} (esperava 0 na sala_a, 1 na sala_b e 0 na volta)")
    if not any(f"LUA SALAVIZINHA pedidos {HE3_POR_SALA}" in l for l in linhas):
        p.append(f"{nome}: o ps2.sala_vizinha não pôs os {HE3_POR_SALA} objetos da sala_b na fila")
    if a1[5] != a2[5]:
        p.append(f"{nome}: a sala_a usou {a1[5]} KB de VRAM na 1a entrada e {a2[5]} KB na 2a (a região não voltou ao zero)")
    if int(a1[5]) + int(b[5]) <= int(a1[6]):
        p.append(f"{nome}: as duas salas juntas ({int(a1[5]) + int(b[5])} KB) cabem na região de {a1[6]} KB: o teste não prova a troca")
    return p, linhas + [f"HE3: sala_a {a1[5]} KB, sala_b {b[5]} KB, a sala_a de novo {a2[5]} KB de VRAM numa região de {a1[6]} KB (as duas juntas {int(a1[5]) + int(b[5])} KB)"]


def _memoria_por_modulo(proj: Path, linhas: list[str], nome: str) -> tuple[list[str], list[str]]:
    """HE13 (28/11/2026): a tabela do orçamento da RAM por módulo da rodada (a parte fixa pelo size dos .o da build e o
    heap medido no jogo pelas linhas MEMETAPA e SALA), em tools/verify/saida/ps2_memoria_<rodada>.md. Devolve (problemas,
    detalhes): a falta da tabela numa rodada que rodou agora reprova; os números só são mostrados (o piso é de cada jogo)."""
    build = proj / "build"
    if not linhas or not build.is_dir() or not any(build.glob("*.o")):
        return [], []  # a rodada foi reaproveitada do último registro (sem a build)
    import memoria_modulos as mm
    if not mm.SIZE.exists():
        return [f"{nome}: a tabela da memória por módulo (HE13) sem o size do ps2dev ({mm.SIZE})"], []
    por = mm.fixa(build)
    reg = mm.do_registro("\n".join(linhas))
    if not por or not reg["etapas"]:
        return [f"{nome}: a tabela da memória por módulo (HE13) sem os .o da build ou sem as linhas MEMETAPA do jogo"], []
    arq = Path(__file__).resolve().parent / "saida" / ("ps2_memoria_" + "".join(c if c.isalnum() else "_" for c in nome) + ".md")
    arq.parent.mkdir(parents=True, exist_ok=True)
    arq.write_text(f"# A memória por módulo: rodada {nome}\n\n" + mm.tabela_md(por, reg), encoding="utf-8")
    fixo = sum(t["codigo"] + t["dados"] + t["bss"] + t["arena"] for t in por.values()) // 1024
    maiores = sorted(por.items(), key=lambda kv: -(kv[1]["codigo"] + kv[1]["dados"] + kv[1]["bss"] + kv[1]["arena"]))[:3]
    topo = ", ".join(f"{m} {(t['codigo'] + t['dados'] + t['bss'] + t['arena']) // 1024} KB" for m, t in maiores)
    etapas = " ".join(f"{e} {kb}" for e, kb in reg["etapas"][:8])
    livre = mm.livre_de_verdade(reg)
    sala = f"; livre depois da sala {livre[-1][0]}: {livre[-1][1]} KB" if livre else ""
    return [], [f"memória por módulo (HE13): fixo {fixo} KB ({topo}); heap por etapa em KB: {etapas}{sala}; a tabela em {arq.relative_to(arq.parents[3])}"]


def _malloc_quadro(linhas: list[str], proj: Path, root: Path) -> list[str]:
    """P11 (14/11/2026): os lugares que alocaram dentro do laço do jogo (PS2ENGINE:MALLOCQUADRO lugar ... por 0xENDERECO),
    com a função achada pelo mapa do ELF com símbolos (build/jogo_simbolos.elf, pelo nm do ps2dev)."""
    lugares = [l for l in linhas if "MALLOCQUADRO lugar" in l or "MALLOCQUADRO depois" in l]
    medido = next((l[10:] for l in linhas if "MALLOCQUADRO MEDIDO" in l), "")
    if not lugares and not medido:
        return []
    funcs: list[tuple[int, str]] = []
    nm = ferramentas_ps2(root) / "ps2dev" / "ps2dev" / "ee" / "bin" / "mips64r5900el-ps2-elf-nm.exe"
    elf = proj / "build" / "jogo_simbolos.elf"
    if nm.exists() and elf.exists():
        r = subprocess.run([str(nm), "-n", str(elf)], capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120)
        for l in r.stdout.splitlines():
            p = l.split()
            if len(p) == 3 and p[1] in "tTwW":
                funcs.append((int(p[0], 16), p[2]))
    out = [medido] if medido else []
    for l in lugares:
        m = re.search(r"0x([0-9A-Fa-f]{8})", l)
        nome = "?"
        if m and funcs:
            a = int(m.group(1), 16)
            antes = [f for f in funcs if f[0] <= a]
            nome = antes[-1][1] if antes else "?"
        out.append(f"{l[10:]} ({nome})")
    return out


def _percurso_lua(root: Path, jogo_lua: str = "") -> str:
    """O teste/percurso.lua que o gate junta ao jogo.lua, sem as linhas só de comentário (P39, 14/11/2026): o script do
    jogo tem no máximo 64 KB (Ps2Projeto.ScriptMax) e o do Mesh Depth já anda perto; o comentário não roda e ocupava 2,3 KB.
    U4 (28/11/2026): o jogo que declara PERCURSO.multidao leva também o teste/multidao.lua, depois do percurso."""
    teste = root / "engines" / "ps2" / "modelo3d" / "teste"
    texto = (teste / "percurso.lua").read_text(encoding="utf-8")
    if re.search(r"\bmultidao\s*=\s*\{", jogo_lua):
        texto += "\n" + (teste / "multidao.lua").read_text(encoding="utf-8")
    return "\n".join(l for l in texto.split("\n") if not l.lstrip().startswith("--"))


def _rodada(nome: str, proj: Path, env: dict, make: str, play: Path, run, tail, segundos: int, ps1cli: Path | None = None,
            make_args: tuple[str, ...] = (), ate: str = "PS2ENGINE:RESUMO", espera_max: int = 0,
            arquivos_host: dict[str, bytes] | None = None, elf: Path | None = None,
            marcas: list[str] | None = None) -> tuple[list[str], list[str], bytes | None]:
    """A rodada; se o jogo viu botões apertados (o teclado do PC, não o jogo), roda de novo uma vez. marcas: os
    autotestes exigidos (o padrão é o MARCAS da engine 3D; a engine 2D passa os dela)."""
    if not _selecionada(nome) and (r := _reaproveitar(nome, marcas)) is not None:
        return r
    r = _rodada_uma(nome, proj, env, make, play, run, tail, segundos, ps1cli, make_args, ate, espera_max, arquivos_host, elf, marcas)
    if (l := _com_botoes(r[1])) is not None:
        REPETIDAS.append(f"{nome}: rodada repetida ({l[18:]})")
        r = _rodada_uma(nome, proj, env, make, play, run, tail, segundos, ps1cli, make_args, ate, espera_max, arquivos_host, elf, marcas)
    return r


def _rodada_uma(nome: str, proj: Path, env: dict, make: str, play: Path, run, tail, segundos: int, ps1cli: Path | None = None,
                make_args: tuple[str, ...] = (), ate: str = "PS2ENGINE:RESUMO", espera_max: int = 0,
                arquivos_host: dict[str, bytes] | None = None, elf: Path | None = None,
                marcas: list[str] | None = None) -> tuple[list[str], list[str], bytes | None]:
    """Compila e roda; devolve (problemas, linhas do log, pixels da tela). Com ps1cli: grava a ISO pelo
    "ps1cli ps2 iso", confere o disco com o leitor próprio e dá boot pelo disco. arquivos_host: postos no host: do jogo
    durante a rodada (e apagados depois; o nome pode ter pastas, "ASSETS/PACOTE.BIN"). elf: um ELF já compilado (sem o make)."""
    problemas: list[str] = []
    d = _curto(proj)
    imagem = ["--elf", str((elf or proj / "build" / "jogo.elf").resolve())]
    if elf is not None:
        if not elf.exists():
            return [f"{nome}: falta o ELF {elf}"], [], None
    elif ps1cli is not None:
        r = run([str(ps1cli), "ps2", "iso", str(proj)], cwd=proj, timeout=900)
        iso, elf = proj / "build" / "jogo.iso", proj / "build" / "jogo.elf"
        if r.returncode != 0 or not iso.exists():
            return [f"{nome}: ps1cli ps2 iso falhou ({r.returncode})"] + tail(r.stdout + r.stderr, 8), [], None
        try:
            disco = _ler_iso(iso)
        except ValueError as e:
            return [f"{nome}: a ISO está errada: {e}"], [], None
        cnf = disco.get("SYSTEM.CNF", b"").decode("ascii", "replace")
        teste = disco.get("ASSETS/TESTE.BIN", b"")
        if "BOOT2 = cdrom0:\\JOGO.ELF;1" not in cnf:
            problemas.append(f"{nome}: SYSTEM.CNF sem o BOOT2 do jogo: {cnf!r}")
        if disco.get("JOGO.ELF") != elf.read_bytes():
            problemas.append(f"{nome}: o JOGO.ELF do disco não é o build/jogo.elf compilado")
        if len(teste) != 300000 or any(teste[k] != ((k * 31 + 7) ^ (k >> 8)) & 0xFF for k in range(0, len(teste), 997)):
            problemas.append(f"{nome}: ASSETS/TESTE.BIN do disco errado ({len(teste)} bytes)")
        if problemas:
            return problemas, [], None
        imagem = ["--disc", str(iso.resolve())]
    else:
        for alvo in ("clean", "all"):
            r = run([make, alvo, *make_args], cwd=Path(d), env=env, timeout=600)
            if r.returncode != 0:
                # a mensagem do erro, não as linhas de comando (todas têm o -Werror)
                erros = [l for l in (r.stdout + r.stderr).splitlines()
                         if not l.startswith(("mips64", "ee-")) and ("error" in l.lower() or "undefined" in l or "*** " in l)][:6]
                return [f"{nome}: make {alvo} falhou ({r.returncode})"] + (erros or tail(r.stdout + r.stderr, 8)), [], None
        if not (proj / "build" / "jogo.elf").exists():
            return [f"{nome}: o make terminou sem build/jogo.elf"], [], None
    host = _pasta_play() / "vfs" / "host"
    host.mkdir(parents=True, exist_ok=True)
    log, tela = host / "ps2engine.log", host / "ps2tela.ppm"
    for f in (log, tela):
        if f.exists():
            f.unlink()
    _fechar_play()
    postos = []
    for nome_arq, dados in (arquivos_host or {}).items():
        (host / nome_arq).parent.mkdir(parents=True, exist_ok=True)
        (host / nome_arq).write_bytes(dados)
        postos.append(host / nome_arq)
    p = subprocess.Popen([str(play), *imagem], cwd=str(play.parent),
                         stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    try:  # 12/11/2026: a janela do Play! fora da tela, sem roubar o foco (janela_fundo.py; PS_JANELA_VISIVEL=1 mostra)
        import janela_fundo
        janela_fundo.Fundo(p)
    except Exception:  # noqa: BLE001 - sem o segundo plano o gate roda igual
        pass
    linhas: list[str] = []
    t0 = time.time()
    try:
        # espera pelo progresso: enquanto o jogo escreve linhas novas, continua (o emulador fica bem mais lento quando
        # a placa de vídeo está ocupada com outros programas); parado por SEM_PROGRESSO segundos é trava; no máximo
        # ESPERA_MAX segundos no total
        ultimo, vistas = time.time(), 0
        while time.time() - t0 < (espera_max or ESPERA_MAX) and time.time() - ultimo < max(segundos, SEM_PROGRESSO) and p.poll() is None:
            time.sleep(0.5)
            try:
                linhas = [l for l in log.read_text(encoding="utf-8", errors="replace").splitlines() if l]
            except OSError:
                continue  # o Play! está regravando o arquivo
            if len(linhas) > vistas:
                vistas, ultimo = len(linhas), time.time()
            # o RESUMO (quadro 330) vem logo depois do FRAME 300: a contagem de todos os autotestes, como a TV mostra
            if any(l.startswith(ate) for l in linhas):
                break
    finally:
        _fechar_play()
        for f in postos:
            f.unlink(missing_ok=True)
        for f in sorted({q for f in postos for q in f.parents if host in q.parents}, key=lambda q: -len(q.parts)):
            try:
                f.rmdir()  # as pastas que os arquivos_host criaram, se ficaram vazias
            except OSError:
                pass
    try:
        linhas = [l for l in log.read_text(encoding="utf-8", errors="replace").splitlines() if l]
    except OSError:
        pass
    if not linhas:
        return [f"{nome}: o jogo não escreveu nada em host:ps2engine.log em {time.time() - t0:.0f} s"], [], None
    linhas.append(f"(gate: {time.time() - t0:.1f} s no Play!)")
    for m in (MARCAS if marcas is None else marcas):
        if not any(l.startswith("PS2ENGINE:" + m) for l in linhas):
            problemas.append(f"{nome}: falta o autoteste PS2ENGINE:{m}")
    problemas += [f"{nome}: {l}" for l in linhas if " FAIL" in l]
    # o registro do jogo cheio (LOG_MAX): o que veio depois não chegou, e uma falha ali passaria calada
    problemas += [f"{nome}: {l}" for l in linhas if l.startswith("PS2ENGINE:AVISO o registro encheu")]
    px = _ler_ppm(tela)
    _salvar(nome, px, linhas)
    if px is None:
        problemas.append(f"{nome}: host:ps2tela.ppm ausente ou fora do formato P6 {L}x{A}")
    elif len(set(px[i:i + 3] for i in range(0, len(px), 3 * 97))) < 8:
        problemas.append(f"{nome}: a tela lida da VRAM tem menos de 8 cores (vazia?)")
    return problemas, linhas, px


# a regra do FPS (2026-10-16): cada ponto do percurso com a média de pelo menos FPS_MINIMO quadros por segundo e nenhum
# quadro acima de QUADRO_MAXIMO_MS (a 59,94 Hz um quadro é 16,7 ms; um vsync perdido dá 33,4 ms)
FPS_MINIMO = 58.0
QUADRO_MAXIMO_MS = 20.0
ESPERA_PERCURSO = 1800  # segundos no máximo para a rodada do percurso e do robô de QA (os autotestes, as ~100 paradas e o robô)


def _pose_ao_vivo_teste(ossos: int = 25) -> bytes:
    """Um host:pose_ao_vivo.bin (o formato do src/pose_ao_vivo.h e do Ps2PoseAoVivo do C#) com as matrizes identidade:
    na rodada do percurso o jogo o acha e lê a cada 4 quadros, e o FPS medido já inclui essa leitura."""
    import struct
    ident = struct.pack("<12f", 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0)
    return b"POSV" + struct.pack("<iIif", 1, 1, ossos, 0.0) + bytes(12) + ident * ossos


# (HL0, 21/11) a exceção dos 30 fps fixos: o porte do HL2 tem a ordem do usuário para rodar a 30 fps (20/11). O projeto
# que a usa declara no ps2projeto.json o "fps_alvo": {"media": 28, "quadro_maximo_ms": 50, "motivo": "..."}. Sem o
# motivo escrito vale a regra 5 (58 fps e 20 ms); e nenhum projeto desce do piso abaixo (30 fps com as quedas).
FPS_PISO_EXCECAO = 28.0
QUADRO_TETO_EXCECAO_MS = 50.0


def alvo_de_fps(projeto: dict | None) -> tuple[tuple[float, float], list[str]]:
    """O alvo do percurso do projeto: ((fps mínimo, quadro máximo em ms), problemas). Sem o "fps_alvo", a regra 5."""
    padrao = (FPS_MINIMO, QUADRO_MAXIMO_MS)
    alvo = (projeto or {}).get("fps_alvo")
    if alvo is None:
        return padrao, []
    if not isinstance(alvo, dict) or not str(alvo.get("motivo") or "").strip():
        return padrao, ["fps_alvo: sem o \"motivo\" escrito; vale a regra 5 (58 fps e 20 ms)"]
    try:
        media, pior = float(alvo["media"]), float(alvo["quadro_maximo_ms"])
    except (KeyError, TypeError, ValueError):
        return padrao, ["fps_alvo: \"media\" e \"quadro_maximo_ms\" têm de ser números; vale a regra 5"]
    if media < FPS_PISO_EXCECAO or pior > QUADRO_TETO_EXCECAO_MS:
        return padrao, [f"fps_alvo: {media:g} fps e {pior:g} ms passam do piso da exceção "
                        f"({FPS_PISO_EXCECAO:g} fps e {QUADRO_TETO_EXCECAO_MS:g} ms); vale a regra 5"]
    return (media, pior), []


def _conferir_percurso(linhas: list[str], alvo: tuple[float, float] = (FPS_MINIMO, QUADRO_MAXIMO_MS), cenario: bool = True) -> list[str]:
    """Os pontos do percurso do FPS: cada um dentro do alvo (a regra 5, ou a exceção do projeto pelo alvo_de_fps), e o
    fim anotado."""
    if not linhas:
        return []
    fps_min, quadro_max = alvo
    problemas: list[str] = []
    pontos = [l for l in linhas if l.startswith("PS2ENGINE:LUA PERCURSO ") and not l.startswith(("PS2ENGINE:LUA PERCURSO FIM", "PS2ENGINE:LUA PERCURSO PULADO"))]
    if not any(l.startswith("PS2ENGINE:LUA PERCURSO FIM") for l in linhas):
        problemas.append(f"demo: o percurso do FPS não chegou ao fim ({len(pontos)} pontos medidos)")
    if not pontos:
        problemas.append("demo: o percurso do FPS não mediu nenhum ponto")
    for l in pontos:
        partes = l.split()
        try:
            sala, x, z, fps, pior = partes[2], partes[3], partes[4], float(partes[5]), float(partes[6])
        except (IndexError, ValueError):
            problemas.append(f"demo: linha do percurso fora do formato: {l}")
            continue
        if fps < fps_min or pior > quadro_max:
            problemas.append(f"demo: o FPS caiu em {sala} ({x}, {z}): {fps:.1f} fps, pior quadro {pior:.1f} ms (regra: >= {fps_min:.0f} fps e <= {quadro_max:.0f} ms)")
    # F2 (28/11/2026): nada de malloc no laço; a linha só existe no ELF que tem o ps2.mallocs
    for l in linhas:
        m = re.match(r"PS2ENGINE:LUA PERCURSO_MALLOC (\d+) ", l)
        if m and int(m.group(1)) > 0 and cenario:
            problemas.append(f"demo: {m.group(1)} chamada(s) ao alocador no percurso (F2: o laço sem malloc; o MALLOCQUADRO diz quem)")
        # U4 (28/11/2026): a rodada da multidão (teste/multidao.lua) no mesmo alvo do percurso
        m = re.match(r"PS2ENGINE:LUA PERCURSO_MULTIDAO (\d+) de (\d+) vivos, (\d+) desenhados \(.*\): ([\d.]+) fps, pior quadro ([\d.]+) ms", l)
        if m:
            vivos, pedidos, fps, pior = int(m.group(1)), int(m.group(2)), float(m.group(4)), float(m.group(5))
            if vivos < pedidos or fps < fps_min or pior > quadro_max:
                problemas.append(f"demo: a multidão de {pedidos} ficou com {vivos} vivos, {fps:.1f} fps e o pior quadro de {pior:.1f} ms (regra: todos vivos, >= {fps_min:.0f} fps e <= {quadro_max:.0f} ms)")
    return problemas[:12]


def _conferir_remotos(linhas: list[str], esperados: int) -> list[str]:
    """DT-164: o percurso do jogo que declara PERCURSO.remotos anda com esses jogadores remotos de mentira em volta do
    jogador, com o IK dos pés; a linha PERCURSO_REMOTOS do fim diz quantos e quantos atores passaram pelo IK."""
    if not linhas or esperados <= 0:
        return []
    r = [l for l in linhas if l.startswith("PS2ENGINE:LUA PERCURSO_REMOTOS ")]
    if not r:
        return [f"demo: o percurso não anotou os {esperados} jogadores remotos (PERCURSO_REMOTOS, DT-164)"]
    m = re.search(r"PERCURSO_REMOTOS (\d+) remotos .*ate (\d+) atores com o IK", r[-1])
    if not m or int(m.group(1)) != esperados or int(m.group(2)) < 1:
        return [f"demo: os remotos do percurso fora do esperado ({esperados} com o IK dos pés): {r[-1]}"]
    return []


def _conferir_pacote(nome: str, linhas: list[str]) -> list[str]:
    """O pacote do quadro (DT-143): nenhum quadro com triângulos de fora por falta dele (PACOTECHEIO) nem passando do fim
    (PACOTE FAIL), e nenhum com a cadeia da VIF1 cheia (VU1CHEIO); o pico (o último PACOTEPICO) vai junto na mensagem,
    para acertar o "pacoteKb" do projeto."""
    if not linhas:
        return []
    picos = [l for l in linhas if l.startswith("PS2ENGINE:PACOTEPICO ")]
    pico = picos[-1][len("PS2ENGINE:PACOTEPICO "):] if picos else "sem medida"
    problemas = [f"{nome}: {l[len('PS2ENGINE:'):]} (o pico: {pico})" for l in linhas
                 if l.startswith(("PS2ENGINE:PACOTECHEIO ", "PS2ENGINE:PACOTE FAIL ", "PS2ENGINE:VU1CHEIO "))][:3]
    if not any(l.startswith("PS2ENGINE:PACOTE ") for l in linhas):
        problemas.append(f"{nome}: o jogo não disse o tamanho do pacote do quadro (a linha PACOTE)")
    return problemas


def _conferir_rota(linhas: list[str], detalhes: list[str] | None = None) -> list[str]:
    """A rota (07/11, teste/rota.lua): o piloto andou todos os pontos (ROTA FIM passos=a/a), não travou e nenhum segundo
    andado ficou abaixo de 58 fps (a regra 5, a do PS2). As linhas ROTA SALA vão para os detalhes."""
    probs = []
    rota = [l.split("PS2ENGINE:LUA ", 1)[1] for l in linhas if l.startswith("PS2ENGINE:LUA ROTA ")]
    if detalhes is not None:
        detalhes += [f"rota: {l}" for l in rota if l.startswith("ROTA SALA") or l.startswith("ROTA FIM")]
    fim = next((l for l in rota if l.startswith("ROTA FIM")), None)
    if fim is None:
        return ["rota: o piloto não chegou ao ROTA FIM (teste/rota.lua)"]
    import re as _re
    m = _re.search(r"passos=(\d+)/(\d+) segundos=(\d+) abaixo=(\d+)", fim)
    if not m:
        return [f"rota: o ROTA FIM não tem os números: {fim}"]
    feitos, todos, abaixo = int(m.group(1)), int(m.group(2)), int(m.group(4))
    if feitos != todos:
        probs.append(f"rota: o piloto andou {feitos} de {todos} pontos ({fim})")
    for l in rota:
        if l.startswith("ROTA TRAVOU"):
            probs.append(f"rota: {l}")
    if abaixo > 0:
        ruins = [l for l in rota if l.startswith("ROTA SALA") and " abaixo=0 " not in l]
        probs.append(f"rota: {abaixo} segundo(s) andados abaixo de 58 fps (a regra 5): " + "; ".join(ruins))
    return probs


def _conferir_robo(linhas: list[str], saida: Path | None = None, avisos: list[str] | None = None, cenario: bool = True) -> list[str]:
    """O robô de QA (item 52a, teste/robo.lua): chegou ao fim, nenhum ponto com falha, nenhuma porta que não leva, nenhuma
    entidade num lugar ruim; e a oclusão de ambiente achou os objetos das salas (as linhas OCLUSAO). Grava as linhas do robô
    em saida (o mapa de calor do Studio lê de lá)."""
    if not linhas:
        return []
    problemas: list[str] = []
    robo = [l[len("PS2ENGINE:LUA "):] for l in linhas if l.startswith("PS2ENGINE:LUA ROBO ")]
    if saida is not None and robo:
        saida.parent.mkdir(parents=True, exist_ok=True)
        saida.write_text("\n".join(robo) + "\n", encoding="utf-8")
    if not any(l.startswith("ROBO FIM") for l in robo):
        problemas.append(f"demo: o robô de QA não chegou ao fim ({len(robo)} linhas)")
    pontos = 0
    for l in robo:
        p = l.split()
        if l.startswith(("ROBO FIM", "ROBO PULADO")):
            continue
        if l.startswith("ROBO SPAWN"):
            if len(p) >= 5 and p[4] != "0":
                problemas.append(f"demo: o robô achou {p[4]} entidade(s) num lugar ruim na sala {p[2]} (dentro de uma caixa ou abaixo do chão)")
            continue
        if l.startswith("ROBO PORTA"):
            if p[-1] == "falha":
                problemas.append(f"demo: a porta {p[3]} da sala {p[2]} não levou para {p[4]}")
            continue
        try:
            sala, x, z, falhas = p[1], p[2], p[4], int(p[7])
        except (IndexError, ValueError):
            problemas.append(f"demo: linha do robô fora do formato: {l}")
            continue
        pontos += 1
        if falhas > 0:
            problemas.append(f"demo: o robô achou {falhas} falha(s) em {sala} ({x}, {z}): {' '.join(p[8:])}")
        elif "quadro_lento" in p[8:] and avisos is not None:
            # anotado e vermelho no mapa de calor; a regra do FPS (que reprova) é a do percurso
            avisos.append(f"robô: quadro acima de {QUADRO_MAXIMO_MS:.0f} ms andando em {sala} ({x}, {z}): {p[5]} ms, EE {p[6]} us")
    if robo and pontos == 0:
        problemas.append("demo: o robô de QA não andou em nenhum ponto")
    if not cenario:  # MJ14 (04/12): o projeto de teste troca de sala no percurso (a carga aloca) e não tem oclusão
        return problemas[:12]
    oc = [l for l in linhas if l.startswith("PS2ENGINE:OCLUSAO sala=")]
    if not oc:
        problemas.append("demo: nenhuma sala montada com a oclusão de ambiente (as linhas OCLUSAO)")
    elif not any(" com_oclusao=0 " not in l and " vertices=0" not in l for l in oc):
        problemas.append("demo: a oclusão de ambiente não achou nenhum objeto na tabela do PC: " + oc[0])
    # o terreno (DT-200): o Farol tem terreno e a oclusão ligada; a ilha põe a versão dela no terreno, e o vértice mais
    # escuro tem de sair com a cor que o PC calculou
    ot = [l for l in linhas if l.startswith("PS2ENGINE:OCLUSAOTERRENO ")]
    problemas += [f"demo: a oclusão do terreno não deu a cor do PC: {l[len('PS2ENGINE:'):]}" for l in ot if l.startswith("PS2ENGINE:OCLUSAOTERRENO FAIL")][:2]
    if not any(l.startswith("PS2ENGINE:OCLUSAOTERRENO OK ") for l in ot):
        problemas.append("demo: nenhuma sala pôs a oclusão de ambiente no terreno (a linha OCLUSAOTERRENO OK)")
    return problemas[:12]


def _vag_teste(amostras: int, taxa: int) -> bytes:
    """Um VAG ("VAGp", cabeçalho de 48 bytes big-endian) com um tom de 440 Hz em ADPCM do SPU de filtro 0: cada bloco com o
    shift em que as 28 amostras cabem nos nibbles; o último bloco com a marca de fim."""
    import math, struct
    blocos = (amostras + 27) // 28
    dados = bytearray()
    for b in range(blocos):
        x = [int(8000 * math.sin(2 * math.pi * 440 * (b * 28 + i) / taxa)) if b * 28 + i < amostras else 0 for i in range(28)]
        maior, shift = max(abs(v) for v in x), 12
        while shift > 0 and (maior >> (12 - shift)) > 7:
            shift -= 1
        passo = 1 << (12 - shift)
        bl = bytearray(16)
        bl[0] = shift
        for i, v in enumerate(x):
            n = (v + passo // 2) // passo if v >= 0 else -((-v + passo // 2) // passo)
            n = max(-8, min(7, n))
            bl[2 + i // 2] |= (n & 0x0F) << ((i & 1) * 4)
        dados += bl
    dados += bytes([0, 1] + [0] * 14)
    cab = b"VAGp" + struct.pack(">IIII", 0x20, 0, len(dados), taxa) + bytes(12) + b"TESTE".ljust(16, b"\0")
    return bytes(cab) + bytes(dados)


def _rodada_pcsx2(proj: Path, cli: Path, run, tail, segundos: int) -> tuple[list[str], list[str], bytes | None, str | None]:
    """A 4ª rodada: o ELF já compilado de proj no PCSX2. Devolve (problemas, linhas, tela, motivo de não ter rodado)."""
    import json
    if not _selecionada("pcsx2"):
        return [], [], None, "fora das rodadas escolhidas pelo que mudou (verify.py ps2 --rodadas todas roda)"
    st = run([str(cli), "ps2", "status"], cwd=proj, timeout=60)
    linha = next((l for l in (st.stdout or "").splitlines() if "PCSX2" in l), "")
    if not linha.startswith("[OK]"):
        return [], [], None, linha or "o ps1cli não informou o PCSX2"
    dados = proj / "build" / "dopc.bin"
    dados.write_bytes(bytes((i * 13 + 5) & 0xFF for i in range(700)))
    for args in (["formatar", "--forcar"], ["salvar", "DOPC.SAV", str(dados)]):
        r = run([str(cli), "ps2", "cartao", "pcsx2", *args], cwd=proj, timeout=120)
        if r.returncode != 0:
            return [f"PCSX2: ps1cli ps2 cartao {args[0]} falhou"] + tail(r.stdout + r.stderr, 6), [], None, None
    tela = proj / "build" / "ps2tela.ppm"  # o host: do PCSX2 é a pasta do ELF
    if tela.exists():
        tela.unlink()
    t0 = time.time()
    r = run([str(cli), "ps2", "run", str(proj), "--sem-build", "--emulador", "pcsx2", "--seconds", str(segundos), "--json"], cwd=proj, timeout=segundos + 120)
    try:
        saida = json.loads(r.stdout[r.stdout.index("{"):])
        linhas = [l for l in saida["run"]["linhas"] if l]
    except (ValueError, KeyError, TypeError):
        return ["PCSX2: a saída do ps1cli ps2 run não é o JSON esperado"] + tail(r.stdout + r.stderr, 8), [], None, None
    linhas.append(f"(gate: {time.time() - t0:.1f} s no PCSX2)")
    problemas = [f"PCSX2: falta o autoteste PS2ENGINE:{m}" for m in MARCAS + ["CARTAOPC OK"] if not any(l.startswith("PS2ENGINE:" + m) for l in linhas)]
    problemas += [f"PCSX2: {l}" for l in linhas if " FAIL" in l]
    prova = proj / "build" / "prova.bin"
    r = run([str(cli), "ps2", "cartao", "pcsx2", "carregar", "PROVA.SAV", str(prova)], cwd=proj, timeout=120)
    if r.returncode != 0 or not prova.exists():
        problemas.append("PCSX2: o Studio não leu o PROVA.SAV que o jogo gravou no cartão: " + " ".join(tail(r.stdout + r.stderr, 3)))
    elif prova.read_bytes() != bytes((i * 7 + 3) & 0xFF for i in range(1000)):
        problemas.append("PCSX2: o PROVA.SAV lido pelo Studio não tem os bytes que o jogo gravou")
    else:
        linhas.append("(gate: o Studio leu o PROVA.SAV do cartão do PCSX2: 1000 bytes certos, soma conferida)")
    px = _ler_ppm(tela)
    _salvar("pcsx2", px, linhas)
    if px is None:
        problemas.append("PCSX2: host:ps2tela.ppm ausente ou fora do formato")
    return problemas, linhas, px, None


def _rede_do_pcsx2() -> bool:
    """A rede ligada no PCSX2 do usuário (o DEV9: EthEnable = true e o tipo escolhido), como o Ps2Pcsx2.RedeDoUsuario."""
    ini = Path(os.path.expanduser("~")) / "Documents" / "PCSX2" / "inis" / "PCSX2.ini"
    if not ini.exists():
        return False
    secao, ligada, api = None, False, False
    for l in ini.read_text(encoding="utf-8", errors="replace").splitlines():
        l = l.strip()
        if l.startswith("[") and l.endswith("]"):
            secao = l[1:-1]
        elif secao == "DEV9/Eth" and "=" in l:
            k, v = (x.strip() for x in l.split("=", 1))
            ligada |= k == "EthEnable" and v.lower() == "true"
            api |= k == "EthApi" and v not in ("", "Unset")
    return ligada and api


def _ip_do_pc() -> str | None:
    """O IP do PC na rede de casa (o que o PS2 do PCSX2 usa para achar o servidor): o da placa que sai para fora."""
    import socket
    s = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
    try:
        s.connect(("192.0.2.1", 9))  # (nenhum pacote sai: só escolhe a placa)
        return s.getsockname()[0]
    except OSError:
        return None
    finally:
        s.close()


COMO_LIGAR_REDE = ("abra o PCSX2, Configurações > Rede e HDD > Ethernet: marque Ativar, Tipo de Ethernet = Sockets, Dispositivo = Auto "
                   "e Interceptar DHCP; feche o PCSX2")


def _rodada_rede(base: Path, tmp: Path, env: dict, make: str, cli: Path, run, tail, segundos: int) -> tuple[list[str], list[str], str | None]:
    """A rodada do PCSX2 com rede (item 50c, opcional): o build REDE_TESTE liga a rede pelo DHCP e fala com o
    ps1cli ps2 servidor rodando no PC. Sem a rede ligada no PCSX2 do usuário, não roda (SKIP explicado)."""
    if not _rede_do_pcsx2():
        return [], [], "a rede do PCSX2 está desligada (o DEV9); para ligar: " + COMO_LIGAR_REDE
    ip = _ip_do_pc()
    if not ip:
        return [], [], "o PC não tem uma placa de rede com saída (o IP para o servidor)"
    proj = tmp / "engines" / "ps2" / "com_rede"
    shutil.copytree(base, proj, ignore=shutil.ignore_patterns("build"))
    d = _curto(proj)
    for alvo in ("clean", "all"):
        # RM6 (23/11): com o HTTPS junto, o HTTPSREDE faz o GET de https://example.com/ pela mesma rede, depois do REDEIOP
        r = run([make, alvo, "REDE=sim", "REDE_TESTE=sim", f"REDE_SERVIDOR={ip}", "HTTPS=sim"], cwd=Path(d), env=env, timeout=600)
        if r.returncode != 0:
            return [f"rede: make {alvo} falhou ({r.returncode})"] + tail(r.stdout + r.stderr, 8), [], None
    srv = subprocess.Popen([str(cli), "ps2", "servidor", "--segundos", str(segundos * 4)], cwd=str(proj),
                           stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace")
    try:
        r = run([str(cli), "ps2", "run", str(proj), "--sem-build", "--emulador", "pcsx2", "--rede", "--seconds", str(segundos * 3), "--json"],
                cwd=proj, timeout=segundos * 3 + 120)
    finally:
        srv.terminate()
        saida_srv = srv.communicate(timeout=30)[0]
    try:
        linhas = [l for l in json.loads(r.stdout[r.stdout.index("{"):])["run"]["linhas"] if l]
    except (ValueError, KeyError, TypeError):
        return ["rede: a saída do ps1cli ps2 run não é o JSON esperado"] + tail(r.stdout + r.stderr, 8), [], None
    linhas += [f"(servidor) {l.strip()}" for l in saida_srv.splitlines() if "jogador" in l]
    problemas = [f"rede: {l}" for l in linhas if " FAIL" in l]
    if not any(l.startswith("PS2ENGINE:REDEIOP OK") for l in linhas):
        problemas.append("rede: esperava 'REDEIOP OK' (o DHCP no PCSX2 e o OLA com o servidor do PC em " + ip + ")")
    elif not any(l.startswith("PS2ENGINE:HTTPSREDE OK") for l in linhas):
        # RM6: com a rede de pé, o HTTPS de verdade (a hora pelo SNTP, o DNS do IOP, o TLS com o certificado conferido)
        problemas.append("rede: esperava 'HTTPSREDE OK' (o GET de https://example.com/ com o certificado conferido): "
                         + next((l for l in linhas if "HTTPSREDE" in l), "a linha HTTPSREDE não apareceu"))
    return problemas, linhas, None


def _rodadas_item55(root: Path, tmp: Path, com: Path, dsc: Path, cli: Path | None, env: dict, make: str, play: Path, run, tail,
                    segundos: int) -> tuple[list[str], list[str]]:
    """As rodadas do item 55 (o Mesh Depth). Devolve (problemas, detalhes)."""
    problemas: list[str] = []
    detalhes: list[str] = []
    # E5: a queda segura para 30 fps fixos (src/ritmo.h): a carga de mentira do RITMO30 derruba para 30 (2 VSyncs por
    # quadro, a lógica a 60 Hz) e, sem ela, o jogo volta a 60 depois de 3 janelas limpas
    rit = tmp / "engines" / "ps2" / "com_modelo_ritmo"
    shutil.copytree(com, rit, ignore=shutil.ignore_patterns("build"))
    pr, lr, _ = _rodada("queda para 30 fps (E5)", rit, env, make, play, run, tail, segundos, make_args=("QUEDA30=sim", "QUEDA30_TESTE=sim"),
                        ate="PS2ENGINE:RITMO30", espera_max=900)
    for m in ("RITMOTEST OK", "RITMO ligado", "RITMO30 OK"):
        if lr and not any(l.startswith("PS2ENGINE:" + m) for l in lr):
            pr.append(f"queda para 30 fps (E5): esperava '{m}'")
    problemas += pr
    detalhes += [f"E5: {l}" for l in lr if "RITMO" in l]
    po6, do6 = _rodada_opl(tmp, dsc, cli, env, make, play, run, tail, segundos)
    problemas += po6
    detalhes += do6
    # E3 + E7, E4, E2, E1 e E8 no jogo: o Mesh Depth (os 4 lutadores, o combate no EE, o orçamento, o percurso, a fita e a
    # luta pela rede de mentira) e o multitap no PCSX2
    import sys
    import ps2_luta
    pm, dm = ps2_luta.rodadas_meshdepth(sys.modules[__name__], root, tmp, cli, env, make, play, run, tail, segundos)
    pt, dt = ps2_luta.rodada_multitap(sys.modules[__name__], tmp, com, cli, env, make, run, tail, segundos)
    return problemas + pm + pt, detalhes + dm + dt


def _rodada_opl(tmp: Path, dsc: Path, cli: Path | None, env: dict, make: str, play: Path, run, tail, segundos: int) -> tuple[list[str], list[str]]:
    """E6 (item 55): a rodada pela pasta da aba Apps do OPL. Devolve (problemas, detalhes)."""
    problemas: list[str] = []
    detalhes: list[str] = []
    # E6: o ELF pela aba Apps do OPL: a pasta do ps1cli ps2 opl (o ELF do build do disco, o title.cfg e os arquivos da ISO)
    # posta no host: e o ELF rodando de lá; o jogo acha o pacote, a voz e o arquivo de teste pela pasta do argv[0]
    # fora da escolha das rodadas: o registro da última vez (a pasta do OPL sai do build do disco, que também não rodou)
    reuso = None if _selecionada("pela pasta do OPL (E6)") else _reaproveitar("pela pasta do OPL (E6)", None)
    if reuso is not None:
        po, lo, _ = reuso
    else:
        if cli is None or not (dsc / "build" / "jogo.elf").exists():
            problemas.append("pasta do OPL (E6): falta o ps1cli ou o ELF do build do disco (a rodada do disco não compilou)")
            return problemas, detalhes
        saida = tmp / "opl"
        r = run([str(cli), "ps2", "opl", str(dsc), "--sem-build", "--saida", str(saida)], cwd=dsc, timeout=300)
        pastas = sorted((saida / "APPS").glob("*/")) if (saida / "APPS").exists() else []
        if r.returncode != 0 or "[PS2 OPL OK]" not in r.stdout or len(pastas) != 1:
            problemas += ["pasta do OPL (E6): ps1cli ps2 opl falhou"] + tail(r.stdout + r.stderr, 6)
            return problemas, detalhes
        app = pastas[0]
        titulo = (app / "title.cfg").read_text(encoding="utf-8") if (app / "title.cfg").exists() else ""
        if "boot=JOGO.ELF" not in titulo or "title=" not in titulo:
            problemas.append(f"pasta do OPL (E6): title.cfg sem o title= e o boot=JOGO.ELF: {titulo!r}")
        if (app / "JOGO.ELF").read_bytes() != (dsc / "build" / "jogo.elf").read_bytes():
            problemas.append("pasta do OPL (E6): o JOGO.ELF da pasta não é o ELF do build do disco")
        arquivos = {f.relative_to(app).as_posix(): f.read_bytes() for f in app.rglob("*") if f.is_file() and f.name not in ("JOGO.ELF", "title.cfg")}
        for k in ("ASSETS/PACOTE.BIN", "ASSETS/TESTE.BIN", "VOZ/TESTE.VAG"):
            if k not in arquivos:
                problemas.append(f"pasta do OPL (E6): falta {k} na pasta")
        po, lo, _ = _rodada("pela pasta do OPL (E6)", dsc, env, make, play, run, tail, segundos * 2, arquivos_host=arquivos, elf=app / "JOGO.ELF")
    for m in ("BOOT_OK modelo 3D, ps2sdk (host:", "PASTA os arquivos do jogo vem da pasta do ELF: host:", "PASTATEST OK", "PASTALIDA OK",
              "PACOTETEST OK", "DISCOTEST OK", "VOZDISCO OK", "INTRO OK", "RESUMO OK"):
        if lo and not any(l.startswith("PS2ENGINE:" + m) for l in lo):
            po.append(f"pasta do OPL (E6): esperava '{m}'")
    problemas += po
    detalhes += [f"E6: {l}" for l in lo if any(k in l for k in ("BOOT_OK", "PASTA", "PACOTETEST", "DISCOTEST", "VOZDISCO", "RESUMO"))]
    return problemas, detalhes


def ferramentas_ps2(root: Path) -> Path:
    """O tools/ps2 (o ps2dev e o Play!, fora do git): o do projeto; numa worktree sem ele, o do checkout principal (só
    lido, sem junção: a regra das worktrees, 28/11)."""
    p = root / "tools" / "ps2"
    if (p / "ps2dev").exists():
        return p
    r = subprocess.run(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"], cwd=str(root), capture_output=True, text=True)
    principal = Path(r.stdout.strip()).parent / "tools" / "ps2" if r.returncode == 0 and r.stdout.strip() else p
    return principal if (principal / "ps2dev").exists() else p


def run_ps2_check(a, Result, PASS, FAIL, SKIP, root: Path, clean_copy, run, tail, find_make) -> Result:
    dev = ferramentas_ps2(root) / "ps2dev" / "ps2dev"
    play = ferramentas_ps2(root) / "play" / "Play.exe"
    make = find_make()
    # numa worktree o ps2dev é o do checkout principal: o ps1cli e os testes .NET (o Ps2Ferramentas.Ps2Dev) o acham pelo
    # PS2DEV; sem ele procuravam o da worktree e o build do editor pelo ps2gl falhava (o gate da junção, 29/11)
    if dev.exists() and not (root / "tools" / "ps2" / "ps2dev").exists():
        os.environ.setdefault("PS2DEV", str(dev))
    falta = [n for n, ok in (("ps2dev (tools/ps2/ps2dev)", (dev / "ee" / "bin" / "mips64r5900el-ps2-elf-gcc.exe").exists()),
                             ("emulador Play! (tools/ps2/play)", play.exists()), ("make", make is not None)) if not ok]
    if falta:
        return Result("ps2", SKIP, "ferramentas do PS2 ausentes: " + ", ".join(falta), ["instale com: sh tools/ps2_setup/instalar.sh"])
    _config_play()
    REPETIDAS.clear()
    REAPROVEITADAS.clear()
    # os arquivos da recarga (DT-103) que uma rodada antiga pode ter deixado no host: do Play! (só a do disco usa)
    for velho in [*(_pasta_play() / "vfs" / "host").glob("tex*.bin"), _pasta_play() / "vfs" / "host" / "vu1.bin"]:
        velho.unlink(missing_ok=True)
    AVISOS_ROBO.clear()
    tmp = clean_copy(["engines/ps2"])
    try:
        base = tmp / "engines" / "ps2" / "modelo3d"
        if not (base / "Makefile").exists():
            return Result("ps2", FAIL, "engines/ps2/modelo3d/Makefile não está no git")
        d = _curto(dev)
        env = dict(os.environ)
        env.update(PS2DEV=d, PS2SDK=d + "/ps2sdk", GSKIT=d + "/gsKit")
        env["PATH"] = os.pathsep.join([str(dev / "bin"), str(dev / "ee" / "bin"), str(dev / "iop" / "bin"),
                                       str(Path(make).parent), env.get("PATH", "")])
        segundos = max(int(getattr(a, "seconds", 25) or 25), 45)
        com = tmp / "engines" / "ps2" / "com_modelo"
        shutil.copytree(base, com)
        (com / "src" / "modelos_ia.c").write_text(_modelos_teste(), encoding="utf-8")
        (com / "src" / "sons_ia.c").write_text(_sons_teste(), encoding="utf-8")
        (com / "src" / "script_jogo.c").write_text(_script_c('NOME = "objetos"\n' + LUA_TESTE), encoding="utf-8")
        # a intro em MPEG (o clipe do MPEGTEST): toca no IPU antes do jogo
        (com / "src" / "video_intro.c").write_text(_intro_c((base / "teste" / "video_teste.m2v").read_bytes(), 1,
                                                          (base / "teste" / "som_teste.ogg").read_bytes()), encoding="utf-8")
        cap_host = _pasta_play() / "vfs" / "host" / "quadro.bin"
        if cap_host.exists():
            cap_host.unlink()
        p1, l1, px1 = _rodada("modelo3d", base, env, make, play, run, tail, segundos)
        cap1 = cap_host.read_bytes() if cap_host.exists() else None  # M13: a cadeia do quadro 140 (o CAPTURATEST)
        # P39: a pilha do EE, estática: o grafo de chamadas do GCC (build/*.ci, -fcallgraph-info) do build desta rodada; o
        # pior caminho a partir do main cabe com 16 KB de folga no _stack_size do linkfile e sem recursão sem limite
        cli_pi = _ps1cli(root)
        if cli_pi is None:
            p1.append("pilha do EE: falta o ps1cli (compile o .NET: verify.py dotnet)")
        elif (base / "build").is_dir():
            pi = subprocess.run([str(cli_pi), "pilha", str(base), "--ps2", "--json"], capture_output=True, text=True, encoding="utf-8",
                                errors="replace", timeout=300)
            try:
                jp = json.loads(pi.stdout)
            except ValueError:
                jp = {"ok": False, "error": "o ps1cli pilha --ps2 não devolveu JSON"}
            caminho = " -> ".join(f"{x['function']} ({x['bytes']})" for x in jp.get("path", [])[:6])
            if jp.get("ok"):
                l1.append(f"PILHA_EE OK pior caminho {jp['worstBytes']} bytes de {jp['freeBytes']} ({caminho}); {jp.get('indirectCalls')} chamadas por ponteiro fora do grafo")
            else:
                p1.append("pilha do EE: " + (jp.get("error") or f"pior caminho {jp.get('worstBytes')} bytes não cabe em {jp.get('freeBytes')} com 16 KB de folga, "
                                                               f"ou recursão sem limite declarado: {jp.get('recursion')} ({caminho})"))
        # P10: o mapa da memória da VU1, o do vu1.h contra os endereços fixos escritos no vu1.vsm
        pm, lm = _mapa_vu1(root / "engines" / "ps2" / "modelo3d" / "src")
        p1 += pm
        if lm and not pm:
            l1.append(lm)
        # P11: as alocações dentro do laço do jogo, com o nome da função (por enquanto só medidas, sem reprovar)
        l1 += _malloc_quadro(l1, base, root)
        p2, l2, px2 = _rodada("com objetos da IA", com, env, make, play, run, tail, segundos)
        pmm, lmm = _memoria_por_modulo(com, l2, "com objetos da IA")
        p2 += pmm
        l2 += lmm
        # a mesma cena desenhada só pelo EE (DESENHO=ee): a tela tem de ser a mesma da VU1
        com_ee = tmp / "engines" / "ps2" / "com_modelo_ee"
        shutil.copytree(com, com_ee, ignore=shutil.ignore_patterns("build"))
        p2e, l2e, px2e = _rodada("com objetos da IA, desenho ee", com_ee, env, make, play, run, tail, segundos, make_args=("DESENHO=ee",))
        # a mesma cena com a tela e o zbuffer de 16 bits (TELA=16, com o pontilhado do GS): os autotestes leem a tela de 16
        # bits (o TEXTOTEST com o amarelo exato, o TEX4TEST com a folga dos 5 bits) e a VRAM livre cresce
        com_16 = tmp / "engines" / "ps2" / "com_modelo_16"
        shutil.copytree(com, com_16, ignore=shutil.ignore_patterns("build"))
        # e com os pacotes da VIF1 pelo UCAB (UCAB=sim, item 20): todos os autotestes da VU1 desta rodada passam por ele
        # e com o recorte dos objetos na VU1 (RECORTE=vu1, item 24)
        p216, l216, _ = _rodada("com objetos da IA, tela 16, UCAB, recorte na VU1", com_16, env, make, play, run, tail, segundos, make_args=("TELA=16", "UCAB=sim", "RECORTE=vu1"))
        # a mesma cena em 480p (sem entrelaçar, em quadro) e 16:9 (VIDEO=480p LARGA=sim): todos os autotestes de novo
        com_480 = tmp / "engines" / "ps2" / "com_modelo_480p"
        shutil.copytree(com, com_480, ignore=shutil.ignore_patterns("build"))
        # nesta rodada o personagem é o "Soldado" pronto do Studio (2 pernas e cabeça: o IK dos pés e o olhar no jogo)
        import json as _json
        pj = com_480 / "ps2projeto.json"
        info = _json.loads(pj.read_text(encoding="utf-8")) if pj.exists() else {}
        info["personagem"] = "Soldado"
        pj.write_text(_json.dumps(info, ensure_ascii=False, indent=2), encoding="utf-8")
        cli_p = _ps1cli(root)
        if cli_p is not None:
            subprocess.run([str(cli_p), "ps2", "personagem", str(com_480)], capture_output=True, timeout=300)
        # e com o anel de texturas forçado (ANEL=forcado: a textura do objeto sobe pelo anel a cada quadro, anel.c)
        p480, l480, px480 = _rodada("com objetos da IA, 480p e 16:9, anel forçado", com_480, env, make, play, run, tail, segundos,
                                    make_args=("VIDEO=480p", "LARGA=sim", "ANEL=forcado"))
        # e pelo ps2gl (DESENHO=ps2gl): a mesma cena pela biblioteca estilo OpenGL
        com_gl = tmp / "engines" / "ps2" / "com_modelo_gl"
        shutil.copytree(com, com_gl, ignore=shutil.ignore_patterns("build"))
        # no ps2gl o MPEG não toca (o GS é dele): a intro vai em Theora
        (com_gl / "src" / "video_intro.c").write_text(_intro_c((base / "teste" / "video_teste.ogv").read_bytes(), 0), encoding="utf-8")
        p2g, l2g, px2g = _rodada("com objetos da IA, desenho ps2gl", com_gl, env, make, play, run, tail, segundos, make_args=("DESENHO=ps2gl",))
        # o menu (item 25): MENU=sim com o roteiro de botões (MENU_TESTE=sim): o título, o menu, as opções (a música +10,
        # gravadas no cartão), o Começar, o carregamento e o jogo; o novo_jogo() do script salva e lê o save de volta
        com_menu = tmp / "engines" / "ps2" / "com_modelo_menu"
        shutil.copytree(com, com_menu, ignore=shutil.ignore_patterns("build"))
        (com_menu / "src" / "script_jogo.c").write_text(_script_c('NOME = "menu"\n' + LUA_TESTE + '''
function novo_jogo()
  local ok = ps2.salvar("fase=3;vidas=2")
  ps2.log("MENU novo_jogo salvar=" .. tostring(ok) .. " carregar=" .. tostring(ps2.carregar()) .. " musica=" .. ps2.opcoes().musica)
  ps2.ir_para("inicio", 0, 0, 0)
  local d = ps2.dialogo("Velho", "Bem-vindo. Cuidado com o porão.")
  ps2.log("DIALOGO " .. d .. " aberto=" .. tostring(ps2.dialogo_aberto()))
  ps2.creditos({ "# Fim", "", "Obrigado" }, 8)
  ps2.log("CREDITOS comecaram ativos=" .. tostring(ps2.creditos_ativos()))
end
function creditos_fim()
  ps2.log("CREDITOS fim ativos=" .. tostring(ps2.creditos_ativos()))
end
function entrar_sala(nome)
  ps2.porta(20, 0, 20, 21, 2, 21, "longe", 0, 0, 0)
  ps2.camera_fixa(-50, -5, -50, 50, 20, 50, 6, 5, 6)
  local m = ps2.entidade("mob", 0.5, 0, 0.5)
  ps2.entidade_config(m, { recarga = 10 })
  ps2.log("SALA entrou em " .. nome .. " (atual " .. ps2.sala_atual() .. ")")
  -- EF58: o autosave ao entrar na sala, lido de volta do cartão
  local salvo = ps2.salvar("auto;sala=" .. nome)
  ps2.log("AUTOSAVE sala=" .. nome .. " salvar=" .. tostring(salvo) .. " carregar=" .. tostring(ps2.carregar()))
end
-- os spawns (item 41): a engine chama depois do entrar_sala (como o que o Studio gera do spawns.json); longe do jogador
function spawns_sala(nome)
  local a = ps2.spawn("mob", 15, 0, 15, { maximo = 2, total = 2, gatilho = "entrar", renascer = "sempre", recarga = 0 })
  local b = ps2.spawn("chefe", 15, 0, 15, { gatilho = "onda", depois = a, renascer = "uma_vez", total = 1, marca = 32000 })
  local ruim = ps2.spawn("mob", 0, 0, 0, { maximo = 99 })
  ps2.log("SPAWNLUA " .. nome .. " a=" .. tostring(a) .. " b=" .. tostring(b) .. " ruim=" .. tostring(ruim))
end
function entidade_evento(n, ev, v)
  if ev == "ataque" and not ATACOU then
    ATACOU = true
    ps2.log("ENT " .. ev .. " da entidade " .. n .. " (estado " .. ps2.entidade_info(n).estado .. ")")
  end
end
'''), encoding="utf-8")
        pmenu, lmenu, _ = _rodada("com objetos da IA, menu", com_menu, env, make, play, run, tail, segundos, make_args=("MENU=sim", "MENU_TESTE=sim"))
        # o HTTPS (RM1, 23/11): o mesmo jogo com REDE=sim HTTPS=sim (o curl e o wolfSSL do ps2dev dentro do ELF); sem rede no
        # Play!, o HTTPSTEST confere o curl com o wolfSSL, a URL, a conta do SNTP e as raízes da Mozilla no wolfSSL
        com_https = tmp / "engines" / "ps2" / "com_modelo_https"
        shutil.copytree(com, com_https, ignore=shutil.ignore_patterns("build"))
        phttps, lhttps, _ = _rodada("com objetos da IA, https (RM1)", com_https, env, make, play, run, tail, segundos,
                                    make_args=("REDE=sim", "HTTPS=sim"))
        if _selecionada("com objetos da IA, https (RM1)") and not phttps and not any(l.startswith("PS2ENGINE:HTTPSTEST OK") for l in lhttps):
            phttps.append("https (RM1): esperava 'HTTPSTEST OK' no build REDE=sim HTTPS=sim: "
                          + next((l for l in lhttps if "HTTPSTEST" in l), "a linha HTTPSTEST não apareceu"))
        # RM2: o pedido pelo Lua abre (o número 0) e, sem a rede ligada no Play!, vira erro com o porquê certo
        if _selecionada("com objetos da IA, https (RM1)") and lhttps:
            if not any("LUA gate5 objetos https_pedir=0 nil" in l for l in lhttps):
                phttps.append("https (RM2): esperava 'gate5 objetos https_pedir=0 nil' do Lua: "
                              + next((l for l in lhttps if "gate5" in l), "a linha gate5 não apareceu"))
            if not any("LUA gate6 objetos https_estado=erro codigo=0 a rede nao esta pronta" in l for l in lhttps):
                phttps.append("https (RM2): esperava 'gate6 ... https_estado=erro ... a rede nao esta pronta' do Lua: "
                              + next((l for l in lhttps if "gate6" in l), "a linha gate6 não apareceu"))
            # RM3: o WebSocket sem rede (o WSTEST) e pelo Lua (abre no lugar 1, vira erro sem a rede, não manda nem recebe)
            if not any(l.startswith("PS2ENGINE:WSTEST OK") for l in lhttps):
                phttps.append("https (RM3): esperava 'WSTEST OK': " + next((l for l in lhttps if "WSTEST" in l), "a linha WSTEST não apareceu"))
            if not any("LUA gate7 objetos ws_abrir=1 nil" in l for l in lhttps):
                phttps.append("https (RM3): esperava 'gate7 objetos ws_abrir=1 nil' do Lua: " + next((l for l in lhttps if "gate7" in l), "a linha gate7 não apareceu"))
            # RM4: o ENet (o build da rodada https tem REDE=sim)
            if not any(l.startswith("PS2ENGINE:ENETTEST OK") for l in lhttps):
                phttps.append("https (RM4): esperava 'ENETTEST OK': " + next((l for l in lhttps if "ENETTEST" in l), "a linha ENETTEST não apareceu"))
            if not any("LUA gate9 objetos enet_conectar=false estado=erro a rede nao esta pronta" in l for l in lhttps):
                phttps.append("https (RM4): esperava 'gate9 objetos enet_conectar=false estado=erro a rede nao esta pronta' do Lua: "
                              + next((l for l in lhttps if "gate9" in l), "a linha gate9 não apareceu"))
            if not any("LUA gate8 objetos ws_estado=erro mandar=false receber=nil a rede nao esta pronta" in l for l in lhttps):
                phttps.append("https (RM3): esperava 'gate8 objetos ws_estado=erro mandar=false receber=nil a rede nao esta pronta' do Lua: "
                              + next((l for l in lhttps if "gate8" in l), "a linha gate8 não apareceu"))
        # a fita (item 49k): a mesma cena gravada com o roteiro de botões do gate (FITA_TESTE: anda, pula e gira entre os
        # quadros 205 e 300, o fim no 310) e repetida pelo host:FITA.BIN num build de repetição: o estado no fim (o
        # jogador, a câmera, a sala e as entidades) tem de ser o mesmo
        fita_host = _pasta_play() / "vfs" / "host" / "FITA.BIN"
        if fita_host.exists():
            fita_host.unlink()
        com_fg = tmp / "engines" / "ps2" / "com_modelo_fita_gravar"
        shutil.copytree(com, com_fg, ignore=shutil.ignore_patterns("build"))
        pfg, lfg, _ = _rodada("fita: gravar", com_fg, env, make, play, run, tail, segundos, make_args=("FITA=gravar", "FITA_TESTE=sim", "FITA_QUADROS=310"))
        com_fr = tmp / "engines" / "ps2" / "com_modelo_fita_repetir"
        shutil.copytree(com, com_fr, ignore=shutil.ignore_patterns("build"))
        pfr, lfr, _ = _rodada("fita: repetir", com_fr, env, make, play, run, tail, segundos, make_args=("FITA=repetir",)) if fita_host.exists() or not _selecionada("fita: repetir") else (["fita: gravar não deixou o host:FITA.BIN"], [], None)
        if lfg and not any(l.startswith("PS2ENGINE:FITAGRAVOU OK 310 quadros") for l in lfg):
            pfg.append("fita: gravar: esperava 'FITAGRAVOU OK 310 quadros' (a fita gravada no host:)")
        if lfr and not any(l.startswith("PS2ENGINE:REPLAYTEST OK 310 quadros repetidos") for l in lfr):
            pfr.append("fita: repetir: esperava 'REPLAYTEST OK 310 quadros repetidos' (o estado no fim igual ao gravado)")
        # 3ª rodada: o disco (ISO pelo ps1cli, conferida pelo leitor daqui, boot pelo SYSTEM.CNF)
        cli = _ps1cli(root)
        dsc = tmp / "engines" / "ps2" / "disco"
        shutil.copytree(base, dsc)
        # a abertura em fases (M12): uma fase só de cor (linear) e uma com a imagem logo_gate de assets/telas (suave),
        # pelo Ps2Abertura do C#; o ABERTURATEST confere o meio da tela no meio do ficar e do aparecer de cada uma
        (dsc / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "TesteDisco", "modelo": "modelo3d", '
                                             '"terrenoTamanho": 32, "terrenoAltura": 4, "terrenoLado": 33, "abertura": ['
                                             '{"cor": [40, 90, 160], "aparecer": 20, "ficar": 30, "sumir": 10, "curva": "linear"}, '
                                             '{"imagem": "logo_gate", "cor": [0, 0, 0], "aparecer": 20, "ficar": 30, "sumir": 10, "curva": "suave"}]}',
                                             encoding="utf-8")
        _terreno_teste(dsc / "assets" / "terreno")  # pelo Ps2Terreno do C#
        (dsc / "assets" / "telas").mkdir(parents=True)
        shutil.copy(base / "teste" / "imagem_tela.png", dsc / "assets" / "telas" / "carregando.png")  # pelo Ps2Imagens
        _png_liso(dsc / "assets" / "telas" / "logo_gate.png", 64, 64, (220, 140, 40))
        # vai pelo PACOTE.BIN do disco, como objeto parado com os lotes da VU1 prontos (item 8: o LOTEPRONTO compara a tela)
        _objeto_ia_teste(dsc / "assets" / "ia" / "caixa_gate", lote_pronto=True)
        # a intro do disco: o clipe de teste do modelo vai como assets/video/intro.ogv (o ps1cli põe em VIDEO/INTRO.OGV)
        (dsc / "assets" / "video").mkdir(parents=True)
        shutil.copy(base / "teste" / "video_teste.ogv", dsc / "assets" / "video" / "intro.ogv")
        # a música do disco: o MIDI e o SoundFont de teste do modelo (tools/ps2_musica) vão pelo Ps2Musica do C#
        (dsc / "assets" / "musica").mkdir(parents=True)
        # com o FluidR3_GM baixado (tools/ps2_setup/soundfont.py), o projeto vai sem .sf2 e a engine usa o SoundFont livre
        # padrão (o piano dele toca as notas do MIDI de teste); sem ele, o SoundFont de teste
        fluid = (root / "tools" / "soundfonts" / "FluidR3_GM.sf2").exists()
        for f in ("musica_teste.mid",) if fluid else ("musica_teste.mid", "musica_teste.sf2"):
            shutil.copy(base / "teste" / f, dsc / "assets" / "musica" / f)
        # o personagem do disco: o GLB de teste com esqueleto (tools/ps2_personagem) vai pelo Ps2Personagem do C#
        (dsc / "assets" / "personagem").mkdir(parents=True)
        shutil.copy(base / "teste" / "personagem_teste.glb", dsc / "assets" / "personagem" / "heroi.glb")
        (dsc / "scripts").mkdir()
        (dsc / "scripts" / "jogo.lua").write_text('NOME = "disco"\n' + LUA_TESTE + LUA_CINE + LUA_MUSICA + LUA_MORPH, encoding="utf-8")  # pelo gerador do C#
        # as cenas cinematográficas do Studio (item 49h): o cinematicas.json vira a cinematica_tocar no fim do script; o
        # LUA_CINE toca a "gate" no quadro 205 (depois da tela do quadro 120 e do CINEJOGO) e loga o cinematica_fim
        (dsc / "cinematicas.json").write_text('[{"nome": "gate", "marcas": [{"t": 0, "tipo": "camera", "camera": [0, 3, -8, 0, 1, 0]}, '
                                              '{"t": 0, "tipo": "fala", "quem": "Guia", "texto": "Bem-vindo.", "segundos": 0.4}, '
                                              '{"t": 0.5, "tipo": "fim"}]}]', encoding="utf-8")
        # os spawns do Studio (item 41): o spawns.json vira a function spawns_sala no fim do script (um erro de Lua daria LUAJOGO FAIL)
        # os atores animados (item 49f): dois inimigos prontos do Studio pelo gerador do C# (o ATORTEST e o ATORJOGO no disco)
        (dsc / "atores.json").write_text('[{"nome": "cao", "fonte": "preset:Cão monstro"}, {"nome": "aranha", "fonte": "preset:Aranha gigante"}]',
                                         encoding="utf-8")
        (dsc / "spawns.json").write_text('[{"nome": "guardas", "sala": "patio", "tipo": "mob", "x": 15, "z": 15, "maximo": 2, "total": 3}, '
                                         '{"sala": "patio", "tipo": "chefe", "gatilho": "onda", "depois": "guardas", "renascer": "uma_vez"}]', encoding="utf-8")
        # a voz em fluxo (item 29c): 4 s de um tom em VAG (ADPCM de filtro 0) em disco/VOZ, lida pela thread em pedaços
        (dsc / "disco" / "VOZ").mkdir(parents=True, exist_ok=True)
        (dsc / "disco" / "VOZ" / "TESTE.VAG").write_bytes(_vag_teste(4 * 24000, 24000))
        # a 2ª faixa da música (item 49i): o compositor do Studio pelo ps1cli (o estilo do chefe, 4 compassos), a faixa
        # "tema_chefe" depois da musica_teste (a 1ª, a que toca ao ligar); o LUA_MUSICA troca para ela no quadro 125 e confere no 180
        # e uma faixa em áudio (item 42a): o som de teste do modelo (o lá 440 Hz) como assets/musica/zz_audio.ogg, que o
        # Ps2Musica converte para o Vorbis de 24000 Hz do musica_audio.c
        shutil.copy(base / "teste" / "som_teste.ogg", dsc / "assets" / "musica" / "zz_audio.ogg")
        comp = subprocess.run([str(cli), "ps2", "compor", "tema_chefe", str(dsc), "--estilo", "chefe", "--compassos", "4", "--semente", "3"],
                              capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=120) if cli is not None else None
        # 13/11/2026: sem o errors="replace", um byte fora do UTF-8 na saída (0xA2, um "ó" do console do Windows) quebrava a
        # leitura e o gate inteiro parava com "erro interno do verificador" depois de 47 min
        if cli is None:
            p3, l3 = ["disco: falta o ps1cli (compile o .NET: verify.py dotnet)"], []
        elif comp is None or comp.returncode != 0 or "[PS2 COMPOR OK]" not in comp.stdout:
            p3, l3 = [f"disco: o ps1cli ps2 compor falhou: {(comp.stdout + comp.stderr)[-300:] if comp else ''}"], []
        else:
            # DT-103, a recarga pela rede: uma cópia do projeto do disco com a textura da caixa em outras cores e o vu1.vsm com o
            # código 8 instruções adiante grava, pelo "ps1cli ps2 recarregar --textura --vu1", o build/tex0.bin e o build/vu1.bin;
            # os dois vão para o host: do Play! e a engine troca a textura e o microprograma (RECARGATEX e RECARGAVU) e volta os
            # originais; depois da rodada os arquivos saem do host:
            host_dir = _pasta_play() / "vfs" / "host"
            rec = tmp / "engines" / "ps2" / "recarga"
            shutil.copytree(dsc, rec, ignore=shutil.ignore_patterns("build"))
            _objeto_ia_teste(rec / "assets" / "ia" / "caixa_gate", ((200, 40, 40), (40, 200, 40)))
            vsm_antes = (rec / "src" / "vu1.vsm").read_bytes().replace(b"\r\n", b"\n")
            vsm = vsm_antes.replace(b"\t\t.align 4\nVU1Motor_Cor:", b"\t\t.align 4\n" + b"\t\tNOP\t\t\t\tNOP\n" * 8 + b"VU1Motor_Cor:", 1)
            (rec / "src" / "vu1.vsm").write_bytes(vsm)
            rr = run([str(cli), "ps2", "recarregar", str(rec), "--textura", "Caixa do gate", "--vu1"], cwd=rec, timeout=300)
            host_dir.mkdir(parents=True, exist_ok=True)
            p_rec = []
            if vsm == vsm_antes:
                p_rec = ["disco: não achei o começo da entrada VU1Motor_Cor no vu1.vsm para deslocar o código (DT-103)"]
            elif rr.returncode != 0 or not (rec / "build" / "tex0.bin").exists() or not (rec / "build" / "vu1.bin").exists():
                p_rec = ["disco: o ps1cli ps2 recarregar --textura --vu1 falhou"] + tail(rr.stdout + rr.stderr, 6)
            else:
                for f in ("tex0.bin", "vu1.bin"):
                    shutil.copy(rec / "build" / f, host_dir / f)
            # o boot pelo disco e as cargas (o pacote, o som) levam mais tempo: o dobro do prazo
            try:
                p3, l3, _ = _rodada("disco", dsc, env, make, play, run, tail, segundos * 2, ps1cli=cli)
            finally:
                for f in ("tex0.bin", "vu1.bin"):
                    (host_dir / f).unlink(missing_ok=True)
            p3 = p_rec + p3
            if l3 and not any(l.startswith('PS2ENGINE:LOTEPRONTO OK "Caixa do gate": 1 lote(s) prontos do PACOTE.BIN') and "formato menor LOTC" in l
                              for l in l3):
                p3.append("disco: esperava 'LOTEPRONTO OK' com a caixa do gate no formato menor LOTC (os lotes prontos do PACOTE.BIN, "
                          "item 8; o formato menor, HE2)")
            if l3 and not any(l.startswith("PS2ENGINE:RECARGATEX OK host:tex0.bin") for l in l3):
                p3.append("disco: esperava 'RECARGATEX OK host:tex0.bin' (a textura avulsa do ps1cli trocada na VRAM, DT-103)")
            if l3 and not any(l.startswith("PS2ENGINE:RECARGAVU OK") and "o host:vu1.bin" in l and "as entradas andaram 8 instrucoes" in l
                              and "SKINVU certo, MORPHVU certo, LUZTEST certo" in l for l in l3):
                p3.append("disco: esperava 'RECARGAVU OK' com o host:vu1.bin (as entradas 8 instrucoes adiante e o skin, o morph e a luz certos, DT-103)")
        # DT-110: o relevo extremo (3290 m numa rampa de 40 m): a câmera acima do chão, o SOMBRATEST no chão próprio do
        # teste e o TELATEST com a tela toda de terreno; nenhum autoteste pode falhar
        prelevo, lrelevo = [], []
        if cli is not None:
            relevo = tmp / "engines" / "ps2" / "relevo_extremo"
            shutil.copytree(base, relevo, ignore=shutil.ignore_patterns("build"))
            (relevo / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "RelevoExtremo", "modelo": "modelo3d", '
                                                    '"terrenoTamanho": 40, "terrenoAltura": 3290, "terrenoLado": 33}', encoding="utf-8")
            _relevo_extremo(relevo / "assets" / "terreno")
            # item 52c: o scripts/jogo.lua desta rodada é um script feito por nós (tools/verify/nos/jogo_relevo.nos.json),
            # gerado e conferido no Lua do PC pelo ps1cli; no jogo ele conta de 10 em 10 quadros e diz NOSTEST OK no quadro 40
            (relevo / "scripts").mkdir(exist_ok=True)
            (relevo / "scripts" / "jogo.nos.json").write_bytes((root / "tools" / "verify" / "nos" / "jogo_relevo.nos.json").read_bytes())
            nos = run([str(cli), "nos", "gerar", str(relevo / "scripts" / "jogo.nos.json")], cwd=root, timeout=120)
            g = nos if nos.returncode != 0 or _ja_rodou("relevo extremo (DT-110)") else run([str(cli), "ps2", "build", str(relevo)], cwd=relevo, timeout=1200)
            if nos.returncode != 0:
                prelevo = ["relevo extremo: ps1cli nos gerar falhou (o jogo.lua feito por nós)"] + tail(nos.stdout + nos.stderr, 8)
            elif g.returncode != 0:
                prelevo = [f"relevo extremo: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
            else:
                prelevo, lrelevo, _ = _rodada("relevo extremo (DT-110)", relevo, env, make, play, run, tail, segundos)
                for m in ("TERRENO OK", "TERRENOJOGO OK", "SOMBRATEST OK", "TELATEST OK", "LUAJOGO OK", "LUA NOSTEST OK script feito por nos: contagem=4"):
                    if lrelevo and not any(l.startswith("PS2ENGINE:" + m) for l in lrelevo):
                        prelevo.append(f"relevo extremo: esperava '{m}'")
                falhas = [l[10:].split(" ")[0] for l in lrelevo if " FAIL" in l and not l.startswith("PS2ENGINE:TESTE_")]
                if falhas:
                    prelevo.append(f"relevo extremo: autotestes com FAIL: {', '.join(falhas)}")
        # item 52c: a porta que recorta a parede: uma parede da Produção IA na sala1 (a sala2 é o destino); o ps1cli corta a
        # porta como o editor de cena (o modelo novo com as caixas sem o vão e a porta da sala) e o PORTAPASSA
        # (PORTA_TESTE=sim) anda pelo vão com o Jogador_Passo do jogo; 1,5 m ao lado a parede tem de segurar
        pporta, lporta = [], []
        if cli is not None:
            prj = tmp / "engines" / "ps2" / "porta_recortada"
            shutil.copytree(base, prj, ignore=shutil.ignore_patterns("build"))
            (prj / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "PortaRecortada", "modelo": "modelo3d"}', encoding="utf-8")
            _parede_teste(prj / "assets" / "ia" / "parede_gate")
            (prj / "cena.json").write_text('[{"nome": "sala1", "objetos": [{"modelo": "Parede do gate", "x": 0, "y": 0, "z": 6}]}, {"nome": "sala2"}]',
                                           encoding="utf-8")
            (prj / "scripts").mkdir(exist_ok=True)
            (prj / "scripts" / "jogo.lua").write_text('function iniciar() ps2.ir_para("sala1", 0, 0, 2) end\n', encoding="utf-8")
            c = run([str(cli), "ps2", "porta", "cortar", str(prj), "--sala", "sala1", "--objeto", "0", "--em", "0.5", "--para", "sala2"], cwd=root, timeout=120)
            g = c if c.returncode != 0 or _ja_rodou("porta recortada (52c)") else run([str(cli), "ps2", "build", str(prj)], cwd=prj, timeout=1200)
            if c.returncode != 0 or "[PS2 PORTA OK]" not in c.stdout:
                pporta = ["porta recortada: ps1cli ps2 porta cortar falhou"] + tail(c.stdout + c.stderr, 8)
            elif g.returncode != 0:
                pporta = [f"porta recortada: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
            else:
                pporta, lporta, _ = _rodada("porta recortada (52c)", prj, env, make, play, run, tail, segundos, make_args=("PORTA_TESTE=sim",))
                for m in ("SALATEST OK", "LUAJOGO OK", "PORTAPASSA OK"):
                    if lporta and not any(l.startswith("PS2ENGINE:" + m) for l in lporta):
                        pporta.append(f"porta recortada: esperava '{m}'")
        # item 53: o editor de personagem. O herói editado pelo ps1cli (o Humano pronto com o rosto subdividido, as cores
        # assadas numa textura com a paleta por faixas, cabelo, cavanhaque, espada na mão, bíceps e 2 expressões) é o
        # jogador, pelo disco (o bloco do pacote com as 4 paletas); dois atores no ELF: o mesmo herói como NPC (3 paletas) e
        # uma variação de NPC com outra forma (2 paletas). Os autotestes: PERSIA (o skin e os clipes), MORPHJOGO (as 2
        # expressões), ATORTEST, ATORJOGO e PALETAJOGO (o ator desenhado com a paleta 1), PALETATELA (a troca só pela CLUT
        # lida da tela) e o Lua (ps2.paleta e ps2.entidade_paleta). DT-180: o herói sai do editor com a mandíbula e o BOCAJOGO
        # faz o jogador falar (a mandíbula gira no Personagem_Animar); o BOCATEST diz que o jogador tem o osso
        ped, led = [], []
        if cli is not None:
            prj = tmp / "engines" / "ps2" / "editor53"
            shutil.copytree(base, prj, ignore=shutil.ignore_patterns("build"))
            (prj / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "Editor53", "modelo": "modelo3d"}', encoding="utf-8")
            heroi, npcs = tmp / "editor53_heroi", tmp / "editor53_npcs"
            passos = [["editor", "demo", str(heroi)],
                      # PA3 (28/11): a espada na espera pronta com as 2 mãos (o parado vira o parado_arma_pronta; a foto da
                      # rodada mostra a arma na mão)
                      ["editor", "ps2", str(heroi), str(prj), "--jogador", "--cores", "3", "--arma", "pronta", "--duas-maos"],
                      # PA2 (28/11): o "andar" do jogador feito à mão pela linha do tempo (as chaves por osso); o PERSIA
                      # confere o skin do quadro do meio dele contra a conta do C# (a mesma da prévia da aba 🎞 Animação)
                      ["ps2", "modelagem", "animar", str(prj / "assets" / "personagem" / "personagem.glb"), "andar", "--quadros", "31",
                       "--chave", "BraçoE@0=0,0,0", "--chave", "BraçoE@30=0,0,80", "--chave", "CoxaD@0=0,0,0", "--chave", "CoxaD@15=35,0,0",
                       "--chave", "CoxaD@30=0,0,0"],
                      ["editor", "ps2", str(heroi), str(prj), "--ator", "npc", "--cores", "2"],
                      ["editor", "variacoes", str(heroi), str(npcs), "--n", "1", "--semente", "5"],
                      ["editor", "ps2", str(npcs / "heroi_editado_1"), str(prj), "--ator", "guarda", "--cores", "1"]]
            editor_reaproveitado = _ja_rodou("editor de personagem (53)") and _ja_rodou("editor de personagem (53) pelo ps2gl")
            for passo in ([] if editor_reaproveitado else passos):
                r = run([str(cli), *passo], cwd=root, timeout=300)
                if r.returncode != 0 or ("[EDITOR OK]" if passo[0] == "editor" else "[PS2 ANIMAR OK]") not in r.stdout:
                    ped = [f"editor de personagem: ps1cli {' '.join(passo[:3])} falhou"] + tail(r.stdout + r.stderr, 8)
                    break
            if not ped:
                (prj / "scripts").mkdir(exist_ok=True)
                (prj / "scripts" / "jogo.lua").write_text(LUA_EDITOR, encoding="utf-8")
                ped, led, _ = _rodada("editor de personagem (53)", prj, env, make, play, run, tail, segundos * 2, ps1cli=cli)
                for m in ("PERSIA OK", "MORPHJOGO OK 2 alvos (boca aberta, sorriso)", "ATORTEST OK 2 ator(es) (npc, guarda)", "ATORJOGO OK o ator npc desenhado",
                          "PALETAJOGO OK o ator npc desenhado com a paleta 1 de 3", "PALETATELA OK o jogador: 4 paletas na VRAM", "CABELOTELA OK", "LUAJOGO OK",
                          "LUA EDITORLUA paletas=4 trocou=true fora=false ator=true npc2=true npc7=false base=true",
                          "BOCAJOGO OK o jogador falando: a mandibula", "DEDOSJOGO OK o fechar_mao contra o parado: 6 ossos girados"):
                    if led and not any(l.startswith("PS2ENGINE:" + m) for l in led):
                        ped.append(f"editor de personagem: esperava '{m}'")
                fed = [int(x) for l in led for x in re.findall(r"LUA FANTASMAED desenhos=(\d+)", l)]
                # F60: o membro do jogador importado (o skin): o teste da pose e o ps2.soltar_membro no jogo
                mtr = [int(x) for l in led for x in re.findall(r"LUA MEMBROED tris=(\d+)", l)]
                if led and (not any(l.startswith("PS2ENGINE:MEMBROPS2TEST OK") for l in led) or not mtr or mtr[0] < 1
                            or not any("LUA MEMBROED volta=0" in l for l in led)):
                    ped.append(f"editor de personagem: esperava o membro solto (F60): MEMBROPS2TEST OK e o ps2.soltar_membro {mtr[:1]}")
                if led and (not fed or fed[0] < 1):
                    ped.append(f"editor de personagem: esperava o boneco do fantasma desenhado (F62): desenhos {fed[:1]}")
                if led and not any(l.startswith("PS2ENGINE:BOCATEST OK") and "boca do jogador 1" in l and "jogador com a mandibula" in l for l in led):
                    ped.append("editor de personagem: esperava 'BOCATEST OK' com a boca do jogador e o jogador com a mandibula (DT-180)")
                # DT-234: o mesmo herói pelo ps2gl ("desenho": "ps2gl"): a troca da paleta do jogador refaz a textura pela
                # CLUT da variação (o PALETATELA do ps2gl lê da tela a base e a variação) e o ps2.paleta do Lua troca
                prj_gl = tmp / "engines" / "ps2" / "editor53gl"
                shutil.copytree(prj, prj_gl, ignore=shutil.ignore_patterns("build"))
                (prj_gl / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "Editor53gl", "modelo": "modelo3d", "desenho": "ps2gl"}',
                                                        encoding="utf-8")
                # o ps2gl (LGPL-2.1) não vai para a ISO: o ELF do "ps1cli ps2 build" (o personagem dentro dele) roda pelo host
                rb = None if _ja_rodou("editor de personagem (53) pelo ps2gl") else run([str(cli), "ps2", "build", str(prj_gl)], cwd=root, timeout=900)
                if rb is not None and (rb.returncode != 0 or not (prj_gl / "build" / "jogo.elf").exists()):
                    pgl, lgl = [f"editor de personagem pelo ps2gl: ps1cli ps2 build falhou ({rb.returncode})"] + tail(rb.stdout + rb.stderr, 8), []
                else:
                    pgl, lgl, _ = _rodada("editor de personagem (53) pelo ps2gl", prj_gl, env, make, play, run, tail, segundos * 2,
                                          elf=prj_gl / "build" / "jogo.elf")
                ped += pgl
                for m in ("PALETATELA OK o jogador pelo ps2gl: 4 paletas", "LUA EDITORLUA paletas=4 trocou=true fora=false", "GLATORTEX OK"):
                    if not any(l.startswith("PS2ENGINE:" + m) for l in lgl):
                        ped.append(f"editor de personagem pelo ps2gl: esperava '{m}'")
                led += [l.replace("PS2ENGINE:", "PS2ENGINE:(ps2gl) ", 1) for l in lgl if "PALETATELA" in l or "EDITORLUA" in l or "GLATORTEX" in l]
        # item 54d: o Filme 3D em tempo real. A tomada sintética do Studio (ps1cli filme3d exemplo: marcha, aceno, fala, a
        # câmera do ARCore dando a volta) no personagem pronto Humano, exportada em tempo real (a cena filme_exemplo do
        # cinematicas.json), pelo disco (o personagem com o clipe f3d_exemplo no pacote, VOZ/F3D_EXEMPLO.VAG). O FILMEJOGO
        # confere o clipe achado pelo nome, o quadro pelos VSyncs, a matriz do quadro do meio igual à do Studio e a câmera
        pf3, lf3 = [], []
        if cli is not None:
            prj = tmp / "engines" / "ps2" / "filme54"
            shutil.copytree(base, prj, ignore=shutil.ignore_patterns("build"))
            (prj / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "Filme54", "modelo": "modelo3d", "personagem": "Humano"}', encoding="utf-8")
            tomada = tmp / "filme54_exemplo.psmov3d"
            # 31/10 (DT-334): a tomada anda 1 m (a lente e os pontos na imagem: sem a distância digitada)
            for passo in ([] if _ja_rodou("filme 3D (54d)") else
                          [["filme3d", "exemplo", str(tomada), "--anda", "1.0"],
                           ["filme3d", "importar", str(prj), str(tomada)],
                           ["filme3d", "exportar", str(prj), "filme54_exemplo", "--modo", "jogo"]]):
                r = run([str(cli), *passo], cwd=root, timeout=300)
                if r.returncode != 0 or "[FILME3D OK]" not in r.stdout:
                    pf3 = [f"filme 3D: ps1cli {' '.join(passo[:2])} falhou"] + tail(r.stdout + r.stderr, 8)
                    break
            if not pf3:
                (prj / "scripts").mkdir(exist_ok=True)
                (prj / "scripts" / "jogo.lua").write_text('function iniciar() end\n', encoding="utf-8")
                pf3, lf3, _ = _rodada("filme 3D (54d)", prj, env, make, play, run, tail, segundos * 2, ps1cli=cli)
                for m in ("FILME3DTEST OK", "FILMEJOGO OK o filme filme54_exemplo: 120 quadros a 2 VSyncs, o clipe f3d_filme54_exemplo", "PERSIA OK"):
                    if lf3 and not any(l.startswith("PS2ENGINE:" + m) for l in lf3):
                        pf3.append(f"filme 3D: esperava '{m}'")
                anda = [int(x.group(1)) for l in lf3 if "FILMEJOGO OK" in l for x in [re.search(r"o corpo anda (-?\d+) cm", l)] if x]
                if lf3 and (not anda or not 85 <= anda[0] <= 115):
                    pf3.append(f"filme 3D: o ator devia andar ~100 cm no PS2 (DT-334) e andou {anda[0] if anda else '?'} cm")
        # MJ13 (24/11/2026, o usuário: "não é mais pra pôr o Farol nessa bagaça"): o Farol saiu do gate (ele compilava uma
        # cópia antiga da engine). O robô e a rota voltam com o projeto de teste do gate (MJ14); o percurso segue no Mesh Depth.
        pdemo, ldemo = _rodada_robo_mj14(tmp, base, cli, root, env, make, play, run, tail, segundos)
        # a engine 2D do PS2 (item 51e, engines/ps2/modelo2d): o jogo de exemplo (uma fase de cada gênero) pelo ps1cli,
        # os autotestes do núcleo 2D (os mesmos do PS1), o robô e a tela de cada fase, e a regra do FPS: o
        # teste/percurso2d.lua leva a câmera por cada fase da tabela PERCURSO do jogo.lua e cada ponto tem de ficar em 58
        # fps ou mais, sem quadro acima de 20 ms
        p2d, l2d = [], []
        m2d_src = root / "engines" / "ps2" / "modelo2d"
        if cli is not None and m2d_src.exists():
            j2d = tmp / "engines" / "ps2" / "jogo2d"
            shutil.copytree(m2d_src, j2d, ignore=shutil.ignore_patterns("build", "cache"))
            # DT-451: o vídeo da engine (engines/marca) e o .sln, que marca a raiz onde o MarcaEngine o procura; só para o
            # 2D (as rodadas do 3D seguem sem ele, como antes)
            shutil.copytree(root / "engines" / "marca", tmp / "engines" / "marca", dirs_exist_ok=True)
            shutil.copy2(root / "Ps1EngineStudio.sln", tmp / "Ps1EngineStudio.sln")
            (j2d / "ps2projeto.json").write_text(json.dumps({"nome": "Jogo2D", "modelo": "modelo2d", "tipo": "2D"}), encoding="utf-8")
            with open(j2d / "scripts" / "jogo.lua", "a", encoding="utf-8") as fl:
                fl.write("\n" + (m2d_src / "teste" / "percurso2d.lua").read_text(encoding="utf-8"))
            g = None if _ja_rodou("2D: Quatro Mundos (modelo2d)") else run([str(cli), "ps2", "build", str(j2d)], cwd=j2d, timeout=1200)
            if g is not None and g.returncode != 0:
                p2d = [f"2D: ps1cli ps2 build falhou ({g.returncode})"] + tail(g.stdout + g.stderr, 8)
            else:
                fases2d = [json.loads((j2d / "assets" / "mapas2d" / f"{f}.json").read_text(encoding="utf-8"))["nome"].upper()
                           for f in json.loads((j2d / "jogo2d.json").read_text(encoding="utf-8"))["fases"]]
                marcas2d = ["BOOT_OK modelo 2D", "INIT_GS_OK", "2DMAPA OK", "2DPLATAFORMA OK", "2DCIMA OK", "2DNAVINHA OK",
                            "2DLUTA OK", "2DPARALAXE OK", "2DANIM OK", "2DSAVE OK", "2DVRAM OK", "2DSOM OK", "2DCARTAO OK",
                            "LUATEST OK", "FPSTEST OK", "2DJOGO OK", "RESUMO OK", "LUAJOGO OK", "MARCA OK"]
                marcas2d += [f"{m} {f} OK" for f in fases2d for m in ("2DROBO", "2DTELA")]
                p2d, l2d, _ = _rodada("2D: Quatro Mundos (modelo2d)", j2d, env, make, play, run, tail, segundos,
                                      ate="PS2ENGINE:LUA PERCURSO FIM", espera_max=600, marcas=marcas2d)
                p2d += [x.replace("demo:", "2D:", 1) for x in _conferir_percurso(l2d)]
        elif m2d_src.exists():
            p2d = ["2D: falta o ps1cli (compile o .NET: verify.py dotnet)"]
        # (MJ13: a ISO do Farol pelo disco saiu junto; o boot pelo cdrom0: segue provado na rodada "disco" e na E6)
        pdisco_demo, ldisco_demo = [], []
        # o modo demonstração (M12): um jogo com o menu e "demonstracao": 5, pelo disco, com a fita disco/DEMO.BIN feita
        # aqui (Start, X no Começar, o jogo, para a frente). O título parado 5 s toca a fita; a fita leva ao jogo; no fim
        # dela o programa reinicia pelo cdrom0: com o argumento "titulo" e volta ao título sem a abertura e a intro
        pdemo_m, ldemo_m = [], []
        if cli is not None:
            dmo = tmp / "engines" / "ps2" / "demonstracao"
            shutil.copytree(base, dmo, ignore=shutil.ignore_patterns("build", "cache"))
            (dmo / "ps2projeto.json").write_text('{"plataforma": "PS2", "tipo": "3D", "nome": "TesteDemo", "modelo": "modelo3d", '
                                                 '"menu": true, "demonstracao": 5}', encoding="utf-8")
            (dmo / "disco").mkdir(exist_ok=True)
            (dmo / "disco" / "DEMO.BIN").write_bytes(_fita_demo([(60, 0), (5, 0x0008), (30, 0), (5, 0x4000), (300, 0), (120, 0x0010), (60, 0)]))
            pdemo_m, ldemo_m, _ = _rodada("demonstracao pelo disco", dmo, env, make, play, run, tail, segundos * 3, ps1cli=cli,
                                          ate="PS2ENGINE:DEMO voltou", espera_max=300,
                                          marcas=["BOOT_OK", "DEMOTEST OK", "FLUXO TITULO", "DEMO comecou no quadro", "FLUXO JOGO",
                                                  "DEMO acabou", "DEMO voltou ao titulo", "INTRO SKIP a volta ao titulo"])
            if ldemo_m:
                comecou = next((l for l in ldemo_m if l.startswith("PS2ENGINE:DEMO comecou no quadro")), "")
                if comecou and "a fita DEMO.BIN com 580 quadros" not in comecou:
                    pdemo_m.append(f"demonstracao pelo disco: a fita veio diferente: {comecou[10:]}")
                if not any(l.startswith("PS2ENGINE:DEMO acabou") and "(o fim da fita, no quadro 581 da fita)" in l for l in ldemo_m):
                    pdemo_m.append("demonstracao pelo disco: esperava o fim pela fita no quadro 581 dela")
                # o registro do 2º boot continua o fim do 1º (o começo dele fica de fora): o 2º boot pelo cdrom0: diz "de novo"
                if not any(l.startswith("PS2ENGINE:BOOT_OK modelo 3D, ps2sdk (cdrom0:") and "(de novo: a volta da demonstracao ao titulo)" in l for l in ldemo_m):
                    pdemo_m.append("demonstracao pelo disco: esperava o 2o boot pelo cdrom0: (o reinicio da volta ao titulo)")
        lua_ok = "LUA gate {} x=0.0 y=0.0 z=-4.0 chao=true botao_x=false"
        # 4ª rodada (opcional): o jogo da rodada 2 no PCSX2, com o cartão formatado e conferido pela engine
        p4, l4, px4, sem_pcsx2 = ([], [], None, "falta o ps1cli") if cli is None else _rodada_pcsx2(com, cli, run, tail, segundos * 3)
        # a tela de 16 bits no PCSX2 (DT-104): o zbuffer de 16 bits lido pelo leitor próprio do GS (o Play! não lê o formato
        # de Z e diz SKIP); o ELF é o da rodada "tela 16" do Play!
        p4b, l4b = [], []
        if cli is not None and not sem_pcsx2 and (com_16 / "build" / "jogo.elf").exists():
            p4b, l4b, _, _ = _rodada_pcsx2(com_16, cli, run, tail, segundos * 3)
            p4b = [p.replace("PCSX2:", "PCSX2 (tela 16):", 1) for p in p4b]
            for m in ("MIRATEST OK", "LEITORGS OK"):
                if l4b and not any(l.startswith("PS2ENGINE:" + m) for l in l4b):
                    p4b.append(f"PCSX2 (tela 16): esperava '{m}' (o zbuffer de 16 bits pelo leitor próprio, DT-104)")
        # o ícone animado do save no navegador da BIOS do console (DT-108): o PCSX2 só com a BIOS, os botões e as fotos da
        # tela pelo próprio PCSX2 (tools/verify/icone_bios.py)
        picone, licone = [], []
        if cli is not None and not sem_pcsx2:
            from icone_bios import capturar as _icone_capturar, conferir as _icone_conferir
            fotos_icone, sem_icone = _icone_capturar(cli, tmp / "icone_bios")
            if sem_icone:
                picone.append(f"ícone animado (DT-108): a rodada no navegador da BIOS não rodou: {sem_icone}")
            else:
                picone, licone = _icone_conferir(fotos_icone)
            # o ícone de um jogador de 4.500 triângulos (DT-128), uma cópia reduzida só para o ícone (27/11: o humano do
            # fixture, não de um projeto: o Farol fora dos testes)
            from icone_bios import capturar_personagem as _icone_pers, conferir_personagem as _icone_pers_conferir
            glb_jogador = root / "tests" / "Ps2Engine.Tests" / "dados" / "personagens" / "humano_4500.glb"
            fotos_jog, sem_jog = _icone_pers(cli, tmp / "icone_jogador", glb_jogador)
            if sem_jog:
                picone.append(f"ícone do jogador (DT-128): a rodada no navegador da BIOS não rodou: {sem_jog}")
            else:
                pj128, lj128 = _icone_pers_conferir(fotos_jog)
                picone += pj128
                licone += lj128
        # o TPC da VU1 na tela de crash (DT-101): o Play! não mapeia os registradores da VU1 na memória da VU0 (diz SKIP com
        # o motivo medido); no PCSX2 tem de dar OK (o TPC exato depois do bit E e o VI01 da VU1 lido pela VU0)
        if l4 and not any(l.startswith("PS2ENGINE:VU1TPC OK") for l in l4):
            p4.append("PCSX2: esperava 'VU1TPC OK' (o TPC da VU1 lido pela VU0, DT-101)")
        pj = _conferir_jogador("modelo3d", l1) if l1 else []
        # a rede de verdade (item 50c, opcional): só com a rede ligada no PCSX2 do usuário; sem ela, SKIP explicado
        prede, lrede, sem_rede = ([], [], sem_pcsx2 or "falta o ps1cli") if cli is None or sem_pcsx2 else _rodada_rede(base, tmp, env, make, cli, run, tail, segundos)
        # item 55 (o Mesh Depth): E5 e E6
        p55, d55 = _rodadas_item55(root, tmp, com, tmp / "engines" / "ps2" / "disco", cli, env, make, play, run, tail, segundos)
        import ps2_luta
        p55 += ps2_luta.conferir_lutador("com objetos da IA", l2)
        # HE3: as texturas por área na VRAM (duas salas no modo sala, a troca sem estourar a região)
        phe3, lhe3 = _rodada_salas_he3(tmp, base, cli, env, make, play, run, tail, segundos)
        p55 += phe3
        d55 += [l for l in lhe3 if l.startswith(("HE3:", "PS2ENGINE:PACOTESALA"))]
        problemas = p1 + p2 + p2e + p2g + p3 + pj + p4 + p216 + p480 + pmenu + phttps + pfg + pfr + prelevo + pporta + ped + pf3 + pdemo + p2d + pdisco_demo + pdemo_m + p4b + picone + prede + p55
        # o menu (item 25): a lógica em todas as rodadas; na rodada do menu, os estados na ordem, as opções gravadas, o jogo e
        # o script chamado (o save gravado e lido de volta)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:FLUXOTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'FLUXOTEST OK' (a lógica do menu)")
            if linhas and not any(l.startswith("PS2ENGINE:RESETTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RESETTEST OK' (o reset pelo controle, EF62)")
        # ED4b (04/12): a câmera livre liga, voa e volta ao lugar (os botões dela são do build de teste)
        if l1 and not any(l.startswith("PS2ENGINE:LIVRETEST OK") for l in l1):
            problemas.append("modelo3d: esperava 'LIVRETEST OK' (a câmera livre voa e volta ao lugar, ED4b)")
        # as salas (item 26b): a troca, a arena e o fade, em todas as rodadas; na rodada do menu, a sala do script
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:SALATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SALATEST OK' (as salas isoladas, as portas e o fade)")
        if lmenu:
            # (HE14) a linha da SALA conta os objetos postos depois do "e"; o resto dela vai conferido à parte
            if not any(l.startswith("PS2ENGINE:SALA inicio (o script carregou; 0 modelo(s) e ") and ", 0 KB de RAM e 0 KB de VRAM da sala, 1 porta(s); heap livre " in l
                       for l in lmenu):
                problemas.append("menu: esperava 'SALA inicio (o script carregou; 0 modelo(s) e N objeto(s), 0 KB de RAM e 0 KB de VRAM da sala, 1 porta(s)'")
            for m in ("LUA SALA entrou em inicio (atual inicio)",
                      "LUA SPAWNLUA inicio a=1 b=2 ruim=nil"):  # os spawns pelo Lua (item 41): a onda depois do 1º; o de máximo 99 recusado
                if not any(l.startswith("PS2ENGINE:" + m) for l in lmenu):
                    problemas.append(f"menu: esperava '{m}'")
        # o instancing e o alfa (item 28a/b): fora do ps2gl, lidos da tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            for t, o_que in (("RWINSTTEST", "as 9 cópias do cubo na tela"), ("RWALFATEST", "o transparente da textura sem pintar"),
                             ("SOMBRAPLANAR", "a sombra planar uma vez por pixel"), ("DECALTELA", "o decal lido da tela"),
                             ("LANTERNASOMBRA", "a sombra da lanterna (N21): a luz pontual e o facho"),
                             ("PAUSATELA", "a tela da pausa com o item girando"),
                             ("CREDITOSTELA", "os créditos lidos da tela")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # os diálogos (item 27c): a lógica em todas, a caixa lida da tela fora do ps2gl; no menu, o script abre uma fala
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:DIALOGOTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DIALOGOTEST OK' (os diálogos e as legendas)")
            if linhas and not any(l.startswith("PS2ENGINE:SIMDTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SIMDTEST OK' (a VU0 em macro e a MMI iguais às contas em C)")
            if linhas and not any(l.startswith("PS2ENGINE:VOZTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'VOZTEST OK' (a voz em fluxo pela thread)")
            if linhas and not any(l.startswith("PS2ENGINE:REVERBTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'REVERBTEST OK' (o reverb da SPU2 pelo ps2snd)")
            # o item 52b: o lip-sync, o som atrás da parede e o reverb pelo tamanho da sala
            for t, o_que in (("BOCATEST", "a boca no passo das amostras da voz e a mandíbula"), ("OCLUSAOSOM", "o som atrás da parede pelo raio"),
                             ("REVERBAUTO", "o reverb pelo tamanho da sala")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
            # a cópia abafada (DT-181): só onde o gate pôs o som de teste com a cópia (as rodadas "com objetos da IA")
            if linhas and nome not in ("modelo3d", "disco", "PCSX2") and not any(l.startswith("PS2ENGINE:ABAFADOSOM OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'ABAFADOSOM OK' (o som 3D atrás da parede toca a cópia abafada)")
            if linhas and not any(l.startswith("PS2ENGINE:CREDITOSTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CREDITOSTEST OK' (os créditos subindo)")
            if linhas and not any(l.startswith("PS2ENGINE:SOM3DTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SOM3DTEST OK' (o volume e o lado do som 3D)")
            if linhas and not any(l.startswith("PS2ENGINE:SOM3DJOGO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SOM3DJOGO OK' (o lado do som igual ao lado da tela)")
            if linhas and not any(l.startswith("PS2ENGINE:PAUSATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'PAUSATEST OK' (a lógica da pausa)")
            if linhas and not any(l.startswith("PS2ENGINE:DECALTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DECALTEST OK' (os decals: o quadrado na superfície e o anel)")
            if linhas and not any(l.startswith("PS2ENGINE:LANTERNATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LANTERNATEST OK' (a lanterna: a origem, a batida na parede e no chão, o cone)")
            if linhas and not any(l.startswith("PS2ENGINE:CLIMATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CLIMATEST OK' (o clima: a caixa da chuva, as poças, o relâmpago e o trovão)")
            if linhas and not any(l.startswith("PS2ENGINE:TELAFXTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'TELAFXTEST OK' (os efeitos de tela: o corte, o clarão, o grão e o tamanho no pacote)")
            for marca, oque in (("DIARIOTEST", "o diário de testes"), ("LANGTEST", "os idiomas"), ("SCARETEST", "os sustos"), ("CADERNOTEST", "o caderno"),
                                ("COMBATETEST", "o combate"), ("HUDTEST", "a barra de vida"), ("PILHATEST", "a pilha do EE"),
                                ("IMPACTOTEST", "os impactos"), ("FONEMASTEST", "a fala pelos fonemas"),
                                ("SAVEVERTEST", "a versão do save e o lugar bom")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{marca} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{marca} OK' ({oque}, 07/11)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:DIALOGOTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DIALOGOTELA OK' (a caixa do diálogo lida da tela)")
        # o som 3D tocado de verdade onde há sons da IA (o canal do audsrv)
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee")):
            if linhas and any(l.startswith("PS2ENGINE:SOM3DJOGO OK") and l.endswith("canal -1") for l in linhas):
                problemas.append(f"{nome}: o som 3D não tocou (canal -1)")
        # o reverb: o volume do efeito lido de volta exato no PCSX2 (o Play! devolve 0 nesse registrador)
        if l4 and not any(l.startswith("PS2ENGINE:REVERBTEST OK o salao a 50%: o volume do efeito 16383") for l in l4):
            problemas.append("PCSX2: esperava 'REVERBTEST OK' com o volume do efeito 16383 lido do registrador")
        # o personagem do jogador do PACOTE.BIN (item 31): no disco ele não está no ELF
        if l3 and not any(re.search(r"personagem do pacote: [1-9]", l) for l in l3 if l.startswith("PS2ENGINE:PACOTETEST OK")):
            problemas.append("disco: esperava o personagem do PACOTE.BIN no PACOTETEST (o tipo 3)")
        if l3 and not any(l.startswith("PS2ENGINE:VOZDISCO OK") for l in l3):
            problemas.append("disco: esperava 'VOZDISCO OK' (a voz do disco em fluxo igual ao arquivo inteiro)")
        if lmenu:
            for m in ("LUA CREDITOS comecaram ativos=true", "LUA CREDITOS fim ativos=false"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in lmenu):
                    problemas.append(f"menu: esperava '{m}' (os créditos do novo_jogo() sobem e acabam)")
        if lmenu:
            for m in ("PAUSA aberta no quadro", "PAUSA fechada no quadro"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in lmenu):
                    problemas.append(f"menu: esperava '{m}' (o Start do roteiro pausa e volta)")
        if lmenu and not any(l.startswith("PS2ENGINE:LUA DIALOGO 1 aberto=true") for l in lmenu):
            problemas.append("menu: o diálogo do novo_jogo() não abriu")
        # o campo de direções (item 19) e as entidades (item 27): a lógica em todas; no menu, o ataque do mob chega ao script
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            for t, o_que in (("CAMPOTEST", "o campo de direções pela passagem"), ("ENTIDADETEST", "o NPC, o mob e o chefe"),
                             ("VEICULOTEST", "o veículo do MV1: a parada, a curva e o motor pela conta da física"),
                             ("VEICULOBATIDA", "o veículo do MV1b: a batida pelo momento, capotar, de teto e desvirar"),
                             ("VEICULOENTRA", "o veículo do MV2: a porta, a saída, o controle (a ré, o volante) e a câmera atrás"),
                             ("TRANSITOTEST", "o trânsito do MV4: o IDM no equilíbrio, o vermelho e a curva sem salto"),
                             ("TRANSITOCRUZA", "o trânsito do MV4b: a vez no cruzamento, o desvio do obstáculo e o nascer e sumir"),
                             ("ENTIA", "a IA do MV6: o cone da visão, fugir, procurar e o caminho pelo A* até o som"),
                             ("TRANSITOORC", "a população do MV7: o orçamento por zona e hora, encher e esvaziar e o EE do passo"),
                             ("LUAMUNDO", "o Lua do MV9: o ps2.veiculo e o ps2.transito chamados por um trecho de Lua"),
                             ("AISENSETEST", "a parede tapa a visão e o som atrai"),
                             ("COMPANHEIROTEST", "o companheiro segue pela passagem, para perto e é sólido"),
                             ("ENTLONGETEST", "longe do jogador a entidade para e volta dentro do limite, com a folga (P28)"),
                             ("DEPURARTEST", "o menu de depuração: o combo, as salas, o invencível, o relato e a captura"),
                             ("CAPTURACADEIA", "uma cadeia de DMA montada, gravada no host: e lida de volta")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # M13: a captura do quadro 140 lida de volta pelo jogo, fora do ps2gl (o disco é a ISO final, sem o build de teste)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:CAPTURATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CAPTURATEST OK' (a cadeia do quadro 140 em host:quadro.bin, lida de volta)")
        # e o mesmo arquivo lido pelo tools/ps2debug/quadro.py: a cadeia inteira até o END, os vértices para a VU1 e o microprograma
        if l1 and _selecionada("modelo3d"):  # reaproveitada, a rodada não deixa o arquivo (a leitura do quadro.py foi da última vez)
            if cap1 is None:
                problemas.append("modelo3d: o host:quadro.bin da captura não apareceu")
            else:
                import importlib.util
                spec = importlib.util.spec_from_file_location("quadro_ps2", Path(__file__).resolve().parents[1] / "ps2debug" / "quadro.py")
                qmod = importlib.util.module_from_spec(spec)
                spec.loader.exec_module(qmod)
                arq_cap = tmp / "quadro_modelo3d.bin"
                arq_cap.write_bytes(cap1)
                try:
                    rc = qmod.relatorio(qmod.ler(arq_cap))
                    if rc["tags"] < 2 or rc["vertices_para_vu1"] <= 0 or not rc["mscal"] or rc["quadro"] != 140:
                        problemas.append(f"modelo3d: a captura lida pelo quadro.py veio vazia ({rc['tags']} tags, {rc['vertices_para_vu1']} vértices para a VU1, "
                                         f"MSCAL {rc['mscal']}, quadro {rc['quadro']})")
                except (ValueError, OSError) as e:
                    problemas.append(f"modelo3d: o quadro.py não leu a captura ({e})")
        if lmenu:
            for m in ("DEPURAR aberto no quadro 296", "DEPURARTELA OK", "DEPURAR fechado no quadro 306"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in lmenu):
                    problemas.append(f"menu: esperava '{m}' (o menu de depuração aberto pelo combo, na tela, e fechado pelo triângulo)")
        if lmenu and not any(l.startswith("PS2ENGINE:LUA ENT ataque da entidade 1 (estado atacar)") for l in lmenu):
            problemas.append("menu: o ataque do mob não chegou ao entidade_evento do script")
        # as câmeras (item 26c): a lógica em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:CAMERATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CAMERATEST OK' (as câmeras por zona e em trilho)")
        # item 52d: a mistura de animações e a câmera nova (o amortecimento e o tremor, o braço, o modo foto), em todas as
        # rodadas; na do menu, o roteiro entra no modo foto e o jogo volta igual
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            for t, o_que in (("MISTURATEST", "a mistura de animações e a inclinação"), ("ROSTOTEST", "o piscar e a expressão do rosto (N22)"), ("SUAVETEST", "o amortecimento, o olhar adiante e o tremor"),
                             ("BRACOTEST", "o braço da câmera que encosta na parede"), ("FOTOTEST", "o modo foto da pausa")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # DT-313: o clipe do jogador pelo nome (ps2.clipe) por cima do estado; precisa de um personagem com clipes (o boneco diz
        # SKIP), então vale em ao menos uma rodada
        if not any(l.startswith("PS2ENGINE:CLIPETEST OK") for ls in (l1, l2, l2e, l2g, l216, l480, l3, l4, lmenu) if ls for l in ls):
            problemas.append("nenhuma rodada com 'CLIPETEST OK' (o clipe do jogador pelo nome por cima do estado, DT-313)")
        # P28: a máscara por osso do clipe por cima (as pernas do clipe, o tronco do estado, diferença 0); precisa das 2
        # pernas reconhecidas, então vale em ao menos uma rodada e nenhuma pode dar FAIL
        todas = [l for ls in (l1, l2, l2e, l2g, l216, l480, l3, l4, lmenu) if ls for l in ls]
        if not any(l.startswith("PS2ENGINE:MASCARATEST OK") for l in todas):
            problemas.append("nenhuma rodada com 'MASCARATEST OK' (a máscara por osso do clipe por cima, P28)")
        problemas += [f"P28: {l[10:200]}" for l in todas if l.startswith("PS2ENGINE:MASCARATEST FAIL")][:2]
        # P28: o root motion (o personagem de teste do próprio autoteste: vale em todas as rodadas)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:RAIZTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RAIZTEST OK' (o root motion: a distância do clipe e o pé apoiado parado, P28)")
        if lmenu and not any(l.startswith("PS2ENGINE:FOTOJOGO OK") for l in lmenu):
            problemas.append("menu: esperava 'FOTOJOGO OK' (o modo foto no meio da pausa e o jogo igual ao voltar)")
        # as marcas do mundo (item 26): na memória e no cartão, em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if linhas and not any(l.startswith("PS2ENGINE:MARCASTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MARCASTEST OK' (as marcas do mundo no cartão)")
        if lmenu:
            estados = [l.split()[1] for l in lmenu if l.startswith("PS2ENGINE:FLUXO ")]
            if estados != ["TITULO", "MENU", "OPCOES", "MENU", "CARREGANDO", "JOGO"]:
                problemas.append(f"menu: os estados vieram {estados} (esperava TITULO, MENU, OPCOES, MENU, CARREGANDO, JOGO)")
            for m in ("FLUXOOPCOES OK gravadas no cartao (musica 90", "FLUXOJOGO OK", "LUA MENU novo_jogo salvar=true carregar=fase=3;vidas=2 musica=90"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in lmenu):
                    problemas.append(f"menu: esperava '{m}'")
            if not any(l.startswith("PS2ENGINE:FLUXOJOGO OK") and "o script chamado" in l for l in lmenu):
                problemas.append("menu: o novo_jogo() do script não foi chamado")
            # EF58: o autosave do entrar_sala gravado no cartão e lido de volta igual
            if not any(re.match(r"PS2ENGINE:LUA AUTOSAVE sala=(\S+) salvar=true carregar=auto;sala=\1\s*$", l) for l in lmenu):
                problemas.append("menu: esperava 'LUA AUTOSAVE sala=X salvar=true carregar=auto;sala=X' (o autosave na sala, EF58)")
        # o vídeo (8.2b/c): o modo em todas as rodadas e a tela larga (a escala horizontal do 16:9 = 0,75 do 4:3); na rodada
        # do 480p, o modo progressivo desde o começo, a imagem em 16:9 e os autotestes que leem a tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            for marca in ("VIDEOMODO OK", "TELALARGA OK"):
                if linhas and not any(l.startswith("PS2ENGINE:" + marca) for l in linhas):
                    problemas.append(f"{nome}: esperava '{marca}' (o vídeo: 480i/480p e a tela larga)")
        if l480:
            for m in ("VIDEOMODO OK 480p", "VU1TEST OK", "TELATEST OK", "TEXTOTEST OK", "TEX4TEST OK", "FAIXAVU OK", "PARTICULATELA OK", "SOMBRATELA OK"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in l480):
                    problemas.append(f"480p e 16:9: esperava '{m}'")
            if not any(l.startswith("PS2ENGINE:TELALARGA OK") and l.endswith("agora 16:9") for l in l480):
                problemas.append("480p e 16:9: a tela larga não ficou em 16:9 (LARGA=sim)")
        if l216:
            for m in ("INIT_GS_OK 640x448 16 bits com pontilhado, zbuffer 16 bits", "VU1TEST OK", "TEX4TEST OK", "TEXTEST OK 1 textura", "MODELTEST OK 2 objeto",
                      "TEXTOTEST OK", "SKINVU OK", "LUZTEST OK", "FAIXAVU OK", "MIPTELA OK"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in l216):
                    problemas.append(f"tela 16: esperava '{m}'")
            vram16 = next((l for l in l216 if l.startswith("PS2ENGINE:VRAMTEST OK")), "")
            if "(tela e zbuffer de 16 bits)" not in vram16:
                problemas.append(f"tela 16: o VRAMTEST não diz que a tela e o zbuffer são de 16 bits ({vram16!r})")
        # VU1 x EE: a cena da rodada 2 nas duas formas de desenhar; os pixels que mudam mais que 8 num canal (o
        # arredondamento da VU e do EE não é o mesmo) têm de ser poucos
        dif_vu = -1
        if px2 and px2e:
            dif_vu = sum(1 for i in range(0, len(px2), 3) if max(abs(px2[i + c] - px2e[i + c]) for c in range(3)) > 8)
            if dif_vu > L * A // 200:
                problemas.append(f"VU1 x EE: {dif_vu} pixels diferentes na mesma cena (o máximo é {L * A // 200}, 0,5%)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:VU1TEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'VU1TEST OK' (o desenho padrão é pela VU1)")
        # a textura de 4 bits (PSMT4): desenhada e lida de volta da VRAM em todas as rodadas fora do ps2gl; no disco, o
        # xadrez de 2 cores do objeto da IA vai em 4 bits (o "auto" do ps2projeto.json) e, na rodada 2, o C gerado aqui
        # fica em 8 bits
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:TEX4TEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'TEX4TEST OK' (a textura de 4 bits lida de volta com as cores certas)")
            # F24: os mipmaps (o K fixo escolhe o nível 0 ou o 1, lidos da tela)
            if linhas and not any(l.startswith("PS2ENGINE:MIPTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MIPTELA OK' (o xadrez no nível 0 e o roxo no nível 1 do mipmap)")
        if l2 and not any(l.startswith("PS2ENGINE:TEXTEST OK 1 textura(s) na VRAM, 0 de 4 bits e 1 de 8") for l in l2):
            problemas.append("com objetos da IA: esperava a textura de 8 bits ('TEXTEST OK 1 textura(s) na VRAM, 0 de 4 bits e 1 de 8')")
        # o doutor: o validador da cadeia de DMA acerta os 11 casos de teste em todas as rodadas e, fora do ps2gl, mede o
        # quadro sem nenhum erro nas cadeias de verdade (os erros dele dão "DOUTOR FAIL" e reprovam pela regra geral)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:DOUTORTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DOUTORTEST OK' (o validador da cadeia de DMA)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:DOUTORTEMPO OK") and l.endswith("; 0 erro(s) do validador") for l in linhas):
                problemas.append(f"{nome}: esperava 'DOUTORTEMPO OK ...; 0 erro(s) do validador'")
        # as imagens pelo IPU (7.6) em todas as rodadas; no disco, a tela de carregamento do projeto (assets/telas)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:IMAGEMTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'IMAGEMTEST OK' (as imagens decodificadas pelo IPU)")
        if l3 and not any(l.startswith("PS2ENGINE:TELACARREGANDO OK") for l in l3):
            problemas.append("disco: esperava 'TELACARREGANDO OK' (a assets/telas/carregando.png pelo IPU)")
        if l3 and not any(l.startswith("PS2ENGINE:ABERTURATEST OK 2 de 2 fases") for l in l3):
            problemas.append("disco: esperava 'ABERTURATEST OK 2 de 2 fases' (a abertura em fases do ps2projeto.json, lida da tela)")
        # a BIOS do console (rom0:ROMVER) no PCSX2, que roda a BIOS de um console de verdade (o Play! tem a dele: SKIP)
        if l4 and not any(l.startswith("PS2ENGINE:CONSOLE OK BIOS") for l in l4):
            problemas.append("PCSX2: esperava 'CONSOLE OK BIOS ...' (o rom0:ROMVER da BIOS do console)")
        # o save sem travar com o ícone 3D da BIOS (icon.sys + JOGO.ICN conferidos no cartão) em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:SAVEICONE OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SAVEICONE OK' (o save sem travar com o icon.sys e o JOGO.ICN)")
        # o ícone de apagar (item 40d): no disco o Studio gera o icone_ia.c, então o APAGAR.ICN vai junto e o icon.sys aponta para ele
        if l3 and not any(l.startswith("PS2ENGINE:SAVEICONE OK") and "ao apagar: APAGAR.ICN" in l for l in l3):
            problemas.append("disco: esperava 'SAVEICONE OK ... ao apagar: APAGAR.ICN' (o ícone de apagar no cartão e no icon.sys)")
        # a luz SH (3 luzes + ambiente) na VU1: a cor de saída das entradas com luz igual à conta do EE (Luz_Cores) nas
        # rodadas da VU1; nas outras, SKIP (o EE ilumina)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:LUZTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LUZTEST OK' (a luz SH da VU1 igual à conta do EE)")
            # P12: o Half-Lambert opcional pelas mesmas entradas (o laço HL), igual à conta do EE
            if linhas and not any(l.startswith("PS2ENGINE:LUZHLTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LUZHLTEST OK' (o Half-Lambert da VU1 igual à conta do EE, P12)")
        for linhas, nome in ((l2e, "desenho ee"), (l2g, "desenho ps2gl")):
            if linhas and not any(l.startswith("PS2ENGINE:LUZTEST SKIP") for l in linhas):
                problemas.append(f"{nome}: esperava 'LUZTEST SKIP' (fora da VU1, a luz é a conta do EE)")
            if linhas and not any(l.startswith("PS2ENGINE:LUZHLTEST SKIP") for l in linhas):
                problemas.append(f"{nome}: esperava 'LUZHLTEST SKIP' (fora da VU1, o Half-Lambert é a conta do EE)")
        # o bloom (5.1): fora do ps2gl, um quadrado branco com o bloom lido da tela (o claro vaza, o longe fica preto)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:BLOOMTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'BLOOMTEST OK' (o bloom lido da tela)")
            if linhas and not any(l.startswith("PS2ENGINE:GRADACAOTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'GRADACAOTELA OK' (I3: a gradação de cor lida da tela)")
            if linhas and not any(l.startswith("PS2ENGINE:ECOTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'ECOTELA OK' (G2: o eco de quadro, a mistura lida da tela)")
            if linhas and not any(l.startswith("PS2ENGINE:VINHETATELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'VINHETATELA OK' (DT-485: a vinheta gradual lida do centro à borda)")
            if linhas and not any(l.startswith("PS2ENGINE:NEBLINATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'NEBLINATEST OK' (a neblina pelo teste de Z lida da tela)")
        # o inspetor de VRAM (4.3): fora do ps2gl, a grade desenhada e lida da tela; a recarga do script pelo host: (no
        # Play!, que tem o host:, tem de dar OK; nas outras rodadas pode ser SKIP sem o host:, nunca FAIL)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:INSPETORVRAM OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'INSPETORVRAM OK' (a grade da VRAM lida da tela)")
        if l1 and not any(l.startswith("PS2ENGINE:RECARGATEST OK") for l in l1):
            problemas.append("modelo3d: esperava 'RECARGATEST OK' (o script recarregado pelo host: e o com erro recusado)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and any(l.startswith("PS2ENGINE:RECARGATEST FAIL") for l in linhas):
                problemas.append(f"{nome}: RECARGATEST FAIL")
        # a orwf (item 21): o clump e o mundo gravados e lidos no EE em todas as rodadas; o cubo do .dff desenhado fora do ps2gl
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:RWTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWTEST OK' (a orwf lendo o .dff e o .bsp no EE)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:RWTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWTELA OK' (o cubo do .dff desenhado e lido da tela)")
        # o recorte na VU1 (item 24): a saída igual à conta do EE e o chão que cruza o plano próximo igual na tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            for t, o_que in (("RECORTEVU", "o recorte na VU1 igual à conta do EE"), ("RECORTETELA", "o chão cortado na VU1 igual ao do EE na tela")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        if l216 and not any(l.startswith("PS2ENGINE:VU1TEST OK") and "RECORTE=vu1" in l for l in l216):
            problemas.append("tela 16: o jogo desta rodada tinha de usar o recorte na VU1 (RECORTE=vu1)")
        # a geometria nativa de PS2 (item 23): o cubo do librw lido igual ao comum, em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:RWNATIVO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWNATIVO OK' (o .dff nativo de PS2 do librw igual ao comum)")
            if linhas and not any(l.startswith("PS2ENGINE:RWTXDPS2 OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWTXDPS2 OK' (os .txd nativos de PS2 do librw lidos iguais, DT-106)")
        # as texturas do .txd (item 22): o xadrez no quadrado RenderWare, fora do ps2gl
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            for t, o_que in (("RWTXDTEST", "o .txd lido e a textura na VRAM"), ("RWTXDTELA", "o xadrez do .txd na tela")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # o UCAB (2.2): o pacote igual com cache e pelo espelho acelerado; na rodada da tela 16 o jogo usa o UCAB
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:UCABTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'UCABTEST OK' (o pacote pelo UCAB igual ao com cache)")
        if l216 and not any(l.startswith("PS2ENGINE:UCABTEST OK") and l.rstrip().endswith("usa o UCAB (UCAB=sim)") for l in l216):
            problemas.append("tela 16: o jogo desta rodada tinha de usar o UCAB (UCAB=sim)")
        # a mira (8.3): o Z do centro lido do zbuffer (o teste e no laço do jogo); fora do ps2gl e da tela de 16 bits
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            for t, o_que in (("MIRATEST", "o Z de 7,5 m lido do zbuffer"), ("MIRAJOGO", "o Z do centro lido no laço do jogo")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # o anel de texturas (Módulo 4 e 8.1): o teste das 3 texturas por 2 espaços na VU1; na rodada do anel forçado, a
        # textura do objeto subiu pelo anel e aparece com as cores exatas na tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:ANELTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'ANELTEST OK' (3 texturas por um anel de 2 espaços, lidas da tela)")
        if l480 and not any(l.startswith("PS2ENGINE:TEXTEST OK") and l.rstrip().endswith("1 pelo anel") for l in l480):
            problemas.append("480p e 16:9, anel forçado: esperava 'TEXTEST OK ...; 1 pelo anel'")
        if px480:
            for nome_cor, c in (("magenta", MAGENTA), ("ciano", CIANO)):
                n = sum(1 for i in range(0, len(px480), 3) if (px480[i], px480[i + 1], px480[i + 2]) == c)
                if n < 30:
                    problemas.append(f"anel forçado: a textura não apareceu: só {n} pixels {nome_cor} exatos na tela")
        # o reflexo (5.3): na VU1, o S,T do mapa de esfera igual à conta do EE e o desenho lido da tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            for t, o_que in (("REFLEXOVU", "o S,T do reflexo feito na VU1 igual à conta do EE"), ("REFLEXOTELA", "o reflexo desenhado e lido da tela"),
                             ("LUZMAPATEST", "F54: o 2º passe do lightmap (Cd * As) lido da tela"),
                             ("CASCASTEST", "F39: a casca do meio (o teste de alfa no ruído) lida da tela")):
                if linhas and not any(l.startswith(f"PS2ENGINE:{t} OK") for l in linhas):
                    problemas.append(f"{nome}: esperava '{t} OK' ({o_que})")
        # a água com ondas (8.4b): na VU1, os vértices feitos nela iguais à conta do EE; fora do ps2gl, lida da tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:AGUATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'AGUATEST OK' (a água feita na VU1 igual à conta do EE)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:AGUATELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'AGUATELA OK' (a água desenhada e lida da tela)")
            # P25: a água transparente não grava o Z (o que fica atrás e vem depois aparece através dela)
            if linhas and not any(l.startswith("PS2ENGINE:AGUAZ OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'AGUAZ OK' (a água transparente sem gravar o Z, lida da tela)")
            # RV32: a água com a foto (ps2.agua_foto): a textura de 8 bits com a paleta correndo com a correnteza
            if linhas and not any(l.startswith("PS2ENGINE:AGUAFOTOTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'AGUAFOTOTEST OK' (a água com a textura de um modelo, lida da tela)")
        # o IK dos pés e o olhar (8.5): o resolvedor em todas; na rodada do 480p (o Soldado pronto do Studio), as 2 pernas
        # reconhecidas e o IKJOGO (os tornozelos sobem até um chão de teste e a cabeça vira para o alvo)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:IKTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'IKTEST OK' (o IK de 2 ossos e o olhar)")
        if l480 and _ps1cli(root) is not None:
            if not any(l.startswith("PS2ENGINE:IKTEST OK") and "2 pernas reconhecidas" in l for l in l480):
                problemas.append("480p e 16:9: o Soldado não ficou com as 2 pernas reconhecidas")
            if not any(l.startswith("PS2ENGINE:IKJOGO OK") for l in l480):
                problemas.append("480p e 16:9: esperava 'IKJOGO OK' (o IK dos pés e o olhar com o Soldado)")
            # a pose ao vivo do celular (17/10): com o Soldado, o personagem segue a pose do arquivo no lugar do clipe
            if not any(l.startswith("PS2ENGINE:POSEVIVO OK") and "o personagem seguiu a pose" in l for l in l480):
                problemas.append("480p e 16:9: esperava 'POSEVIVO OK ... o personagem seguiu a pose' (a pose ao vivo no Soldado)")
        # o leitor da pose ao vivo nos builds de teste com o host: (o disco é o build final: SKIP)
        if l1 and not any(l.startswith("PS2ENGINE:POSEVIVO OK") for l in l1):
            problemas.append("modelo3d: esperava 'POSEVIVO OK' (o leitor do host:pose_ao_vivo.bin)")
        # o DualShock 2 (8.7b): a mistura da vibração e a pressão (CONTROLETEST) e a configuração do controle terminada
        # (CONTROLE: o modo, a pressão e os motores que o controle do emulador tem) em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            for marca in ("CONTROLETEST OK", "CONTROLE OK"):
                if linhas and not any(l.startswith("PS2ENGINE:" + marca) for l in linhas):
                    problemas.append(f"{nome}: esperava '{marca}' (o DualShock 2: pressão e vibração)")
        # a tela de crash (8.8): os tratadores instalados e a tela de uma exceção de mentira lida da tela (fora do ps2gl)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:CRASHTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CRASHTEST OK' (a tela de crash)")
        # P39: a espera de DMA do quadro com prazo (o canal preso de mentira desiste e diz o canal), em todos os desenhos
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:DMAESPERA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DMAESPERA OK' (a espera de DMA do quadro com prazo e o diagnóstico do canal)")
        # os testes de estresse do Doutor (7.9): na VU1, 150 mil triângulos e os números extremos; fora do ps2gl, 30 camadas
        # no GS; em todas, os pedidos ao IOP durante 60 quadros
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            for marca in ("ESTRESSEDMA OK", "ESTRESSEFLOAT OK"):
                if linhas and not any(l.startswith("PS2ENGINE:" + marca) for l in linhas):
                    problemas.append(f"{nome}: esperava '{marca}' (o estresse da VU1)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:ESTRESSEGS OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'ESTRESSEGS OK' (30 camadas de 256x256 no GS)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:ESTRESSESIF OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'ESTRESSESIF OK' (os pedidos ao IOP sem travar)")
        # o PACOTE.BIN v2: o LZ4 em todas as rodadas; no disco, a versão 2 com o diretório, o LZ4 e a textura de 128 arrumada
        # para o GS, desenhada e lida da tela (TEXGS); fora do disco não há pacote (TEXGS SKIP)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:LZ4TEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LZ4TEST OK' (o descompressor do PACOTE.BIN v2)")
        if l3:
            pac = next((l for l in l3 if l.startswith("PS2ENGINE:PACOTETEST OK")), "")
            m_pac = re.search(r"versao (\d+): (\d+) entradas em setores de 2048, (\d+) em LZ4 .*?(\d+) textura\(s\) arrumada\(s\) para o GS, (\d+) de (\d+) achadas", pac)
            if not m_pac or m_pac.group(1) != "2" or int(m_pac.group(3)) < 1 or m_pac.group(4) != "1" or m_pac.group(5) != m_pac.group(6):
                problemas.append(f"disco: esperava o PACOTE.BIN v2 com LZ4, a textura arrumada para o GS e tudo achado pelo nome ({pac!r})")
            if not any(l.startswith("PS2ENGINE:TEXGS OK") for l in l3):
                problemas.append("disco: esperava 'TEXGS OK' (a textura arrumada para o GS desenhada e lida da tela)")
        # a colisão por octree com o scratchpad: as consultas iguais à força bruta e o jogador igual bit a bit, em todas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:OCTREETEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'OCTREETEST OK' (a colisão pela octree igual à com todas as caixas)")
        # o LOD: a redução em todas as rodadas e, fora do ps2gl, o nível pela distância e a grade densa no nível 0 e no 2
        # lidas da tela parecidas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:LODTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LODTEST OK' (as versões reduzidas dos objetos)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:LODTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'LODTELA OK' (o nível pela distância e o nível 2 desenhado parecido)")
        # a sombra do jogador: a grade no chão (plano e sobre o cubo) e, lida da tela, o escuro certo (fora do ps2gl)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            for marca in ("SOMBRATEST OK", "SOMBRATELA OK"):
                if linhas and not any(l.startswith("PS2ENGINE:" + marca) for l in linhas):
                    problemas.append(f"{nome}: esperava '{marca}' (a sombra do jogador)")
        if l2g and not any(l.startswith("PS2ENGINE:SOMBRATELA SKIP") for l in l2g):
            problemas.append("desenho ps2gl: esperava 'SOMBRATELA SKIP'")
        # as partículas: a física em todas as rodadas; na VU1, a saída da entrada de partículas igual à conta do EE; fora do
        # ps2gl, uma partícula desenhada e lida da tela (a cor cheia no meio, a borda misturada, o lado de fora intacto)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:PARTICULATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'PARTICULATEST OK' (a física das partículas e, na VU1, a saída igual à do EE)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:PARTICULATEST OK") and "particulas na VU1" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'PARTICULATEST OK ... particulas na VU1 ...'")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:PARTICULATELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'PARTICULATELA OK' (uma partícula desenhada e lida da tela)")
        # os sprites 2D no mundo (item 45c): a conta em todas as rodadas; fora do ps2gl, um sprite lido da tela (a parede da
        # frente esconde, o meio tapa a de trás e segura a sonda pelo Z, a borda transparente sem cor e sem Z)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:SPRITETEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SPRITETEST OK' (os cantos, a animação e a projeção dos sprites 2D)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:SPRITETELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SPRITETELA OK' (um sprite com a borda transparente entre duas paredes, lido da tela)")
        if l2g and not any(l.startswith("PS2ENGINE:SPRITETELA SKIP") for l in l2g):
            problemas.append("desenho ps2gl: esperava 'SPRITETELA SKIP'")
        # a camada 2D (item 43g): a lógica em todas as rodadas; fora do ps2gl, o retângulo, a mistura, a barra e a imagem lidos da tela
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:CAMADA2DTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CAMADA2DTEST OK' (os limites e a ordem da camada 2D)")
            # 18/11: as contas do FPS por sala da versão de teste (relatorio.c), com a soma de 64 bits
            if linhas and not any(l.startswith("PS2ENGINE:RELATORIOTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RELATORIOTEST OK' (o FPS por sala do relatório da versão de teste)")
            # 19/11 (PRDS): a conta da telemetria (telemetria.c): os eventos de uma caminhada simulada
            if linhas and not any(l.startswith("PS2ENGINE:TELEMETRIATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'TELEMETRIATEST OK' (os eventos PRDS da telemetria)")
            # CP1 (03/12): os parâmetros do projeto lidos e trocados por sala (jogador.c)
            if linhas and not any(l.startswith("PS2ENGINE:PARAMTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'PARAMTEST OK' (os parâmetros do jogo por sala)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:CAMADA2DTELA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CAMADA2DTELA OK' (o HUD lido da tela)")
        if l2g and not any(l.startswith("PS2ENGINE:CAMADA2DTELA SKIP") for l in l2g):
            problemas.append("desenho ps2gl: esperava 'CAMADA2DTELA SKIP'")
        # a profundidade de campo pelo Z (item 43a): fora do ps2gl, as listras de perto nítidas e as de longe borradas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:DOFTESTE OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'DOFTESTE OK' (a profundidade de campo lida da tela)")
        if l2g and not any(l.startswith("PS2ENGINE:DOFTESTE SKIP") for l in l2g):
            problemas.append("desenho ps2gl: esperava 'DOFTESTE SKIP'")
        # o inventário padrão (item 40e): somar, tirar, o cheio e o INVENT.BIN gravado e lido no cartão, em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:INVTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'INVTEST OK' (o inventário na memória e no cartão)")
        # os spawns de entidades (item 41): ao entrar, perto, a onda, a recarga e o "uma vez" pela marca, em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:SPAWNTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SPAWNTEST OK' (os gatilhos, a recarga e o \"uma vez\" dos spawns)")
        # os autotestes do item 48f: o ciclo das salas (20 trocas com 20 entidades, sem crescer a RAM nem o heap) e o IK em
        # rampas e degraus, em todas as rodadas; o quadro do Lua (< 2 ms) e o GC onde o script roda; as 24 vozes do SPU2
        # onde o som toca; e as 9 áreas TESTE_<ÁREA> no resumo de todas, nenhuma FAIL
        areas48 = ("TESTE_DMA_QWORD_CACHE", "TESTE_VU1_MICROCODIGO", "TESTE_GS_VRAM_16_32", "TESTE_ARENA_MEMORIA", "TESTE_SPAWN_COLISAO_IK",
                   "TESTE_CARTAO_ICONE", "TESTE_SPU2_VOZES_REVERB", "TESTE_IPU_MPEG_FLUXO", "TESTE_LUA_GC_RECARGA", "TESTE_CENA_OBJETOS", "TESTE_ATORES_ANIMADOS", "TESTE_CINEMATICAS",
                   # as áreas da auditoria de 2026-10-16: todo autoteste em alguma área (o mapa docs/ps2/MAPA_DA_ENGINE_PS2.md)
                   "TESTE_DESENHO_E_EFEITOS", "TESTE_RENDERWARE", "TESTE_TEXTO_2D_E_MENU", "TESTE_ENTRADA_E_VIDEO", "TESTE_SISTEMA_E_DISCO",
                   "TESTE_MUNDO_DO_JOGO", "TESTE_ROBO_QA", "TESTE_MATEMATICA_GEOMETRIA_ALINHADA", "TESTE_FILME3D_TEMPO_REAL")  # o MUSICAFAIXA vai no TESTE_SPU2_VOZES_REVERB
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if not linhas:
                continue
            # os objetos posicionados (item 49a): onde o projeto tem objetos da IA, OK; no modelo3d sem objetos, SKIP
            if any(l.startswith("PS2ENGINE:MODELTEST OK") for l in linhas) and not any(l.startswith("PS2ENGINE:OBJETOTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'OBJETOTEST OK' (os objetos posicionados: copias, giro, escala, colisao e a textura compartilhada)")
            for m in ("SALACICLO OK", "IKRAMPA OK", "LUZASSADATEST OK", "LUZVIVATEST OK", "SONDATEST OK", "RAGDOLLTEST OK", "COMBINATEST OK", "ENIGMATEST OK","PAREDETEST OK", "NEBLINACORTE", "FPSTEST OK", "ROBOTEST OK", "OCLUSAOTEST", "FILMEMAT OK", "FILME3DTEST OK"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in linhas):
                    problemas.append(f"{nome}: esperava '{m}'")
            if any(l.startswith("PS2ENGINE:LUAJOGO OK") for l in linhas) and not any(l.startswith("PS2ENGINE:LUAQUADRO OK") for l in linhas):
                problemas.append(f"{nome}: o script rodou mas faltou 'LUAQUADRO OK' (o quadro do Lua em menos de 2 ms e o GC sem crescer)")
            if any(l.startswith("PS2ENGINE:SOMTEST OK") for l in linhas) and not any(l.startswith("PS2ENGINE:SPU2CHEIO OK") for l in linhas):
                problemas.append(f"{nome}: o som tocou mas faltou 'SPU2CHEIO OK' (as 24 vozes juntas e a RAM de som abaixo do reverb)")
            # as áreas saem no resumo (quadro 330); a rodada do PCSX2 para antes, no FRAME 300
            for a in areas48 if any(l.startswith("PS2ENGINE:RESUMO") for l in linhas) else ():
                r = next((l for l in linhas if l.startswith(f"PS2ENGINE:{a} ")), None)
                if r is None or not (r.startswith(f"PS2ENGINE:{a} PASS") or r.startswith(f"PS2ENGINE:{a} SKIP")):
                    problemas.append(f"{nome}: esperava '{a} PASS' (ou SKIP) no resumo (veio: {r})")
        # os atores animados (item 49f): no disco (o atores.json com o cão e a aranha), o vértice do Studio, os clipes e o
        # ator desenhado na frente do jogador; sem atores, SKIP
        if l3:
            for m in ("ATORTEST OK 2 ator(es) (cao, aranha)", "ATORJOGO OK o ator cao desenhado"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in l3):
                    problemas.append(f"disco: esperava '{m}' (os atores animados do atores.json)")
        # as cenas cinematográficas (item 49h): o CINEMATEST em todas as rodadas; o CINEJOGO (a câmera da cena no quadro e o
        # jogador parado) onde o script roda, nunca FAIL; no disco, a cena do cinematicas.json pelo Lua, do começo ao fim
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l480, "480p e 16:9"), (l3, "disco"), (l4, "PCSX2"), (lmenu, "menu")):
            if not linhas:
                continue
            if not any(l.startswith("PS2ENGINE:CINEMATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CINEMATEST OK' (as cenas cinematográficas)")
            if not any(l.startswith("PS2ENGINE:MUSICAFAIXA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MUSICAFAIXA OK' (as faixas da música: a troca com fade, o volume da cena, o parar)")
            # os sons de ambiente (item 49j): o AMBTEST em todas; o AMBJOGO (a zona no fluxo de verdade) nunca FAIL
            if not any(l.startswith("PS2ENGINE:MUSICAUDIO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MUSICAUDIO OK' (a faixa de música em áudio: o Vorbis, o tom, o laço e o fim)")
            if not any(l.startswith("PS2ENGINE:FITATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'FITATEST OK' (a fita: gravada, lida de volta e repetida igual)")
            if not any(l.startswith("PS2ENGINE:AMBTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'AMBTEST OK' (os sons de ambiente: a zona, a borda, o ponto, o reverb, o limpar)")
            if any(l.startswith("PS2ENGINE:AMBJOGO FAIL") for l in linhas):
                problemas.append(f"{nome}: " + next(l for l in linhas if l.startswith("PS2ENGINE:AMBJOGO FAIL")))
            if any(l.startswith("PS2ENGINE:CINEJOGO FAIL") for l in linhas):
                problemas.append(f"{nome}: " + next(l for l in linhas if l.startswith("PS2ENGINE:CINEJOGO FAIL")))
        if l2 and not any(l.startswith("PS2ENGINE:AMBJOGO OK") for l in l2):
            problemas.append("com objetos da IA: esperava 'AMBJOGO OK' (o som de ambiente no fluxo da música)")
        for linhas, nome in ((l2, "com objetos da IA"), (l3, "disco")):
            if linhas and not any(l.startswith("PS2ENGINE:CINEJOGO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CINEJOGO OK' (a cena no jogo: a câmera dela e o jogador parado)")
        if l3:
            for m in ("LUA CINELUA tocou 3", "LUA CINELUA fim gate tocando=false", "LUA MUSICALUA trocou true", "LUA MUSICALUA atual=tema_chefe faixas=3", "LUA MUSICALUA audio atual=zz_audio"):
                if not any(l.startswith("PS2ENGINE:" + m) for l in l3):
                    problemas.append(f"disco: esperava '{m}' (a cena do cinematicas.json pelo Lua)")
        # o morph (DT-102): os 2 alvos do GLB de teste no jogo pelo pacote; o "esticar" (0,5 m para cima no espaço de ligação)
        # sobe o vértice de cima 0,5 x 0,85 = 0,425 m pelo skin (a escala para 1,70 m); e a API do Lua
        if l3:
            mj = next((l for l in l3 if l.startswith("PS2ENGINE:MORPHJOGO OK 2 alvos (esticar, alargar)")), None)
            mm = re.search(r"andou \((-?[\d.]+), (-?[\d.]+), (-?[\d.]+)\)", mj or "")
            if not mm or abs(float(mm.group(2)) - 0.425) > 0.003 or abs(float(mm.group(1))) > 0.003 or abs(float(mm.group(3))) > 0.003:
                problemas.append(f"disco: esperava 'MORPHJOGO OK 2 alvos (esticar, alargar)' com o vertice subindo 0,425 m (DT-102): {mj}")
            if not any(l.startswith("PS2ENGINE:LUA MORPHLUA morphs=esticar,alargar esticar=true nada=false n2=true n9=false pesos=2") for l in l3):
                problemas.append("disco: esperava 'LUA MORPHLUA morphs=esticar,alargar esticar=true nada=false n2=true n9=false pesos=2' (ps2.morph e ps2.morph_pesos, DT-102 e item 52b)")
        # a recarga de textura também no anel (item 52): na rodada do anel forçado todas as texturas sobem por ele
        if l480 and not any(l.startswith("PS2ENGINE:RECARGATEX OK") and "pelo anel" in l for l in l480):
            problemas.append("480p e 16:9: esperava 'RECARGATEX OK ... pelo anel' (a textura trocada no anel sem corromper, item 52)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA")):
            if linhas and not any(l.startswith("PS2ENGINE:ATORTEST SKIP") for l in linhas):
                problemas.append(f"{nome}: esperava 'ATORTEST SKIP' (o projeto sem atores)")
        # o mapa da memória (item 43e): o fim do programa, o que sobra e o maior bloco do malloc, em todas as rodadas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:MEMMAPA OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MEMMAPA OK' (o fim do programa na RAM e o heap que sobra)")
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16")):
            if linhas and not any("LUA gate4 objetos avisos=9 # Componentes de terceiros" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate4 objetos avisos=9' do Lua (os avisos de terceiros dos créditos)")
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16")):
            # RM2: sem HTTPS=sim, o ps2.https_pedir devolve nil e o porquê (a rodada https confere o caminho com o HTTPS)
            if linhas and not any("LUA gate5 objetos https_pedir=nil o jogo foi compilado sem HTTPS" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate5 objetos https_pedir=nil o jogo foi compilado sem HTTPS' do Lua (RM2)")
            if linhas and not any("LUA gate7 objetos ws_abrir=nil o jogo foi compilado sem HTTPS" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate7 objetos ws_abrir=nil o jogo foi compilado sem HTTPS' do Lua (RM3)")
            if linhas and not any("LUA gate9 objetos enet_conectar=false estado=sem suporte o jogo foi compilado sem a rede" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate9 objetos enet_conectar=false estado=sem suporte o jogo foi compilado sem a rede' do Lua (RM4)")
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16")):
            if linhas and not any("LUA gate3 objetos ret=true barra=true img=false" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate3 objetos ret=true barra=true img=false' do Lua (a camada 2D)")
        # o Lua dos sprites e do som pelo nome (ps2.sprite e ps2.som_id): nas rodadas com os objetos e o som de teste
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16")):
            if linhas and not any("LUA gate2 objetos sprite=nil som=0" in l for l in linhas):
                problemas.append(f"{nome}: esperava 'gate2 objetos sprite=nil som=0' do Lua (ps2.sprite de um atlas que não existe e ps2.som_id do som de teste)")
        # as faixas de triângulos (TRISTRIP): a montagem conferida em todas as rodadas; na VU1, a mesma grade como faixa e
        # como lista lida da tela com os pixels iguais; no disco, o terreno de teste (uma grade) vai em faixas
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:FAIXATEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'FAIXATEST OK' (a faixa de triângulos com os mesmos triângulos da lista)")
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l216, "tela 16"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:FAIXAVU OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'FAIXAVU OK' (a faixa e a lista desenhadas pela VU1 com os pixels iguais)")
        for linhas, nome in ((l2e, "desenho ee"), (l2g, "desenho ps2gl")):
            if linhas and not any(l.startswith("PS2ENGINE:FAIXAVU SKIP") for l in linhas):
                problemas.append(f"{nome}: esperava 'FAIXAVU SKIP'")
        if l3:
            fx = next((l for l in l3 if l.startswith("PS2ENGINE:FAIXATEST OK")), "")
            m_fx = re.search(r"(\d+) vertices soltos viraram faixa de (\d+)", fx)
            if not m_fx or int(m_fx.group(1)) == 0 or int(m_fx.group(2)) >= int(m_fx.group(1)):
                problemas.append(f"disco: o terreno de teste não foi em faixas de triângulos ({fx!r})")
        # o skin pela VU1 (o personagem com esqueleto, até 30 ossos): o autoteste nas rodadas da VU1 e, no disco (o GLB
        # de teste com esqueleto), o personagem tem de ter ido pela VU1 no jogo
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:SKINVU OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'SKINVU OK' (o skin de 2 ossos na VU1 igual à conta do EE)")
            # P32: o save em duas cópias (só nas rodadas da engine: a cópia do Mesh Depth recebe a correção no P07)
            if linhas and not any(l.startswith("PS2ENGINE:CARTAOABTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'CARTAOABTEST OK' (a cópia interrompida volta à anterior)")
            # P09: nenhum lote passa do meio buffer da VU1, qualquer que seja o prefixo GIF
            if linhas and not any(l.startswith("PS2ENGINE:VU1PREFIXO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'VU1PREFIXO OK' (o prefixo GIF de cada lote dentro do meio buffer da VU1)")
            # P26: a arena linear do orwf e o buffer único das texturas (onde os testes do RenderWare rodam)
            if linhas and any(l.startswith("PS2ENGINE:RWNATIVO") for l in linhas) and not any(l.startswith("PS2ENGINE:RWCICLO OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWCICLO OK' (50 cargas do RenderWare sem o heap crescer)")
            # P39: a árvore de setores por laço com pilha fixa (200 níveis recusados sem estourar a pilha)
            if linhas and any(l.startswith("PS2ENGINE:RWNATIVO") for l in linhas) and not any(l.startswith("PS2ENGINE:RWSETOR OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'RWSETOR OK' (a árvore de setores do RenderWare sem recursão)")
        if l3 and not any(l.startswith("PS2ENGINE:VU1TEST OK") and "skin pela VU1" in l for l in l3):
            problemas.append("disco: o personagem importado não foi pela VU1 (esperava '... o personagem com o skin pela VU1')")
        # o MPEG no IPU: em todas as rodadas que não são do ps2gl; a intro em MPEG nas rodadas da cena com objetos
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:MPEGTEST OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MPEGTEST OK' (o vídeo MPEG-2 no IPU)")
            if linhas and not any(l.startswith("PS2ENGINE:MPEGGRANDE OK") for l in linhas):
                problemas.append(f"{nome}: esperava 'MPEGGRANDE OK' (o MPEG de 640x448, mais de 1023 macroblocos)")
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:INTRO OK 24 quadros mostrados do video de abertura (MPEG no IPU)") for l in linhas):
                problemas.append(f"{nome}: esperava a intro em MPEG ('INTRO OK 24 quadros ... (MPEG no IPU)')")
        # a cena dos autotestes é a de quem não apertou nada: um botão no quadro 0..120 (o teclado do PC com a janela do
        # emulador em foco) muda a câmera e a comparação das telas; o jogo diz quais botões viu
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l3, "disco"), (l4, "PCSX2")):
            for l in linhas:
                if l.startswith("PS2ENGINE:ENTRADA") and not l.startswith("PS2ENGINE:ENTRADA botoes 0x0000"):
                    problemas.append(f"{nome}: o jogo viu botões apertados durante o teste ({l[18:]}): rode de novo sem usar o teclado com a janela do emulador em foco")
        # o RESUMO na tela (quadro 330): todos os autotestes contados, sem nenhum FAIL (com o host:, o registro fica no PC)
        for linhas, nome in ((l1, "modelo3d"), (l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l3, "disco")):
            r = next((l for l in linhas if l.startswith("PS2ENGINE:RESUMO OK")), None)
            if linhas and (r is None or " 0 falhas" not in r or "registro ficou no PC" not in r):
                problemas.append(f"{nome}: esperava 'RESUMO OK ... 0 falhas ...; o registro ficou no PC' (veio: {r})")
        # o som das intros: o .ogg que acompanha o MPEG (rodadas 2, ee e PCSX2) e o Vorbis dentro do .ogv (ps2gl e disco)
        for linhas, nome in ((l2, "com objetos da IA"), (l2e, "desenho ee"), (l2g, "desenho ps2gl"), (l3, "disco"), (l4, "PCSX2")):
            if linhas and not any(l.startswith("PS2ENGINE:INTRO OK") and ", com som (" in l for l in linhas):
                problemas.append(f"{nome}: esperava a intro com som ('INTRO OK ..., com som (N amostras)')")
        if l2e and not any(l.startswith("PS2ENGINE:VU1TEST SKIP") for l in l2e):
            problemas.append("com objetos da IA, desenho ee: esperava 'VU1TEST SKIP'")
        # o ps2gl: os mesmos autotestes (o texto e a textura com as cores exatas) e a tela parecida com a da VU1 (o
        # ps2gl arredonda as bordas de outro jeito: até 5% dos pixels podem mudar mais que 8 num canal)
        dif_gl = -1
        for m in ("VU1TEST OK", "MODELTEST OK 2 objeto", "TEXTEST OK 1 textura", "SOMTEST OK", "LUAJOGO OK", lua_ok.format("objetos"),
                  "MPEGTEST OK MPEG-2 no IPU + ps2gl", "MPEGGRANDE OK", "INTRO OK 30 quadros mostrados do video de abertura (Theora no EE)"):
            if l2g and not any(l.startswith("PS2ENGINE:" + m) for l in l2g):
                problemas.append(f"com objetos da IA, desenho ps2gl: esperava '{m}'")
        if l2g and not any("pelo ps2gl" in l for l in l2g):
            problemas.append("com objetos da IA, desenho ps2gl: o VU1TEST não diz que desenhou pelo ps2gl")
        if px2g:
            for nome_cor, c in (("magenta", MAGENTA), ("ciano", CIANO)):
                n = sum(1 for i in range(0, len(px2g), 3) if (px2g[i], px2g[i + 1], px2g[i + 2]) == c)
                if n < 30:
                    problemas.append(f"ps2gl: a textura não apareceu: só {n} pixels {nome_cor} exatos na tela")
            if px2:
                dif_gl = sum(1 for i in range(0, len(px2), 3) if max(abs(px2[i + c] - px2g[i + c]) for c in range(3)) > 8)
                if dif_gl > L * A // 20:
                    problemas.append(f"ps2gl x VU1: {dif_gl} pixels diferentes na mesma cena (o máximo é {L * A // 20}, 5%)")
        if l4:
            for m in ("IOPPATCH OK", "USBTEST OK pilha USB pronta; teclado aberto; 1 mouse(s)", "MODELTEST OK 2 objeto", "TEXTEST OK 1 textura", "SOMTEST OK", "CARTAOPC OK", "LUAJOGO OK", lua_ok.format("objetos")):
                if not any(l.startswith("PS2ENGINE:" + m) for l in l4):
                    problemas.append(f"PCSX2: esperava '{m}'")
            pj4 = _conferir_jogador("PCSX2", l4)
            problemas += pj4
        if px4:
            for nome_cor, c in (("magenta", MAGENTA), ("ciano", CIANO)):
                n = sum(1 for i in range(0, len(px4), 3) if (px4[i], px4[i + 1], px4[i + 2]) == c)
                if n < 30:
                    problemas.append(f"PCSX2: a textura não apareceu: só {n} pixels {nome_cor} exatos na tela")
        for linhas, nome, marcas in ((l1, "modelo3d", ("MODELTEST SKIP", "TEXTEST SKIP", "SOMTEST SKIP", "DISCOTEST SKIP", "PACOTETEST SKIP", "LUAJOGO SKIP", "INTRO SKIP", "PERSIA SKIP", "TERRENO SKIP")),
                                     (l2, "com objetos da IA", ("MODELTEST OK 2 objeto", "TEXTEST OK 1 textura", "SOMLOAD OK 2 som", "SOMTEST OK",
                                                                "DISCOTEST SKIP", "PACOTETEST SKIP", "LUAJOGO OK", lua_ok.format("objetos"))),
                                     (l3, "disco", ("BOOT_OK modelo 3D, ps2sdk (cdrom0:", "DISCOTEST OK", "PACOTETEST OK 1 objeto(s) e 1 som(ns)",
                                                    "MODELTEST OK 1 objeto", "TEXTEST OK 1 textura(s) na VRAM, 1 de 4 bits", "SOMTEST OK", "LUAJOGO OK", lua_ok.format("disco"),
                                                    "INTRO OK 30 quadros", "MUSICA OK 6 eventos" if fluid else "MUSICA OK 6 eventos, 1 zonas",
                                                    "PERSIA OK 36 vertices, 2 ossos, 3 clipes (com textura)",
                                                    "TERRENO OK grade de 33x33 (32.0 m), 2048 triangulos em 16 setores; altura de 0.00 m no centro",
                                                    "TERRENOJOGO OK o jogador em pe no terreno"))):
            for m in marcas:
                if linhas and not any(l.startswith("PS2ENGINE:" + m) for l in linhas):
                    problemas.append(f"{nome}: esperava '{m}'")
        mudou = mais_vermelhos = 0
        if px1 and px2:
            # as pirâmides ficam na fila dos objetos (z = 2,5 m): conta os pixels diferentes na tela inteira
            for y in range(0, A):
                for x in range(0, L, 2):
                    i = (y * L + x) * 3
                    if px1[i:i + 3] != px2[i:i + 3]:
                        mudou += 1
            if mudou < 200:
                problemas.append(f"as pirâmides de teste não apareceram na tela (só {mudou} pixels mudaram)")
            cores = {}
            for i in range(0, len(px2), 3):
                c = (px2[i], px2[i + 1], px2[i + 2])
                if c in (MAGENTA, CIANO):
                    cores[c] = cores.get(c, 0) + 1
            # a pirâmide colorida: a face vermelha (1, 0,1, 0,1 com o degradê do Gouraud; sem textura, a cor do vértice vai
            # direto para o pixel, 1,0 = 128) acende pixels avermelhados que a rodada sem objetos não tem
            def vermelhos(px: bytes) -> int:
                return sum(1 for i in range(0, len(px), 3) if px[i] > 80 and px[i + 1] * 4 < px[i] and px[i + 2] * 4 < px[i])
            mais_vermelhos = vermelhos(px2) - vermelhos(px1)
            if mais_vermelhos < 100:
                problemas.append(f"a pirâmide colorida não apareceu: só {mais_vermelhos} pixels vermelhos a mais que sem objetos")
            for nome_cor, c in (("magenta", MAGENTA), ("ciano", CIANO)):
                if cores.get(c, 0) < 30:
                    problemas.append(f"a textura não apareceu: só {cores.get(c, 0)} pixels {nome_cor} {c} exatos na tela")
        detalhes = [f"modelo3d: {l}" for l in l1 if "TEST" in l or "BOOT" in l or "INIT" in l]
        detalhes += [f"com objetos: {l}" for l in l2 if any(k in l for k in ("MODELTEST", "TEXTEST", "TELATEST", "DRAWTEST", "SOMLOAD", "SOMTEST", "LUA"))]
        detalhes += [f"com objetos: {l}" for l in l2 if l.startswith("memória por módulo")]  # HE13
        detalhes += REPETIDAS
        detalhes += REAPROVEITADAS
        detalhes += d55
        detalhes += AVISOS_ROBO
        detalhes += [f"demo: {l}" for l in ldemo if any(k in l for k in ("PERCURSO FIM", "PERCURSO_REMOTOS", "PERCURSO_CARGA", "ROBO FIM", "OCLUSAO sala=", "OCLUSAOTEST", "ROBOTEST", "ATORIK", "FALARODADISCO", "LOBBYMUSICA", "OCLUSAOTERRENO"))]
        detalhes += [f"2D: {l}" for l in l2d if any(k in l for k in ("PERCURSO FIM", "2DROBO", "2DTELA", "2DJOGO", "2DCARTAO", "RESUMO", "MARCA "))]
        # item 52c: o script feito por nós (a rodada do relevo) e a porta recortada (a rodada dela)
        detalhes += [f"relevo extremo: {l}" for l in lrelevo if "NOSTEST" in l or "LUAJOGO" in l]
        detalhes += [f"porta recortada: {l}" for l in lporta if any(k in l for k in ("PORTAPASSA", "SALATEST", "LUAJOGO"))]
        # item 53: o editor de personagem (o herói editado no disco e os atores com as paletas por faixa)
        detalhes += [f"filme 3D (54d): {l}" for l in lf3 if any(k in l for k in ("FILME3DTEST", "FILMEJOGO", "PERSIA"))]
        detalhes += [f"editor de personagem: {l}" for l in led if any(k in l for k in ("PERSIA", "MORPHJOGO", "ATORTEST", "ATORJOGO", "PALETA", "EDITORLUA", "BOCA", "DEDOS", "CABELO"))]
        detalhes += [f"disco: {l}" for l in l3 if any(k in l for k in ("BOOT", "DISCOTEST", "PACOTETEST", "MODELTEST", "SOMTEST", "LUAJOGO", "INTRO", "MUSICA", "PERSIA"))]
        detalhes += [f"{n}: {l}" for n, ls in (("modelo3d", l1), ("PCSX2", l4)) for l in ls if "MUSICATEST" in l]
        detalhes += [f"{n}: {l}" for n, ls in (("modelo3d", l1), ("PCSX2", l4)) for l in ls if "VIDEOTEST" in l or "VIDEOSOM" in l or "MPEGTEST" in l or "MPEGGRANDE" in l]
        detalhes += [f"{n}: {l}" for n, ls in (("com objetos", l2), ("ps2gl", l2g), ("PCSX2", l4)) for l in ls if "INTRO" in l]
        if l1 and not pj:
            detalhes.append(f"jogador: os {len(J_PONTOS)} pontos do roteiro iguais à referência em Python (até 1 cm)")
        if sem_rede:
            detalhes.append(f"PCSX2 com rede (opcional, item 50c): SKIP: {sem_rede}")
        else:
            detalhes += [f"PCSX2 com rede: {l}" for l in lrede if "REDE" in l or "(servidor)" in l]
        if sem_pcsx2:
            detalhes.append(f"PCSX2 (opcional): não rodou: {sem_pcsx2}")
        else:
            detalhes += [f"PCSX2: {l}" for l in l4 if any(k in l for k in ("IOPPATCH", "USBTEST", "LUAJOGO", "CARTAO", "MODELTEST", "SOMTEST", "TELATEST", "gate:"))]
            if px2 and px4:
                dif = sum(1 for i in range(0, len(px2), 3 * 7) if px2[i:i + 3] != px4[i:i + 3])
                detalhes.append(f"PCSX2 x Play!: {dif} de {len(px2) // 21} pixels amostrados diferentes na mesma cena (diferença de emulador, informativo)")
        detalhes += licone
        detalhes += [f"{n}: {l}" for n, ls in (("com objetos", l2), ("desenho ee", l2e), ("disco", l3), ("PCSX2", l4)) for l in ls if "VU1TEST" in l]
        if dif_vu >= 0:
            detalhes.append(f"VU1 x EE: {dif_vu} pixels diferentes (mais de 8 num canal) na mesma cena")
        detalhes += [f"ps2gl: {l}" for l in l2g if any(k in l for k in ("VU1TEST", "TEXTOTEST", "TEXTEST", "TELATEST", "VRAMTEST"))]
        detalhes += [f"tela 16: {l}" for l in l216 if any(k in l for k in ("INIT_GS_OK", "VRAMTEST", "TEX4TEST", "TEXTOTEST", "TELATEST"))]
        if dif_gl >= 0:
            detalhes.append(f"ps2gl x VU1: {dif_gl} pixels diferentes (mais de 8 num canal) na mesma cena")
        detalhes.append(f"pixels mudados pelas pirâmides (tela inteira, 1 em 2 colunas): {mudou}")
        if px1 and px2:
            detalhes.append(f"pixels vermelhos a mais (a pirâmide colorida): {mais_vermelhos}")
        if px2:
            detalhes.append("pixels exatos da textura: " + ", ".join(
                f"{n} {sum(1 for i in range(0, len(px2), 3) if (px2[i], px2[i + 1], px2[i + 2]) == c)}" for n, c in (("magenta", MAGENTA), ("ciano", CIANO))))
        # DT-504 (04/12/2026): na tela 16 do Play!, conforme o lugar do código na memória, o GIF fica preso no PATH3 depois do
        # pacote direto do SPRITETELA (o pacote igual na RAM e no cache; nem zerar o GIF antes adianta) e o CAMADA2DTELA perde
        # o desenho; o MESMO ELF no PCSX2 (a rodada "PCSX2 (tela 16)") passa nos dois. Esses dois valem pelo PCSX2 quando ele
        # rodou e passou; a falha do Play! fica nos detalhes.
        so_play = ("SPRITETELA", "CAMADA2DTELA")
        if l4b and all(any(l.startswith(f"PS2ENGINE:{t} OK") for l in l4b) for t in so_play):
            def _so_do_play(p: str) -> bool:
                rodada = p.split(": ", 1)[0]
                if "tela 16" not in rodada or rodada.startswith("PCSX2"):
                    return False
                if any(f"esperava '{t} OK'" in p or f": PS2ENGINE:{t} FAIL" in p for t in so_play):
                    return True
                m = re.search(r"falhou: ([A-Z0-9_, ]+)\)\)?$", p)
                return bool(m) and all(x.strip() in so_play for x in m.group(1).split(","))
            tirados = [p for p in problemas if _so_do_play(p)]
            if tirados:
                problemas = [p for p in problemas if not _so_do_play(p)]
                detalhes.append(f"tela 16: {len(tirados)} falha(s) só do Play! (DT-504), valendo o PCSX2 com o mesmo ELF: "
                                + "; ".join(t.split(": ", 1)[-1] for t in tirados)[:400])
        if problemas:
            return Result("ps2", FAIL, f"{len(problemas)} problema(s) na engine de PS2", problemas + detalhes)
        resumo = "modelo3d compila e roda no Play! (autotestes, tela lida da VRAM, objetos da IA com e sem textura, som no SPU2, texto, memory card) e dá boot pela ISO lendo o disco"
        if not sem_pcsx2:
            resumo += "; e roda no PCSX2 com a BIOS do console (cartão formatado e conferido pela engine; o ícone animado no navegador da BIOS)"
        return Result("ps2", PASS, resumo, detalhes)
    finally:
        _fechar_play()
        shutil.rmtree(tmp, ignore_errors=True)
