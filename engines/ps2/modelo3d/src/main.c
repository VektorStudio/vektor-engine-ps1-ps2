/*
 * PS2 ENGINE (modelo 3D) — o jogo mínimo da Vektor Engine no PS2.
 *
 * Só para o PlayStation 2 (Emotion Engine + Graphics Synthesizer), feito sobre as bibliotecas abertas do ps2sdk
 * (AFL-2.0: libgraph, libdraw, libdma, libpacket, libmath3d, libpad, libaudsrv, libmc, libdebug). Não usa nada do SDK oficial da Sony nem da
 * engine do PS1: o hardware é outro (EE MIPS R5900 com FPU e VU0/VU1, GS com 4 MB de VRAM própria, IOP para E/S).
 *
 * O que faz: abre a tela de 640x448 (NTSC entrelaçado, a do ps2sdk) com zbuffer de 32 bits, desenha um chão em grade e
 * um cubo com sombreamento Gouraud girando; o direcional gira a câmera. Os objetos da Produção IA entram com a textura
 * de 8 bits deles (mundo.c), os sons tocam no SPU2 (som.c) e o save vai para o memory card (cartao.c). Os autotestes
 * vão para "host:ps2engine.log" (no emulador Play!, a pasta vfs/host), uma linha "PS2ENGINE:..." por resultado; o gate
 * "ps2" do verify.py lê.
 */
#include <kernel.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <fcntl.h>
#include <unistd.h>
#include <malloc.h>
#include <math.h>
#include <tamtypes.h>
#include <math3d.h>
#include <packet.h>
#include <dma_tags.h>
#include <gif_tags.h>
#include <gs_gp.h>
#include <gs_psm.h>
#include <dma.h>
#include <graph.h>
#include <gs_privileged.h> /* DT-495: o DISPLAY do 480p */
#include <draw.h>
#include <draw3d.h>
#include <sifrpc.h>
#include <loadfile.h>
#include <iopcontrol.h>
#include <sbv_patches.h>
#include <osd_config.h>
#include <libpad.h>
#ifdef PS2_MULTITAP
#include <libmtap.h>
#endif
#include <screenshot.h>

#include "mundo.h"
#include "som.h"
#include "cartao.h"
#include "icone_ia.h"
#include "param_ia.h"
#include "fps.h"
#include "ritmo.h"
#include "lutador.h"
#include "dados.h"
#include "gs_leitor.h"
#include "imagem.h"
#include "disco.h"
#include "mapa.h"
#include "pacote.h"
#include "jogador.h"
#include "fantasma.h"
#include "pedacos.h"
#include "personagem.h"
#include "personagem_ia.h"
#include "pose_ao_vivo.h"
#include "musica.h"
#include "musica_audio.h"
#include "musica_combate.h"
#include "rede_pacote.h"
#include "rede.h"
#include "https.h"
#include "enet_jogo.h"
#include "lobby.h"
#include "online.h"
#include "script.h"
#include "usb.h"
#include "video.h"
#include "tela_video.h"
#include "mpeg.h"
#include "som_video.h"
#include "terreno.h"
#include "doutor.h"
#ifdef PS2_ASSETS_DISCO
#include "leitura.h"
#endif
#include "relatorio.h"
#include "vigia.h"
/* MJ1: a etapa do laço para a vigia de trava (só a versão de teste a liga) */
#ifdef PS2_RELATORIO
#define VIGIA_ETAPA(n) Vigia_Etapa(n)
#define VIGIA_PAUSA(p) Vigia_Pausar(p)
#else
#define VIGIA_ETAPA(n) ((void)0)
#define VIGIA_PAUSA(p) ((void)0)
#endif
#include "telemetria.h"
#include "inspetor.h"
#include "rw.h"
#include "fluxo.h"
#include "marcas.h"
#include "sala.h"
#include "decal.h"
#include "mar.h"
#include "lanterna.h"
#include "rosto.h"
#include "streaming_vchk.h"
#include "anim_q15.h"
#include "obb_ps2.h"
#include "vert_compacto.h"
#include "clima.h"
#include "luz.h"
#include "telafx.h"
#include "diario.h"
#include "idioma.h"
#include "sustos.h"
#include "caderno.h"
#include "combate.h"
#include "hudvida.h"
#include "pilha.h"
#include "depurar.h"
#include "captura.h"
#include "abertura.h"
#include "realismo_ps2.h"
#include "sombra.h"
#include "blinn_bump_ps2.h"
#include "demo.h"
#include "contadores.h"
#include "impactos.h"
#include "fisica.h"
#include "fonemas.h"
#include "savever.h"
#include "pausa.h"
#include "som3d.h"
#include "creditos.h"
#include "reverb.h"
#include "boca.h"
#include "voz.h"
#include "simd.h"
#include "ps2_hw_opt.h"
#include "camera.h"
#include "fundo.h"
#include "ceu.h"
#include "detalhe.h"
#include "entidade.h"
#include "multidao.h"
#include "cinematica.h"
#include "ambiente.h"
#include "fita.h"
#include "tentaculo_ps2.h"
#include "arsenal_rpg_ps2.h"
#include "fisica_mundo_ps2.h"
#include "campo.h"
#include "veiculo.h"
#include "transito.h"
#include "dialogo.h"
extern const unsigned char g_RwCuboListaComum[];
extern const size_t g_RwCuboListaComumTam;
#include "controle.h"
#include <timer.h>
#ifdef PS2_DEPURAR
int gdb_stub_main(int argc, char *argv[]); /* o ps2gdb (tools/ps2_setup/ps2gdb.sh) */
#endif
#include "faixa.h"
#include "particulas.h"
#include "lod.h"
#include "octree.h"
#include "lz4.h"
#include "ik.h"
#include "filme_mat.h"
#include "filme3d.h"
#include "efeitos.h"
#include "estresse.h"
#include "crash.h"
#include "controle.h"
#include "sprite3d.h"
#include "camada2d.h"
#include "inventario.h"
#include "spawn.h"
#include "luz_assada.h"
#include "luz_viva.h"
#include "ragdoll.h"
#include "enigma.h"
#include "ator.h"
#ifdef PS2_DESENHO_VU1
#include "vu1.h"
#endif
#include "malloc_conta.h"
#ifdef PS2_DESENHO_PS2GL
#include "mundo_gl.h"
#endif

#define TELA_L 640
#define TELA_A 448
#define VRAM_BYTES (4 * 1024 * 1024)

/* ------------------------------------------------------------------ registro dos autotestes (host:) */

#define ARQ_LOG "host:ps2engine.log"

/* As linhas ficam na memória e, a cada linha nova, o arquivo inteiro é regravado (abre, escreve, fecha): no Play! o
 * arquivo de "host:" só chega ao disco quando fecha, e o modo "acrescentar" não grava. Assim o que já foi registrado
 * fica no disco mesmo se o jogo travar depois. */
/* 16 KB encheu na rodada do menu (2026-10-15): a linha do fim da pausa ficava de fora; 32 KB encheu no Farol com o percurso
 * do FPS (2026-10-17): as linhas do robô de QA (item 52a) e dos testes da rede (item 50) ficavam de fora; 64 KB encheu no
 * Farol em 15/11 (66 KB: o robô espera o fade de cada porta e a rota, que vem depois, perdia o ROTA FIM). 96 KB: 32 KB a
 * mais de RAM do EE (o Farol tinha 730 KB de heap livre na sala mais cheia) */
#define LOG_MAX 98304
static char s_log[LOG_MAX];
static int s_log_n;
static int s_log_host; /* 1 = o host: do PC recebeu o registro (o ps2client ou o emulador); 0 = rodando sem o PC */
/* AEC3 (27/11/2026): regravar até 96 KB pelo host: a cada linha travava o quadro no console (o PRDS:POS escreve 10 vezes
 * por segundo). No boot cada linha grava na hora (uma trava ali tem de deixar o porquê no disco); no laço, no máximo 1
 * vez por segundo, e o LogDescarregar do fim do quadro grava o que ficou. O printf sai a cada linha, como antes. */
#define LOG_INTERVALO 294912000u /* 1 s no relógio do EE */
static int s_log_laco, s_log_pendente;
static u32 s_log_t;

static void Log(const char *fmt, ...) __attribute__((format(printf, 1, 2)));

/* A volta da demonstração ao título (M12) reinicia o programa: o registro que a partida de antes deixou no host: é lido
 * de volta e continua (sem isso, cada linha nova regrava o arquivo e a partida de antes some). */
static void LogContinuar(void)
{
    int fd = open(ARQ_LOG, O_RDONLY);
    if (fd < 0) return;
    /* o fim do arquivo (a demonstração e o porquê do reinício estão nas últimas linhas), até um quarto do registro: o
     * 2º boot roda os autotestes de novo, e com a metade o registro enchia antes do "DEMO voltou" (P39, 14/11/2026) */
    int tam = (int)lseek(fd, 0, SEEK_END), ini = tam > LOG_MAX / 4 ? tam - LOG_MAX / 4 : 0;
    lseek(fd, ini, SEEK_SET);
    int n = (int)read(fd, s_log, (size_t)(tam - ini));
    close(fd);
    s_log_n = n > 0 ? n : 0;
    if (ini > 0 && s_log_n > 0) {
        /* começa numa linha inteira */
        int k = 0;
        while (k < s_log_n && s_log[k] != 10) k++;
        if (k < s_log_n) {
            memmove(s_log, s_log + k + 1, (size_t)(s_log_n - k - 1));
            s_log_n -= k + 1;
        }
    }
    if (s_log_n > 0 && s_log[s_log_n - 1] != 10) s_log[s_log_n++] = 10; /* o fim de linha */
}
static void LogGravar(void)
{
    int fd = open(ARQ_LOG, O_WRONLY | O_CREAT | O_TRUNC);
    if (fd >= 0) {
        write(fd, s_log, (size_t)s_log_n);
        close(fd);
        s_log_host = 1;
    }
    s_log_pendente = 0;
    s_log_t = cpu_ticks();
}
static void Log(const char *fmt, ...)
{
    char linha[768]; /* as linhas longas dos autotestes (o SPRITETEST com as direções, o REDEIOP do console) não perdem o fim */
    va_list ap;
    va_start(ap, fmt);
    int n = vsnprintf(linha, sizeof linha - 1, fmt, ap);
    va_end(ap);
    if (n < 0) return;
    if (n > (int)sizeof linha - 2) n = (int)sizeof linha - 2;
    printf("%s\n", linha);
    linha[n++] = '\n';
    if (s_log_n + n > LOG_MAX - 96) {
        /* cheio: uma linha avisa (uma vez), em vez de as linhas pararem de chegar caladas */
        static const char cheio[] = "PS2ENGINE:AVISO o registro encheu (LOG_MAX): as linhas seguintes nao foram guardadas\n";
        if (s_log_n + (int)sizeof cheio - 1 > LOG_MAX || (s_log_n > 0 && memcmp(s_log + s_log_n - (sizeof cheio - 1), cheio, sizeof cheio - 1) == 0)) return;
        memcpy(linha, cheio, sizeof cheio - 1);
        n = (int)sizeof cheio - 1;
    }
    memcpy(s_log + s_log_n, linha, (size_t)n);
    s_log_n += n;
    if (!s_log_laco || cpu_ticks() - s_log_t >= LOG_INTERVALO) LogGravar();
    else s_log_pendente = 1;
}
/* o que o Log guardou e ainda não foi ao arquivo: agora (ja = 1) ou se já passou 1 s da última gravação */
static void LogDescarregar(int ja)
{
    if (s_log_pendente && (ja || cpu_ticks() - s_log_t >= LOG_INTERVALO)) {
        int antes = MallocConta_Pausar(); /* F2: o open do host: (o registro do build de teste) não é do jogo */
        LogGravar();
        MallocConta_Voltar(antes);
    }
}

#if defined(PS2_FITA_GRAVAR) || defined(PS2_FITA_REPETIR)
/* ------------------------------------------------------------------ a fita (item 49k) */
static int s_fita_feita;

/* o resumo do estado para a fita: o jogador, a câmera, a sala e as entidades (cada uma: o estado, a vida e o lugar) */
static u32 FitaResumo(const Mundo *m)
{
    static u32 v[9 + 4 * ENT_MAX];
    int n = 0;
    const float f[5] = { m->jog.x, m->jog.y, m->jog.z, m->jog.vy, m->yaw };
    for (int k = 0; k < 5; k++) memcpy(&v[n++], &f[k], 4);
    u32 h = 2166136261u;
    for (const char *s = Sala_Atual(); s && *s; s++) h = (h ^ (unsigned char)*s) * 16777619u;
    v[n++] = h;
    v[n++] = Lut_Soma(); /* os lutadores (item 55, E7): os inteiros de todos */
    for (int k = 0; k < ENT_MAX; k++) {
        const Entidade *e = Ent_Pegar(k);
        if (!e) continue;
        v[n++] = (u32)(k | (e->estado << 8));
        v[n++] = (u32)e->hp;
        memcpy(&v[n++], &e->pos[0], 4);
        memcpy(&v[n++], &e->pos[2], 4);
    }
    return Fita_Resumo(v, n);
}

static signed char FitaEixo(float x)
{
    int v = (int)lrintf(x * 127.0f);
    return (signed char)(v > 127 ? 127 : (v < -127 ? -127 : v));
}

/* o controle deste quadro pela fita: na gravação, o que o jogo leu (os eixos em 8 bits, como a repetição vai entregar);
 * na repetição, o gravado. O jogo usa o g_Controle e os botões que voltam daqui */
static u32 FitaNoQuadro(u32 botoes, const Mundo *m)
{
    FitaQuadro q;
    q.botoes = botoes;
    q.lx = FitaEixo(g_Controle.lx);
    q.ly = FitaEixo(g_Controle.ly);
    q.rx = FitaEixo(g_Controle.rx);
    q.ry = FitaEixo(g_Controle.ry);
    memcpy(q.pressao, g_Controle.pressao, sizeof q.pressao);
    for (int k = 0; k < 4; k++) q.lut[k] = Lut_Botoes(k); /* os lutadores (item 55, E3) */
#if defined(PS2_FITA_GRAVAR) && defined(PS2_FITA_TESTE)
    {
        /* o roteiro do gate (FITA_TESTE=sim): anda para a frente, pula e gira, depois dos autotestes da tela (o 120) e dos
         * do jogo (até o 203), antes do RESUMO (o 330) */
        int f = Fita_Atual();
        if (f >= 205 && f < 260) q.botoes |= PAD_UP;
        if (f >= 230 && f < 234) q.botoes |= PAD_CROSS;
        if (f >= 262 && f < 300) {
            q.botoes |= PAD_L1;
            q.lx = (signed char)((f - 281) * 3);
        }
    }
#endif
    int parar = Fita_Quadro(&q);
    g_Controle.botoes = q.botoes;
    g_Controle.lx = (float)q.lx / 127.0f;
    g_Controle.ly = (float)q.ly / 127.0f;
    g_Controle.rx = (float)q.rx / 127.0f;
    g_Controle.ry = (float)q.ry / 127.0f;
    memcpy(g_Controle.pressao, q.pressao, sizeof q.pressao);
    for (int k = 0; k < 4; k++) Lut_PorBotoes(k, q.lut[k]);
    if (parar && !s_fita_feita) {
        u32 r = FitaResumo(m);
        int b = Fita_Parar(r);
        Log(b >= 0 ? "PS2ENGINE:FITAGRAVOU OK %d quadros, o resumo %08X, %d bytes em host:FITA.BIN"
                   : "PS2ENGINE:FITAGRAVOU FAIL %d quadros, o resumo %08X: o host:FITA.BIN nao foi gravado (%d)",
            Fita_QuadroFinal(), (unsigned)r, b);
        s_fita_feita = 1;
    }
#ifdef PS2_FITA_REPETIR
    if (!s_fita_feita && Fita_QuadroFinal() > 0 && Fita_Atual() == Fita_QuadroFinal()) {
        u32 r = FitaResumo(m);
        Log(r == Fita_ResumoFinal() ? "PS2ENGINE:REPLAYTEST OK %d quadros repetidos, o estado igual ao gravado (%08X)"
                                    : "PS2ENGINE:REPLAYTEST FAIL no quadro %d o estado %08X, gravado %08X",
            Fita_QuadroFinal(), (unsigned)r, (unsigned)Fita_ResumoFinal());
        s_fita_feita = 1;
    }
#endif
    return q.botoes;
}
#endif

#ifdef PS2_QUEDA30_TESTE
/* RITMO30 (item 55, E5; o build QUEDA30_TESTE=sim do gate): uma carga de mentira liga no quadro RITMO_PROVA_LIGA (cada
 * quadro desenhado fica com pelo menos 14,5 ms de trabalho, acima dos 13 ms) e desliga no RITMO_PROVA_DESLIGA. Confere:
 * caiu para 30 em até 12 quadros; a 30, cada quadro mostrado 2 VSyncs depois do anterior e um passo da lógica por VSync;
 * sem a carga, voltou a 60 depois de 3 janelas limpas e ficou a 60 (1 VSync por quadro). */
#define RITMO_PROVA_LIGA 400
#define RITMO_PROVA_DESLIGA 700
#define RITMO_PROVA_CARGA_US 14500u
typedef struct {
    int caiu_q, voltou_q, feito;
    int flips30, fora30, flips60, fora60;
    u32 vs0, vs1;
    int q0, q1;
} RitmoProva;

static void RitmoProvaFlip(RitmoProva *pr, const Ritmo *r, u32 vsyncs, int quadro)
{
    if (pr->feito) return;
    if (r->modo == RITMO_30 && quadro >= RITMO_PROVA_LIGA && quadro < RITMO_PROVA_DESLIGA) {
        if (!pr->caiu_q) {
            pr->caiu_q = quadro;
            pr->vs0 = Ritmo_Vsyncs();
            pr->q0 = quadro;
        } else {
            pr->flips30++;
            pr->fora30 += vsyncs != 2;
            pr->vs1 = Ritmo_Vsyncs();
            pr->q1 = quadro;
        }
    } else if (r->modo == RITMO_60 && pr->caiu_q && quadro >= RITMO_PROVA_DESLIGA) {
        if (!pr->voltou_q) pr->voltou_q = quadro;
        else {
            pr->flips60++;
            pr->fora60 += vsyncs != 1;
        }
        if (pr->flips60 >= 60) {
            int passos = pr->q1 - pr->q0, vsyncs30 = (int)(pr->vs1 - pr->vs0), atraso = pr->caiu_q - RITMO_PROVA_LIGA,
                volta = pr->voltou_q - RITMO_PROVA_DESLIGA;
            int ok = atraso >= 8 && atraso <= 12 && pr->flips30 >= 100 && pr->fora30 == 0 && passos == vsyncs30 && volta >= 360 &&
                     volta <= 600 && pr->fora60 <= 1;
            Log(ok ? "PS2ENGINE:RITMO30 OK carga de %u us no quadro %d: caiu para 30 no quadro %d; %d quadros a 30 com 2 VSyncs cada (%d fora), "
                     "%d passos da logica em %d VSyncs; carga desligada no %d: voltou a 60 no quadro %d (%d passos depois); %d quadros a 60 com 1 VSync (%d fora)"
                   : "PS2ENGINE:RITMO30 FAIL carga de %u us no quadro %d: caiu para 30 no quadro %d; %d quadros a 30 com 2 VSyncs cada (%d fora), "
                     "%d passos da logica em %d VSyncs; carga desligada no %d: voltou a 60 no quadro %d (%d passos depois); %d quadros a 60 com 1 VSync (%d fora)",
                RITMO_PROVA_CARGA_US, RITMO_PROVA_LIGA, pr->caiu_q, pr->flips30, pr->fora30, passos, vsyncs30, RITMO_PROVA_DESLIGA, pr->voltou_q, volta,
                pr->flips60, pr->fora60);
            pr->feito = 1;
        }
    }
}
#endif

/* RESUMO: no quadro 330, o resultado de todos os autotestes na tela (a TV do console mostra sem precisar do PC) e, quando o
 * jogo não tem o host: do PC (rodando pelo disco ou por um pendrive, sem o ps2link), o registro inteiro no cartão da
 * porta 1: mc0:/PS2ENGINE/REGISTRO.TXT (para copiar para um pendrive pelo uLaunchELF e mandar). */
/* As áreas dos autotestes (item 48f): cada linha TESTE_<ÁREA> junta os testes daquela área. FAIL se algum falhou,
 * PASS se pelo menos um passou (e nenhum falhou), SKIP se todos pularam ou não rodaram neste desenho. */
static const char *const AREAS[][48] = { /* (P25: a linha do 3D passou de 32 nomes; RV32: a do desenho, de 40) */
    { "TESTE_DMA_QWORD_CACHE", "DOUTORTEST", "ESTRESSEDMA", "ESTRESSESIF", 0 },
    { "TESTE_VU1_MICROCODIGO", "VU1TEST", "SKINVU", "SKIN4VU", "FAIXAVU", "RECORTEVU", "SKINRECORTEVU", "REFLEXOVU", "ROLAUVTEST", "VU1TPC", "MORPHVU", "CELVU", "VU1CASCO", "VU1PREFIXO", "FOLHAGEMVU", 0 },
    { "TESTE_GS_VRAM_16_32", "VRAMTEST", "TEXTEST", "TEX4TEST", "MIPTELA", "TEXGS", "ANELTEST", "TRANSPTEST", "INSPETORVRAM", "TELATEST", "LEITORGS", "MIRATEST", "FUNDOTEST", "CEUTEST", "CEUVIVOTEST", "SOMBRATELA", "CAMADA2DTELA", "RWTXDTELA", "ECOTELA", "GRADACAOTELA", "VINHETATELA", 0 },
    { "TESTE_ARENA_MEMORIA", "MEMMAPA", "MONITORTEST","MAPATEST", "PACOTE", "SALATEST", "SALACICLO", "RWCICLO", "RWSETOR", "LUATEST", 0 },
    { "TESTE_SPAWN_COLISAO_IK", "SPAWNTEST", "ENTIDADETEST", "AISENSETEST", "COMPANHEIROTEST", "ENTLONGETEST", "MULTIDAOTEST", "IAFAIXASTEST", "VAGASTEST","LINHA3DTEST","CAMPOTEST", "OCTREETEST", "JOGADORTEST", "DEGRAUTEST", "QUINATEST", "RAMPATEST", "FANTASMATEST", "FANTASMATVTEST", "PEDACOSTEST", "IKTEST", "IKRAMPA", "IKJOGO", "IKSPRTEST", "LUTADORTEST", "LUTAPITEST", 0 },
    { "TESTE_CARTAO_ICONE", "CARTAOTEST", "CARTAOABTEST", "CARTAOPC", "MARCASTEST", "INVTEST", "SAVEICONE", 0 },
    { "TESTE_SPU2_VOZES_REVERB", "SOMTEST", "SOM3DTEST", "DOPPLERTEST", "PRIOSOMTEST","SOM3DJOGO", "REVERBTEST", "VOZTEST", "MUSICATEST", "MUSICAFAIXA", "MUSICACOMPASSO", "MUSICACAMADAS", "MUSICAUDIO", "AMBTEST", "AMBJOGO", "SPU2CHEIO", "BOCATEST", "OCLUSAOSOM", "REVERBAUTO", "MUSICACOMBATE", "ABAFADOSOM", "OCLUSAOREAL", 0 },
    { "TESTE_IPU_MPEG_FLUXO", "IMAGEMPACOTE", "VIDEOTEST", "MPEGTEST", "MPEGGRANDE", "MPEGFLUXO", "VIDEOSOM", "FLUXOTEST", "PAUSATEST", "CREDITOSTEST", 0 },
    { "TESTE_LUA_GC_RECARGA", "LUATEST", "LUAJOGO", "LUAQUADRO", "RECARGATEST", "RECARGATEX", "RECARGAVU", "FITATEST", "FPSTEST", "POSEVIVO", "RITMOTEST", "RITMO30", "DADOSTEST", 0 },
    { "TESTE_CENA_OBJETOS", "MODELTEST", "OBJETOTEST", "PAREDETEST", "NEBLINACORTE", "LUZASSADATEST", "LUZVIVATEST", "SONDATEST", "RAGDOLLTEST", "COMBINATEST", "ENIGMATEST", "LOTEPRONTO", "OCLUSAOTEST", "PORTAPASSA", "PORTAGIRO", "XADREZ", "OCLUSAOTERRENO", "LUZPC", "LUZMAPATEST", "CASCASTEST", "DETALHETEST", 0 },
    { "TESTE_ATORES_ANIMADOS", "ATORTEST", "ATORSONSTEST", "ATORJOGO", "ENTIDADETEST", "MISTURATEST", "ROSTOTEST", "CLIPETEST", "MASCARATEST", "RAIZTEST", "ENTFILMETEST", "PALETATELA", "PALETAJOGO", "CABELOTELA", "ATORIK", "GLATORTEX", 0 },
    { "TESTE_CINEMATICAS", "CINEMATEST", "CINEJOGO", "DIALOGOTEST", "DIALOGOPARADO", "DIALOGOESCOLHA", "DIALOGOTAGS", 0 },
    /* (2026-10-16: as áreas que faltavam, para todo autoteste entrar no resumo de alguma; ver docs/ps2/MAPA_DA_ENGINE_PS2.md) */
    { "TESTE_DESENHO_E_EFEITOS", "DRAWTEST", "RECORTETEST", "RECORTETELA", "FAIXATEST", "LODTEST", "LODTELA", "LUZTEST", "LUZHLTEST", "BLOOMTEST",
      "NEBLINATEST", "NEVOATEST", "DOFTESTE", "DOFZ", "AGUATEST", "AGUATELA", "AGUAZ", "AGUAFOTOTEST", "AGUABLOCOS", "MARTEST", "GERSTNERTEST", "BOIATEST", "AGUAJOGTEST", "TERRPEDACOS", "PARTICULATEST", "PARTICULATELA", "SOMBRATEST", "SOMBRAPLANAR", "DECALTEST",
      "DECALTELA", "LANTERNATEST", "LANTERNASOMBRA", "CLIMATEST", "TELAFXTEST", "ESTRESSEGS", "ESTRESSEFLOAT", "UCABTEST", "REFLEXOTELA", "CONTORNOTELA", "CONTORNOTEST", 0 },
    /* 07/11 (o porte do PS1): o diário, os idiomas, os sustos e o caderno */
    { "TESTE_JOGO_DE_TERROR", "DIARIOTEST", "LANGTEST", "SCARETEST", "CADERNOTEST", "COMBATETEST", "HUDTEST", "PILHATEST", "IMPACTOTEST", "FISICATEST", "FONEMASTEST", "SAVEVERTEST", 0 },
    { "TESTE_RENDERWARE", "RWTEST", "RWTELA", "RWTXDTEST", "RWINSTTEST", "RWALFATEST", "RWNATIVO", "RWTXDPS2", 0 },
    { "TESTE_TEXTO_2D_E_MENU", "TEXTOLOAD", "TEXTOTEST", "CAMADA2DTEST", "RELATORIOTEST", "VIGIATEST", "TELEMETRIATEST", "PARAMTEST","DIALOGOTELA", "CREDITOSTELA", "PAUSATELA", "SPRITETEST",
      "SPRITETELA", "IMAGEMTEST", "TELACARREGANDO", "FLUXOJOGO", "FLUXOOPCOES", 0 },
    { "TESTE_ENTRADA_E_VIDEO", "PADTEST", "CONTROLE", "CONTROLETEST", "REMAPTEST", "PADSOLTOTEST", "USBTEST", "VIDEOMODO", "TELALARGA", "INTRO", "VIDEOLUA", "MULTITAP", "DEMO", "RESETTEST", "LIVRETEST", 0 },
    { "TESTE_SISTEMA_E_DISCO", "MATHTEST", "SIMDTEST", "LZ4TEST", "LZ4FATIAS", "CODIGOTEST","CRASHTEST", "VIGIA", "DMAESPERA", "DOUTOR", "DOUTORTEMPO", "LINHATEMPO", "CONSOLE", "IOPPATCH", "DEPURARTEST", "DEPURARTELA", "CAPTURACADEIA", "CAPTURATEST", "ABERTURATEST", "DEMOTEST", "CONTADORESTEST",
      "PACOTETEST", "DISCOTEST", "LEITURATEST", "PASTATEST", "PASTALIDA", "VOZDISCO", "SOMLOAD", "MUSICA", "INIDESENHO", 0 },
    /* o jogo online (item 50 e as regras do 52): a rede, o pacote e o orçamento (o REDEIOP só roda no build REDE_TESTE, a
     * rodada do PCSX2 com rede); o lobby de 25 salas em até 10 páginas com os filtros e a partida; o caos da rede */
    { "TESTE_REDE_PACOTE_E_ORCAMENTO", "REDEPACOTE", "REDELOTE", "REDECFG", "REDEIOP", "HTTPSTEST", "HTTPSREDE", "WSTEST", "ENETTEST", 0 },
    { "TESTE_LOBBY_25_SALAS", "LOBBYTEST", "LOBBYREDETEST", "COOPTEST", "ITEM3DTEST", 0 },
    { "TESTE_REDE_CAOS", "REDECAOS", 0 },
    /* (19/10) o resto do pedido do online: a música do lobby em laço e o fade para a da sala; as falas gravadas da roda */
    { "TESTE_AUDIO_LOBBY_E_LOOP_SALA", "LOBBYMUSICA", "FALARODA", "FALARODADISCO", 0 },
    { "TESTE_MUNDO_DO_JOGO", "ANIMTEST", "PERSIA", "MEMBROPS2TEST", "MORPHJOGO", "BOCAJOGO", "DEDOSJOGO", "TERRENO", "TERRENOJOGO", "CAMERATEST", "PRIMEIRATEST", "MIRAJOGO", "OBJETOS", "RECARGA", "CAMERALUTA",
      "FITAGRAVOU", "REPLAYTEST", "SUAVETEST", "BRACOTEST", "FOTOTEST", "FOTOJOGO", 0 },
    /* (item 52a) o robô de QA: o detector aqui; a volta dele por todas as salas vem depois do percurso (teste/robo.lua) */
    { "TESTE_ROBO_QA", "ROBOTEST", 0 },
    /* (item 54a) a matemática do Filme 3D: as contas do console iguais às do Studio */
    { "TESTE_MATEMATICA_GEOMETRIA_ALINHADA", "FILMEMAT", 0 },
    /* (item 54d) o Filme 3D em tempo real: o filme montado na memória e o do Studio no jogador de verdade */
    { "TESTE_FILME3D_TEMPO_REAL", "FILME3DTEST", "FILMEJOGO", 0 },
    /* o bloco MV (28/11): o mundo que se mexe, só a lógica (o veículo, o trânsito, os pedestres, a IA) */
    { "TESTE_MUNDO_QUE_SE_MEXE", "VEICULOTEST", "VEICULOBATIDA", "VEICULOENTRA", "TRANSITOTEST", "TRANSITOCRUZA", "ENTIA", "TRANSITOORC", "LUAMUNDO", 0 },
};

/* o resultado de um autoteste no registro: 1 = OK, 2 = FAIL (algum), 3 = SKIP, 0 = não rodou */
static int Resultado(const char *nome)
{
    int r = 0;
    size_t n = strlen(nome);
    for (const char *l = s_log; l < s_log + s_log_n;) {
        const char *fim = memchr(l, '\n', (size_t)(s_log + s_log_n - l));
        if (!fim) fim = s_log + s_log_n;
        if ((size_t)(fim - l) > 10 + n + 3 && memcmp(l, "PS2ENGINE:", 10) == 0 && memcmp(l + 10, nome, n) == 0 && l[10 + n] == ' ') {
            const char *e = l + 10 + n;
            if (memcmp(e, " FAIL", 5) == 0) r = 2;
            else if (memcmp(e, " OK", 3) == 0 && r != 2) r = 1;
            else if (memcmp(e, " SKIP", 5) == 0 && r == 0) r = 3;
        }
        l = fim + 1;
    }
    return r;
}

static void Areas(void)
{
    for (unsigned a = 0; a < sizeof AREAS / sizeof AREAS[0]; a++) {
        int ok = 0, pulou = 0, falhou = 0;
        char quais[120] = "";
        for (int t = 1; t < (int)(sizeof AREAS[0] / sizeof AREAS[0][0]) && AREAS[a][t]; t++) {
            int r = Resultado(AREAS[a][t]);
            if (r == 1) ok++;
            else if (r == 2) {
                falhou++;
                size_t u = strlen(quais);
                snprintf(quais + u, sizeof quais - u, " %s", AREAS[a][t]);
            } else pulou++;
        }
        if (falhou) Log("PS2ENGINE:%s FAIL (%d OK, %d pulado(s); falhou:%s)", AREAS[a][0], ok, pulou, quais);
        else if (ok) Log("PS2ENGINE:%s PASS (%d OK, %d pulado(s) ou fora deste desenho)", AREAS[a][0], ok, pulou);
        else Log("PS2ENGINE:%s SKIP (nenhum teste da area rodou aqui)", AREAS[a][0]);
    }
}

#ifndef PS2_DESENHO_PS2GL
/* O pacote do quadro (DT-143), depois de cada quadro montado: PACOTEPICO a cada pico novo 2% acima do último anotado (o
 * último da lista é o pico do jogo até ali, a medida do "pacoteKb" do projeto), PACOTECHEIO quando triângulos ficaram de
 * fora por falta do pacote (ou da saída do recorte), PACOTE FAIL se um quadro passou do fim do pacote (a conta errou) e
 * VU1CHEIO quando a cadeia da VIF1 do quadro não coube (os lotes de fora; o fim do quadro tem reserva, vu1.c). */
static void PacoteQuadro(const Mundo *m, int quadro, int qw)
{
    static int pico, anotado, cheios, passou;
    static unsigned faltaram;
    int u = Mundo_UltimoTamanho(m);
    if (u > pico) {
        pico = u;
        if (pico > anotado + anotado / 50) {
            anotado = pico;
            const char *sala = Sala_Atual();
            Log("PS2ENGINE:PACOTEPICO %d de %d qwords (%d KB de %d KB, %d%%) no quadro %d, sala %s", pico, qw, pico / 64, qw / 64,
                (int)((long long)pico * 100 / qw), quadro, sala && sala[0] ? sala : "-");
        }
    }
    if (m->recorte_faltou > 0) {
        cheios++;
        faltaram += (unsigned)m->recorte_faltou;
        if (cheios == 1 || cheios % 300 == 0)
            Log("PS2ENGINE:PACOTECHEIO %d triangulo(s) ficaram de fora no quadro %d (%d quadro(s) com falta, %u triangulos ao todo; o pacote tem %d KB)",
                m->recorte_faltou, quadro, cheios, faltaram, qw / 64);
    }
    if (u > qw && !passou) {
        passou = 1;
        Log("PS2ENGINE:PACOTE FAIL o quadro %d montou %d qwords num pacote de %d (a conta da parte fixa errou)", quadro, u, qw);
    }
#ifdef PS2_DESENHO_VU1
    /* a cadeia da VIF1 do quadro (vu1.c, VU1_PACOTE_QW) cheia: os lotes que não couberam ficaram de fora da tela */
    static int vu1_cheios, vu1_pico, vu1_anotado;
    if (Vu1_Faltou() && (vu1_cheios++ == 0 || vu1_cheios % 300 == 0))
        Log("PS2ENGINE:VU1CHEIO a cadeia da VIF1 nao coube no quadro %d (%d quadro(s) assim, %d lotes; o pacote tem %d KB, o \"pacoteVu1Kb\" "
            "do ps2projeto.json o aumenta): o que nao coube ficou de fora", quadro, vu1_cheios, Vu1_Lotes(), Vu1_PacoteQw() / 64);
    /* HE12: o pico da cadeia da VIF1, como o PACOTEPICO (a cada pico novo 2% acima do anotado) */
    int vu = Vu1_Usado();
    if (vu > vu1_pico) {
        vu1_pico = vu;
        if (vu1_pico > vu1_anotado + vu1_anotado / 50) {
            vu1_anotado = vu1_pico;
            Log("PS2ENGINE:VU1PICO %d de %d qwords (%d KB de %d KB, %d lotes) no quadro %d", vu1_pico, Vu1_PacoteQw(), vu1_pico / 64,
                Vu1_PacoteQw() / 64, Vu1_Lotes(), quadro);
        }
    }
#endif
}
#endif

static void Resumo(Mundo *m, int sem_host)
{
    /* o pico do heap até aqui (DT-105: o tamanho do heap do mapa dos 32 MB sai desta medida) */
    Log("PS2ENGINE:MEMPICO o heap do newlib chegou a %u KB (sbrk)", (unsigned)(Doutor_HeapUsado() / 1024u));
    int ok = 0, falha = 0, pulou = 0;
    char falhas[MUNDO_TEXTO_MAX] = "";
    for (const char *l = s_log; l < s_log + s_log_n;) {
        const char *fim = memchr(l, '\n', (size_t)(s_log + s_log_n - l));
        if (!fim) fim = s_log + s_log_n;
        if (fim - l > 10 && memcmp(l, "PS2ENGINE:", 10) == 0) {
            const char *nome = l + 10, *esp = memchr(nome, ' ', (size_t)(fim - nome));
            if (esp && esp + 5 <= fim) {
                if (memcmp(esp, " OK", 3) == 0) ok++;
                else if (memcmp(esp, " SKIP", 5) == 0) pulou++;
                else if (memcmp(esp, " FAIL", 5) == 0) {
                    falha++;
                    size_t usado = strlen(falhas), n = (size_t)(esp - nome);
                    if (usado + n + 2 < sizeof falhas - 4) {
                        memcpy(falhas + usado, nome, n);
                        falhas[usado + n] = ' ';
                        falhas[usado + n + 1] = 0;
                    }
                }
            }
        }
        l = fim + 1;
    }
    Areas();
    char t[MUNDO_TEXTO_MAX];
    snprintf(t, sizeof t, "TESTES: %d OK  %d FAIL  %d SKIP", ok, falha, pulou);
    if (falha) Mundo_Texto(m, 4, 24, 300, t, 128, 40, 40);
    else Mundo_Texto(m, 4, 24, 300, t, 40, 128, 40);
    snprintf(t, sizeof t, "%s", falha ? falhas : "nenhuma falha");
    Mundo_Texto(m, 5, 24, 320, t, 110, 110, 110);
    if (!sem_host) {
        Mundo_Texto(m, 6, 24, 340, "registro no PC (host:ps2engine.log)", 110, 110, 110);
        Log("PS2ENGINE:RESUMO OK %d ok, %d falhas, %d skip; o registro ficou no PC", ok, falha, pulou);
#ifdef PS2_COBERTURA
        {
            int Cobertura_Gravar(void); /* cobertura.c (AE7) */
            Log("PS2ENGINE:COBERTURA %d arquivos em host:cobertura.bin", Cobertura_Gravar());
        }
#endif
        return;
    }
    /* sem o PC: o registro vai para o cartão (com esta linha de resumo junto) */
    Log("PS2ENGINE:RESUMO OK %d ok, %d falhas, %d skip; registro no cartao: mc0:/PS2ENGINE/REGISTRO.TXT", ok, falha, pulou);
    int g = Cartao_GravarTexto("REGISTRO.TXT", s_log, s_log_n);
    if (g == s_log_n) snprintf(t, sizeof t, "registro salvo: mc0:/PS2ENGINE/REGISTRO.TXT (%d bytes)", g);
    else snprintf(t, sizeof t, "registro NAO salvo no cartao (%d): ponha um cartao na porta 1", g);
    Mundo_Texto(m, 6, 24, 340, t, 110, 110, 110);
    Log("PS2ENGINE:REGISTROMC %s %d bytes", g == s_log_n ? "OK" : "FAIL", g);
}

/* ------------------------------------------------------------------ GS: tela e zbuffer */

#ifndef PS2_DESENHO_PS2GL
static int s_progressivo; /* 1 = 480p (sem entrelaçar: a imagem vai sem o filtro anti-tremor) */
#endif

/* a proporção da TV (8.2c): 16:9 (larga = 1) ou 4:3, em pixels da tela */
static float AspectoTela(int larga)
{
    return (larga ? 16.0f / 9.0f : 4.0f / 3.0f) * ((float)TELA_A / (float)TELA_L);
}

#ifndef PS2_DESENHO_PS2GL /* com o ps2gl, o GS é dele (mundo_gl.cpp) */
static unsigned int s_vram_fim; /* o primeiro endereço livre da VRAM depois das telas e do zbuffer */
/* as duas telas (buffer duplo): o jogo desenha na que a TV não está mostrando e troca no vsync. Com uma tela só, o
 * console de verdade mostra o desenho pela metade (no PS2 do usuário, um bloco escuro tremendo no meio da tela); os
 * emuladores mostram só o quadro pronto e escondiam isso */
static int s_telas[2], s_mostrando;

static void IniciarGs(framebuffer_t *frame, zbuffer_t *z)
{
    frame->width = TELA_L;
    frame->height = TELA_A;
    frame->mask = 0;
#ifdef PS2_TELA16
    /* a tela e o zbuffer de 16 bits (os formatos que andam juntos: PSMCT16 e PSMZ16); o pontilhado vai no IniciarDesenho */
    frame->psm = GS_PSM_16;
#else
    frame->psm = GS_PSM_32;
#endif
    s_telas[0] = graph_vram_allocate(frame->width, frame->height, frame->psm, GRAPH_ALIGN_PAGE);
    s_telas[1] = graph_vram_allocate(frame->width, frame->height, frame->psm, GRAPH_ALIGN_PAGE);
    frame->address = (unsigned)s_telas[0];
    s_mostrando = s_telas[0];
    TelaFx_EcoTelas(s_telas[0], s_telas[1]); /* G2: o eco lê a outra tela */
    z->enable = DRAW_ENABLE;
    z->mask = 0;
    z->method = ZTEST_METHOD_GREATER_EQUAL;
#ifdef PS2_TELA16
    z->zsm = GS_ZBUF_16;
#else
    z->zsm = GS_ZBUF_32;
#endif
    z->address = graph_vram_allocate(frame->width, frame->height, z->zsm, GRAPH_ALIGN_PAGE);
    s_vram_fim = graph_vram_allocate(64, 64, GS_PSM_32, GRAPH_ALIGN_PAGE); /* sonda: onde caberia o próximo */
    /* o inspetor de VRAM (4.3) mostra as duas telas, o zbuffer e a sonda */
    Inspetor_Marcar("tela 1", s_telas[0], graph_vram_size(frame->width, frame->height, frame->psm, GRAPH_ALIGN_PAGE));
    Inspetor_Marcar("tela 2", s_telas[1], graph_vram_size(frame->width, frame->height, frame->psm, GRAPH_ALIGN_PAGE));
    Inspetor_Marcar("zbuffer", (int)z->address, graph_vram_size(frame->width, frame->height, z->zsm, GRAPH_ALIGN_PAGE));
    Inspetor_Marcar("sonda", s_vram_fim, graph_vram_size(64, 64, GS_PSM_32, GRAPH_ALIGN_PAGE));
    graph_initialize(frame->address, frame->width, frame->height, frame->psm, 0, 0);
}

#ifndef PS2_DESENHO_PS2GL
/* o 480p (8.2b): sem entrelaçar, em quadro (o SMODE2 do GS), a mesma tela de 640x448; só aparece pelo cabo componente
 * (YPbPr). A imagem que a TV mostra passa a ir sem o filtro anti-tremor (MostrarEndereco). */
/* HE11 (22/11): no PCSX2, a troca de modo do graph_set_mode apaga o ambiente de desenho do GS (FRAME_1, ZBUF_1, TEST_1,
 * SCISSOR_1, XYOFFSET_1...): toda leitura da tela voltava zerada até a tela de crash mandar o dela de novo. Cada troca
 * de vídeo manda o ambiente outra vez (o console e o Play! não perdem; mandar de novo não muda nada neles) */
static zbuffer_t *s_desenho_z;
static void IniciarDesenho(framebuffer_t *frame, zbuffer_t *z);

/* DT-495 (03/12): o libgraph põe o 480p com 1440 de largura; o GS lia 720 pixels por linha de uma tela de 640 e a imagem
 * andava para o lado no SCPH-90006 (o PCSX2 esconde). Como o prds_tela.c (18/11): 1280 (2 x 640) centrado nos 1440, o x
 * 232 do libgraph + 80; o deslocamento da tela (x, y) entra em VCK (2 por pixel na ampliação 2) e em linhas. Chamar depois
 * de todo graph_set_screen no 480p. */
static void Tela480pAcertar(int x, int y, int altura)
{
    *GS_REG_DISPLAY1 = GS_SET_DISPLAY(232 + 80 + 2 * x, 35 + y, 1, 0, 1280 - 1, altura - 1);
    *GS_REG_DISPLAY2 = GS_SET_DISPLAY(232 + 80 + 2 * x, 35 + y, 1, 0, 1280 - 1, altura - 1);
}

static void Video480p(const framebuffer_t *frame)
{
    Quadro_Esperar(); /* DT-303: o modo de vídeo muda com o quadro em voo parado */
    graph_set_mode(GRAPH_MODE_NONINTERLACED, GRAPH_MODE_HDTV_480P, GRAPH_MODE_FRAME, GRAPH_DISABLE);
    graph_set_screen(0, 0, (int)frame->width, (int)frame->height);
    Tela480pAcertar(0, 0, (int)frame->height);
    s_progressivo = 1;
    graph_set_framebuffer(0, s_mostrando, (int)frame->width, (int)frame->psm, 0, 0);
    if (s_desenho_z) IniciarDesenho((framebuffer_t *)frame, s_desenho_z);
}
#endif

#if defined(PS2_MENU) && !defined(PS2_DESENHO_PS2GL) /* P00 item 2: só quem chama (o fluxo fora do ps2gl) o compila */
/* a volta ao 480i (17/11, a opção "TV DE TUBO" do menu): entrelaçado em campo, NTSC, com o filtro anti-tremor, como o
 * graph_initialize do começo deixa */
static void Video480i(const framebuffer_t *frame)
{
    Quadro_Esperar();
    graph_set_mode(GRAPH_MODE_INTERLACED, graph_get_region(), GRAPH_MODE_FIELD, GRAPH_ENABLE);
    graph_set_screen(0, 0, (int)frame->width, (int)frame->height);
    s_progressivo = 0;
    graph_set_framebuffer_filtered(s_mostrando, (int)frame->width, (int)frame->psm, 0, 0);
    if (s_desenho_z) IniciarDesenho((framebuffer_t *)frame, s_desenho_z); /* HE11 */
}
#endif



/* o FRAME do GS aponta para a tela que a TV não está mostrando (uma GIFTAG A+D com o FRAME_1: FBP em blocos de 2048
 * palavras, FBW em 64 pixels) */
static void ApontarFrame(const framebuffer_t *frame)
{
    static packet_t *p;
    if (!p) p = packet_init(4, PACKET_NORMAL);
    qword_t *q = p->data;
    q->dw[0] = GIF_SET_TAG(1, 1, 0, 0, GIF_FLG_PACKED, 1);
    q->dw[1] = GIF_REG_AD;
    q++;
    q->dw[0] = GS_SET_FRAME(frame->address >> 11, frame->width >> 6, frame->psm, frame->mask);
    q->dw[1] = GS_REG_FRAME;
    q++;
    FlushCache(0);
    dma_channel_send_normal(DMA_CHANNEL_GIF, p->data, q - p->data, 0, 0);
    dma_wait_fast();
}

/* a tela do quadro que o EE vai montar: a outra da última mandada (DT-303: com o quadro em paralelo, a última mandada
 * ainda pode estar desenhando, e a TV mostra a de antes dela; em série, a última mandada é a que a TV mostra) */
static int s_enviada = -1;
static void AlvoDoQuadro(framebuffer_t *frame)
{
    int ultima = s_enviada >= 0 ? s_enviada : s_mostrando;
    frame->address = (unsigned)(ultima == s_telas[0] ? s_telas[1] : s_telas[0]);
}

#ifndef PS2_SOBREPOR
static void DesenharNaOutra(framebuffer_t *frame)
{
    AlvoDoQuadro(frame);
    ApontarFrame(frame);
}
#endif

/* a tela pronta vai para a TV (logo depois do vsync) */
static void MostrarEndereco(const framebuffer_t *frame, int endereco)
{
    if (s_progressivo) graph_set_framebuffer(0, endereco, (int)frame->width, (int)frame->psm, 0, 0);
    else graph_set_framebuffer_filtered(endereco, (int)frame->width, (int)frame->psm, 0, 0);
    s_mostrando = endereco;
}


static void IniciarDesenho(framebuffer_t *frame, zbuffer_t *z)
{
    /* 40 qwords: o ambiente (~15), o XYOFFSET, o pontilhado da tela de 16 bits e o FINISH (com 16 a escrita passava do fim
     * e estragava o malloc; 08/11). P22 (12/11/2026): um buffer estático no lugar do packet_init/packet_free (sem malloc
     * a cada chamada); o send_normal da ps2sdk já grava o cache dele na RAM (SyncDCache) antes do DMA */
    static qword_t s_ini[40] __attribute__((aligned(64)));
    qword_t *q = s_ini;
    s_desenho_z = z; /* HE11: as trocas de vídeo mandam o ambiente de novo */
    q = draw_setup_environment(q, 0, frame, z);
    q = draw_primitive_xyoffset(q, 0, 2048 - TELA_L / 2, 2048 - TELA_A / 2);
#ifdef PS2_TELA16
    /* o pontilhado ordenado do GS (4x4, de -4 a +3): a tela de 16 bits sem faixas no degradê */
    static char matriz[16] = { -4, 2, -3, 3, 0, -2, 1, -1, -3, 3, -4, 2, 1, -1, 0, -2 };
    q = draw_dither_matrix(q, matriz);
    q = draw_dithering(q, 1);
#endif
    q = draw_finish(q);
    /* P22: a conta do que foi escrito (o draw_* não sabe o tamanho do buffer): passou do fim é erro no registro */
    if (q - s_ini > (int)(sizeof s_ini / sizeof s_ini[0])) Log("PS2ENGINE:INIDESENHO FAIL %d de 40 qwords", (int)(q - s_ini));
    dma_channel_send_normal(DMA_CHANNEL_GIF, s_ini, q - s_ini, 0, 0);
    dma_wait_fast();
}
#endif

/* ------------------------------------------------------------------ controle (IOP: SIO2MAN + PADMAN) */

static char s_padBuf[256] __attribute__((aligned(64)));
static int s_pad_ok;

#ifdef PS2_MULTITAP
/* o multitap (item 55, E3): os módulos novos do controle (o libpadx e o libmtap falam com eles): os da ROM (XSIO2MAN,
 * XMTAPMAN e XPADMAN, nos PS2 a partir do SCPH-15000) ou, sem eles, os do ps2sdk dentro do ELF */
extern unsigned char sio2man_irx[], mtapman_irx[], padman_irx[];
extern unsigned int size_sio2man_irx, size_mtapman_irx, size_padman_irx;

static int ModulosMultitap(void)
{
    int a = SifLoadModule("rom0:XSIO2MAN", 0, NULL), m = a >= 0 ? SifLoadModule("rom0:XMTAPMAN", 0, NULL) : -1,
        b = a >= 0 && m >= 0 ? SifLoadModule("rom0:XPADMAN", 0, NULL) : -1;
    if (a >= 0 && m >= 0 && b >= 0) {
        Log("PS2ENGINE:MULTITAP os modulos da ROM (XSIO2MAN %d, XMTAPMAN %d, XPADMAN %d)", a, m, b);
        return 1;
    }
    if (a >= 0) {
        Log("PS2ENGINE:MULTITAP FAIL a ROM tem o XSIO2MAN (%d) mas nao o XMTAPMAN (%d) ou o XPADMAN (%d)", a, m, b);
        return 0;
    }
    int r = 0, i1 = SifExecModuleBuffer(sio2man_irx, size_sio2man_irx, 0, NULL, &r);
    int i2 = SifExecModuleBuffer(mtapman_irx, size_mtapman_irx, 0, NULL, &r);
    int i3 = SifExecModuleBuffer(padman_irx, size_padman_irx, 0, NULL, &r);
    Log(i1 >= 0 && i2 >= 0 && i3 >= 0 ? "PS2ENGINE:MULTITAP os modulos do ps2sdk no ELF (a ROM nao tem o XSIO2MAN: %d): sio2man %d, mtapman %d, padman %d"
                                      : "PS2ENGINE:MULTITAP FAIL a ROM nao tem o XSIO2MAN (%d) e os do ELF nao carregaram: sio2man %d, mtapman %d, padman %d",
        a, i1, i2, i3);
    return i1 >= 0 && i2 >= 0 && i3 >= 0;
}
#endif

static int IniciarControle(void)
{
#ifdef PS2_MULTITAP
    if (!ModulosMultitap()) {
        Log("PS2ENGINE:PADTEST FAIL os modulos do controle com multitap nao carregaram");
        return 0;
    }
    /* a ordem do exemplo do ps2sdk (samples/rpc/mtap): mtapInit, padInit e a porta do multitap aberta antes do padPortOpen */
    mtapInit();
    padInit(0);
    Lut_MultitapPorta();
#else
    int a = SifLoadModule("rom0:SIO2MAN", 0, NULL);
    int b = SifLoadModule("rom0:PADMAN", 0, NULL);
    if (a < 0 || b < 0) {
        Log("PS2ENGINE:PADTEST FAIL modulos SIO2MAN=%d PADMAN=%d", a, b);
        return 0;
    }
    padInit(0);
#endif
    if (padPortOpen(0, 0, s_padBuf) == 0) {
        Log("PS2ENGINE:PADTEST FAIL padPortOpen");
        return 0;
    }
    return 1;
}

/* o estado do controle neste quadro (os botões, as 12 pressões, os analógicos: controle.h), também para o Lua */
ControleEstado g_Controle;

/* botões apertados (1 = apertado) ou 0 se o controle não está pronto; uma vez por quadro (a configuração do DualShock 2
 * e a vibração andam junto) */
/* os sustos (07/11): a marca "uma vez no jogo" é uma marca do mundo (marcas.c) */
static int SustoMarcaLigada(int n) { return Marcas_Ler(n) > 0; }
static void SustoLigarMarca(int n) { Marcas_Gravar(n, 1); }

static int s_pausa_solto = 1; /* 09/11: a opção do menu (sem o menu, o controle solto sempre pausa) */

static u32 LerControle(void)
{
    int ok = Controle_Passo(&g_Controle);
    /* o controle solto (07/11, o PADSOLTO do PS1): o Start de mentira abre a pausa (o jogo não segue sem ninguém) */
    if (Controle_Soltou(ok) && s_pausa_solto) { /* 09/11: a opção do menu desliga */
        Log("PS2ENGINE:CONTROLESOLTO o controle deixou de responder: a pausa abre");
        return Pausa_Ligada() ? PAD_START : 0;
    }
    if (!ok) return 0;
    return Controle_Mapear(g_Controle.botoes); /* a troca de botões (07/11) */
}

/* ------------------------------------------------------------------ autotestes */

/* MATHTEST: a matriz do libmath3d (VU0) gira (1,0,0) 90 graus em Y e dá (0,0,-1); a câmera a 10 m põe a origem em z = -10 */
static int TesteMatematica(void)
{
    MATRIX m;
    VECTOR v = { 1.0f, 0.0f, 0.0f, 1.0f }, r;
    VECTOR pos = { 0.0f, 0.0f, 0.0f, 1.0f }, rot = { 0.0f, (float)M_PI / 2.0f, 0.0f, 1.0f };
    create_local_world(m, pos, rot);
    vector_apply(r, v, m);
    int ok = fabsf(r[0]) < 1e-4f && fabsf(r[1]) < 1e-4f && fabsf(fabsf(r[2]) - 1.0f) < 1e-4f;
    Log(ok ? "PS2ENGINE:MATHTEST OK (1,0,0) girado 90 graus em Y = (%.3f, %.3f, %.3f)"
           : "PS2ENGINE:MATHTEST FAIL (1,0,0) girado 90 graus em Y = (%.3f, %.3f, %.3f)", (double)r[0], (double)r[1], (double)r[2]);
    return ok;
}

#ifndef PS2_DESENHO_PS2GL
/* VRAMTEST: as duas telas de 640x448 e o zbuffer cabem nos 4 MB do GS e o que sobra fica para as texturas */
static int TesteVram(framebuffer_t *frame, zbuffer_t *z)
{
    (void)frame; /* as telas estão em s_telas */
    unsigned int usado = s_vram_fim * 4u; /* graph_vram_allocate devolve o endereço em palavras de 32 bits (4 bytes) */
#ifdef PS2_TELA16
    const unsigned bpp = 2;
#else
    const unsigned bpp = 4;
#endif
    /* as duas telas inteiras uma depois da outra e o zbuffer depois delas */
    int ok = s_telas[0] == 0 && (unsigned)s_telas[1] * 4u >= TELA_L * TELA_A * bpp && z->address * 4u >= 2u * TELA_L * TELA_A * bpp && usado < VRAM_BYTES;
    Log(ok ? "PS2ENGINE:VRAMTEST OK duas telas em %d e %d, zbuffer em %u, livre a partir de %u bytes de %u (tela e zbuffer de %u bits)"
           : "PS2ENGINE:VRAMTEST FAIL duas telas em %d e %d, zbuffer em %u, livre a partir de %u bytes de %u (tela e zbuffer de %u bits)",
        s_telas[0], s_telas[1], z->address, usado, VRAM_BYTES, bpp * 8);
    return ok;
}
#endif

/* TELATEST: o jogo lê a própria tela de volta da VRAM do GS (ps2_screenshot do libdebug, em faixas de 16 linhas),
 * grava "host:ps2tela.ppm" (a imagem, para o gate e para conferir a olho) e mede: a tela não pode ser só o fundo e
 * precisa de cores variadas (o chão em xadrez, as faces do cubo, o degradê do Gouraud). */
#define FAIXA 16
static u32 s_faixa[TELA_L * FAIXA] __attribute__((aligned(64)));
static unsigned char s_linha_ppm[TELA_L * 3];

/* a foto pedida pelo Lua (ps2.foto, para ver o jogo sem estar na frente da TV): a tela pronta em host:<nome>.ppm */
static void GravarFoto(framebuffer_t *frame, const char *arq)
{
    int mc = MallocConta_Pausar(); /* F2: o open do host: é da ferramenta de teste, não do jogo */
    int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC);
    MallocConta_Voltar(mc);
    if (fd < 0) return; /* sem o PC (o host:), não grava */
    char cab[32];
    int n = snprintf(cab, sizeof cab, "P6\n%d %d\n255\n", TELA_L, TELA_A);
    write(fd, cab, (size_t)n);
    for (int y = 0; y < TELA_A; y += FAIXA) {
        Tela_Ler(frame, s_faixa, 0, y, TELA_L, FAIXA);
        for (int l = 0; l < FAIXA; l++) {
            for (int x = 0; x < TELA_L; x++) {
                u32 px = s_faixa[l * TELA_L + x];
                s_linha_ppm[x * 3] = (unsigned char)(px & 0xFF);
                s_linha_ppm[x * 3 + 1] = (unsigned char)((px >> 8) & 0xFF);
                s_linha_ppm[x * 3 + 2] = (unsigned char)((px >> 16) & 0xFF);
            }
            write(fd, s_linha_ppm, sizeof s_linha_ppm);
        }
    }
    close(fd);
    Log("PS2ENGINE:FOTO %s", arq);
}

#ifdef PS2_RELATORIO
/* a versão de teste (relatorio.h): o registro inteiro e a foto da tela, para o RELATORIO/ do pendrive */
static const char *RelRegistro(int *n)
{
    *n = s_log_n;
    return s_log;
}
static void RelFoto(void *frame, const char *arq) { GravarFoto((framebuffer_t *)frame, arq); }
/* PRDS: a telemetria escreve pelo mesmo registro (o ps2link leva ao PC; o relatório grava no pendrive) */
static void LogTelem(const char *linha) { Log("%s", linha); }
#endif
/* ES16: a volta à Central PRDS escreve pelo mesmo registro (telemetria.h) */
static void LogCentral(const char *linha) { Log("%s", linha); }

static int TesteTela(framebuffer_t *frame)
{
    int fd = open("host:ps2tela.ppm", O_WRONLY | O_CREAT | O_TRUNC);
    if (fd >= 0) {
        char cab[32];
        int n = snprintf(cab, sizeof cab, "P6\n%d %d\n255\n", TELA_L, TELA_A);
        write(fd, cab, (size_t)n);
    }
    int fundo = 0, cores = 0;
    static unsigned char visto[4096 / 8]; /* cores distintas, em 12 bits (4 por canal) */
    memset(visto, 0, sizeof visto);
    for (int y = 0; y < TELA_A; y += FAIXA) {
        Tela_Ler(frame, s_faixa, 0, y, TELA_L, FAIXA);
        for (int l = 0; l < FAIXA; l++) {
            for (int x = 0; x < TELA_L; x++) {
                u32 px = s_faixa[l * TELA_L + x]; /* bytes R, G, B, A */
                unsigned r = px & 0xFF, g = (px >> 8) & 0xFF, b = (px >> 16) & 0xFF;
                if (r == 0x10 && g == 0x10 && b == 0x18) fundo++;
                unsigned k = ((r >> 4) << 8) | ((g >> 4) << 4) | (b >> 4);
                if (!(visto[k >> 3] & (1u << (k & 7)))) {
                    visto[k >> 3] |= (unsigned char)(1u << (k & 7));
                    cores++;
                }
                s_linha_ppm[x * 3] = (unsigned char)r;
                s_linha_ppm[x * 3 + 1] = (unsigned char)g;
                s_linha_ppm[x * 3 + 2] = (unsigned char)b;
            }
            if (fd >= 0) write(fd, s_linha_ppm, sizeof s_linha_ppm);
        }
    }
    if (fd >= 0) close(fd);
    int total = TELA_L * TELA_A, pct = (total - fundo) * 100 / total;
    /* com terreno, a tela pode ser só o chão liso (o relevo de 3290 m em 40 m da DT-110 dá 10 cores: o terreno, o
     * jogador e o texto); sem terreno, o xadrez, o cubo e o Gouraud passam de 16. Com os objetos postos pelo jogo, o xadrez
     * e o cubo do mundo de teste não aparecem (DT-223): a tela é a do jogo, como com terreno */
    int minimo = Terreno_Existe() || Mundo_ObjetosPostos() ? 8 : 16;
    int ok = pct >= 10 && cores >= minimo;
    Log(ok ? "PS2ENGINE:TELATEST OK %d%% da tela desenhada, %d cores (minimo %d; imagem em host:ps2tela.ppm)"
           : "PS2ENGINE:TELATEST FAIL %d%% da tela desenhada, %d cores (minimo %d; imagem em host:ps2tela.ppm)", pct, cores, minimo);
    return ok;
}

/* VIDEOTEST: o clipe de teste (teste/video_teste.ogv, dentro do ELF: 30 quadros de 160x120 em Theora, 10 vermelhos, 10
 * verdes e 10 azuis) decodificado no EE; o quadro do meio de cada cor tem de ter a cor certa (o Theora perde um pouco:
 * folga de 24 por canal). Mede o tempo por quadro (decodificar + converter para RGB) pelo contador de ciclos do EE. */
extern unsigned char video_teste[];
extern unsigned int size_video_teste;

static void TesteVideo(void)
{
    if (!Video_Abrir(video_teste, (int)size_video_teste)) {
        Log("PS2ENGINE:VIDEOTEST FAIL nao abriu o clipe de teste: %s", Video_Erro());
        return;
    }
    const VideoInfo *vi = Video_Info();
    static const int esperado[3][3] = { { 255, 0, 0 }, { 0, 255, 0 }, { 0, 0, 255 } };
    int certos = 0, r;
    u32 t0 = cpu_ticks();
    while ((r = Video_Proximo()) == 1) {
        int q = vi->quadros - 1;
        if (q % 10 == 5 && q < 30) {
            u32 px = vi->rgba[(vi->altura / 2) * vi->largura + vi->largura / 2];
            int c[3] = { (int)(px & 0xFF), (int)((px >> 8) & 0xFF), (int)((px >> 16) & 0xFF) }, ok = 1;
            for (int k = 0; k < 3; k++) ok &= abs(c[k] - esperado[q / 10][k]) <= 24;
            certos += ok;
            if (!ok) Log("PS2ENGINE:VIDEO quadro %d: cor %d,%d,%d", q, c[0], c[1], c[2]);
        }
    }
    u32 ciclos = cpu_ticks() - t0;
    int quadros = vi->quadros, l = vi->largura, a = vi->altura;
    /* o EE roda a 294,912 MHz: ms = ciclos / 294912 */
    int centesimos = quadros > 0 ? (int)((float)ciclos / 2949.12f / (float)quadros) : 0;
    Video_Fechar();
    if (r == 0 && quadros == 30 && certos == 3 && l == 160 && a == 120)
        Log("PS2ENGINE:VIDEOTEST OK Theora no EE: %d quadros %dx%d, as 3 cores certas, %d.%02d ms por quadro", quadros, l, a, centesimos / 100, centesimos % 100);
    else Log("PS2ENGINE:VIDEOTEST FAIL %d quadros %dx%d (fim %d), %d de 3 cores certas, %d.%02d ms por quadro %s", quadros, l, a, r, certos, centesimos / 100, centesimos % 100, Video_Erro());
    /* VIDEOSOM: o som Vorbis do mesmo clipe (1 s de lá 440 Hz, 24000 Hz estéreo), lido pelo outro leitor do Ogg */
    int taxa = 0, amostras = 0;
    float tom = 0.0f;
    char msg[160];
    int ok = SomVideo_Teste(video_teste, (int)size_video_teste, &taxa, &amostras, &tom, msg, sizeof msg);
    if (ok && taxa == 24000 && amostras >= 23000 && amostras <= 26000 && fabsf(tom - 440.0f) < 6.0f) Log("PS2ENGINE:VIDEOSOM OK %s", msg);
    else Log("PS2ENGINE:VIDEOSOM FAIL %s (esperado 24000 Hz, ~24000 amostras, 440 Hz)", msg);
    /* MUSICAUDIO (item 42a): o mesmo som como uma faixa de música em áudio, pelo decodificador da música */
    char ma[200];
    int ma_ok = Musica_TesteAudio(video_teste, (int)size_video_teste, ma, sizeof ma);
    Log(ma_ok ? "PS2ENGINE:MUSICAUDIO OK %s" : "PS2ENGINE:MUSICAUDIO FAIL %s", ma);
}

/* ANIMTEST: o personagem animado. Parado, a altura é a do jogador e as pernas ficam retas; andando 3 m/s para +Z por 1 s,
 * as pernas balançam para os dois lados (mais de 0,4 rad) e o corpo vira para +Z (yaw perto de 0); no ar, as pernas
 * dobram. */
static void TesteAnimacao(void)
{
    static VECTOR pos[PERS_VERTS] __attribute__((aligned(128)));
    Personagem p;
    Personagem_Iniciar(&p);
    Personagem_PoseBoneco(&p, pos);
    float baixo = pos[0][1], alto = pos[0][1];
    for (int i = 1; i < PERS_VERTS; i++) {
        if (pos[i][1] < baixo) baixo = pos[i][1];
        if (pos[i][1] > alto) alto = pos[i][1];
    }
    float parado = Personagem_AnguloPerna(&p), menor = 0.0f, maior = 0.0f;
    for (int q = 0; q < 60; q++) {
        Personagem_Passo(&p, 0.0f, JOG_VELOCIDADE * JOG_DT, 0);
        float a = Personagem_AnguloPerna(&p);
        if (a < menor) menor = a;
        if (a > maior) maior = a;
    }
    float yaw = p.yaw;
    while (yaw > 3.14159265f) yaw -= 6.2831853f;
    while (yaw < -3.14159265f) yaw += 6.2831853f;
    Personagem_Passo(&p, 0.0f, 0.0f, 1);
    float pulo = Personagem_AnguloPerna(&p);
    int ok = fabsf(alto - JOG_ALTURA) < 0.03f && fabsf(baixo) < 0.001f && fabsf(parado) < 0.001f && menor < -0.4f && maior > 0.4f &&
             fabsf(yaw) < 0.1f && pulo > 0.3f;
    Log(ok ? "PS2ENGINE:ANIMTEST OK personagem de %d partes (%d triangulos): altura %.2f m, perna de %.2f a %.2f rad no passo, virou para %.2f rad, no ar %.2f"
           : "PS2ENGINE:ANIMTEST FAIL personagem de %d partes (%d triangulos): altura %.2f m, perna de %.2f a %.2f rad no passo, virou para %.2f rad, no ar %.2f",
        PERS_PARTES, PERS_VERTS / 3, (double)(alto - baixo), (double)menor, (double)maior, (double)yaw, (double)pulo);
}

/* PERSIA: o personagem importado (personagem_ia.c). A conta do skin igual à do Studio num vértice, a altura parado
 * (1,70 m, os pés no chão) e o clipe que cada estado escolhe (andando, o "andar"; no ar, o "pular"). */
/* os vértices do personagem nos autotestes (o PERSIA e o POSEVIVO dividem: 216 KB, a RAM do jogo é contada) */
static VECTOR s_pos_teste[PERS_MAX_VERTS] ARENA_NIVEL __attribute__((aligned(128))); /* na arena do nível (DT-105): nada no bss */

static void TestePersonagemIa(void)
{
    if (!Personagem_Importado()) {
        Log("PS2ENGINE:PERSIA SKIP o projeto nao tem personagem importado (assets/personagem/*.glb ou \"personagem\" no ps2projeto.json): o boneco da engine");
        return;
    }
    VECTOR *pos = s_pos_teste;
    char msg[300];
    int conta = Personagem_TesteIa(msg, sizeof msg);
    Personagem p;
    Personagem_Iniciar(&p);
    p.yaw = 0.0f;
    float mn[3], mx[3];
    Personagem_Pose(&p, pos, mn, mx);
    int parado = p.clipe;
    float altura = mx[1] - mn[1], pe = mn[1];
    for (int q = 0; q < 30; q++) Personagem_Passo(&p, 0.0f, JOG_VELOCIDADE * JOG_DT, 0);
    Personagem_Pose(&p, pos, mn, mx);
    int andar = p.clipe;
    Personagem_Passo(&p, 0.0f, 0.0f, 1);
    Personagem_Pose(&p, pos, mn, mx);
    int pular = p.clipe;
    int ok = conta && fabsf(altura - JOG_ALTURA) < 0.05f && fabsf(pe) < 0.02f && parado == g_PersIa.parado &&
             (g_PersIa.andar < 0 || andar == g_PersIa.andar) && (g_PersIa.pular < 0 || pular == g_PersIa.pular);
    Log(ok ? "PS2ENGINE:PERSIA OK %s; parado %.2f m (pes em %.3f), clipes parado %d, andar %d, pular %d"
           : "PS2ENGINE:PERSIA FAIL %s; parado %.2f m (pes em %.3f), clipes parado %d, andar %d, pular %d",
        msg, (double)altura, (double)pe, parado, andar, pular);
    /* MEMBROPS2TEST (F60): o membro do personagem importado some (os triângulos com área zero na pose) e volta */
    int mb = Personagem_TesteMembro(msg, (int)sizeof msg);
    Log(mb > 0 ? "PS2ENGINE:MEMBROPS2TEST OK %s" : (mb < 0 ? "PS2ENGINE:MEMBROPS2TEST SKIP %s" : "PS2ENGINE:MEMBROPS2TEST FAIL %s"), msg);
    /* MORPHJOGO (DT-102): os alvos de morph do personagem do jogo (vindos do GLB pelo Studio) */
    int mo = Personagem_TesteMorph(msg, sizeof msg);
    if (mo < 0) Log("PS2ENGINE:MORPHJOGO SKIP %s", msg);
    else Log(mo ? "PS2ENGINE:MORPHJOGO OK %s" : "PS2ENGINE:MORPHJOGO FAIL %s", msg);
    /* BOCAJOGO (DT-180): a boca do jogador na fala (a mandíbula do .glb, girada pelo Personagem_Animar) */
    int bj = Personagem_TesteBoca(msg, sizeof msg);
    if (bj < 0) Log("PS2ENGINE:BOCAJOGO SKIP %s", msg);
    else Log(bj ? "PS2ENGINE:BOCAJOGO OK %s" : "PS2ENGINE:BOCAJOGO FAIL %s", msg);
    /* DEDOSJOGO (DT-236): os dedos animados do editor de personagem (o fechar_mao contra o parado) */
    int dj = Personagem_TesteDedos(msg, sizeof msg);
    if (dj < 0) Log("PS2ENGINE:DEDOSJOGO SKIP %s", msg);
    else Log(dj ? "PS2ENGINE:DEDOSJOGO OK %s" : "PS2ENGINE:DEDOSJOGO FAIL %s", msg);
}

/* MPEGTEST: o clipe de teste em MPEG-2 (teste/video_teste.m2v, dentro do ELF: 25 quadros de 128x96, a cor 0x2060C0)
 * decodificado no IPU e mostrado; o libmpeg entrega 24 (não entrega o último) e o pixel do meio tem de ter a cor
 * (folga de 24 por canal: o MPEG perde um pouco). */
extern unsigned char mpeg_teste[];
extern unsigned int size_mpeg_teste;
/* e o clipe grande (teste/video_grande.m2v: 640x448 = 1120 macroblocos, mais que os 1023 de uma conversão de cor do IPU;
 * 5 quadros da cor 0xC04020): o pixel do último macrobloco vem do 2º pedaço da conversão */
extern unsigned char mpeg_grande[];
extern unsigned int size_mpeg_grande;

/* IMAGEMTEST: as imagens pelo IPU (7.6). A tela de teste (teste/imagem_tela.m2v: 640x448 em 4 cores, ~10 KB no lugar de
 * 1,1 MB) decodificada e desenhada na tela inteira, lida de volta da VRAM no meio de cada quarto; e a de 128x128
 * (teste/imagem_textura.m2v) decodificada em RGBA na RAM e mandada para a VRAM como textura de 32 bits. Folga de 24 por
 * canal (o MPEG perde um pouco). */
extern unsigned char imagem_tela[];
extern unsigned int size_imagem_tela;
extern unsigned char imagem_textura[];
extern unsigned int size_imagem_textura;

static int PertoDe(u32 px, int r, int g, int b)
{
    int d0 = (int)(px & 0xFF) - r, d1 = (int)((px >> 8) & 0xFF) - g, d2 = (int)((px >> 16) & 0xFF) - b;
    return d0 > -25 && d0 < 25 && d1 > -25 && d1 < 25 && d2 > -25 && d2 < 25;
}

static void TesteImagem(framebuffer_t *frame, zbuffer_t *z)
{
    static const int cor[4][3] = { { 200, 40, 40 }, { 40, 200, 60 }, { 50, 70, 210 }, { 230, 230, 230 } };
    /* 1. a textura de 128x128 em RGBA (em todos os desenhos) */
    int l = 0, a = 0, certos_ram = 0;
    const unsigned int *rgba = Imagem_Rgba(imagem_textura, (int)size_imagem_textura, &l, &a);
    if (rgba && l == 128 && a == 128) {
        for (int q = 0; q < 4; q++) certos_ram += PertoDe(rgba[(q / 2 * 64 + 32) * 128 + (q % 2) * 64 + 32], cor[q][0], cor[q][1], cor[q][2]);
    }
    if (rgba) Imagem_Fechar();
#ifdef PS2_DESENHO_PS2GL
    (void)frame;
    (void)z;
    int ok = certos_ram == 4;
    Log(ok ? "PS2ENGINE:IMAGEMTEST OK IPU: textura de %dx%d (%u bytes comprimidos) com as 4 cores certas na RAM; a tela inteira pelo ps2gl nao e lida"
           : "PS2ENGINE:IMAGEMTEST FAIL IPU: textura de %dx%d (%u bytes comprimidos): %d de 4 cores certas na RAM",
        l, a, size_imagem_textura, certos_ram);
#else
    /* 2. a mesma textura na VRAM */
    texbuffer_t tex;
    memset(&tex, 0, sizeof tex);
    int bytes_vram = Imagem_Textura(imagem_textura, (int)size_imagem_textura, &tex);
    /* 3. a tela inteira: desenhada e lida de volta no meio de cada quarto */
    MpegResultado r;
    int tela = Imagem_Tela(imagem_tela, (int)size_imagem_tela, frame, z, &r), certos_tela = 0;
    /* uma faixa da largura da tela no meio de cada metade de cima e de baixo (o ps2_screenshot do libdebug lê a partir
     * de x = 0, como no TELATEST) e o pixel do meio de cada quarto */
    for (int q = 0; tela && q < 4; q++) {
        Tela_Ler(frame, s_faixa, 0, (q / 2) * 224 + 104, TELA_L, FAIXA);
        certos_tela += PertoDe(s_faixa[8 * TELA_L + (q % 2) * 320 + 160], cor[q][0], cor[q][1], cor[q][2]);
    }
    int ok = certos_ram == 4 && bytes_vram > 0 && certos_tela == 4;
    if (ok)
        Log("PS2ENGINE:IMAGEMTEST OK IPU: tela de %dx%d (%u bytes no lugar de %d) com as 4 cores certas na VRAM; textura de %dx%d (%u bytes) na RAM e na VRAM (%d bytes)",
            r.largura, r.altura, size_imagem_tela, r.largura * r.altura * 4, l, a, size_imagem_textura, bytes_vram);
    else
        Log("PS2ENGINE:IMAGEMTEST FAIL IPU: tela %d (%dx%d, %u bytes) com %d de 4 cores certas; textura de %dx%d (%u bytes): %d de 4 na RAM, %d bytes na VRAM",
            tela, r.largura, r.altura, size_imagem_tela, certos_tela, l, a, size_imagem_textura, certos_ram, bytes_vram);
#endif
}

static void TesteMpeg(framebuffer_t *frame, zbuffer_t *z)
{
    /* no desenho ps2gl o GS é dele: o quadro sai do IPU em linhas e vira uma textura do ps2gl */
    MpegResultado r, g;
    int pulou = 0;
#ifdef PS2_DESENHO_PS2GL
    (void)frame;
    (void)z;
    int ok = Gl_TocarMpeg(mpeg_teste, (int)size_mpeg_teste, 0, 0, 0, &pulou, &r) > 0;
    const char *como = "IPU + ps2gl";
#else
    int ok = Mpeg_Tocar(mpeg_teste, (int)size_mpeg_teste, 0, 0, frame, z, 0, 1, &pulou, &r);
    const char *como = "IPU";
#endif
    if (ok && r.quadros == 24 && abs(r.r - 0x20) <= 24 && abs(r.g - 0x60) <= 24 && abs(r.b - 0xC0) <= 24)
        Log("PS2ENGINE:MPEGTEST OK MPEG-2 no %s: %d quadros de %dx%d, pixel do meio (%d,%d,%d)", como, r.quadros, r.largura, r.altura, r.r, r.g, r.b);
    else Log("PS2ENGINE:MPEGTEST FAIL tocou %d, %d quadros de %dx%d (esperado 24 de 128x96), pixel do meio (%d,%d,%d) (esperado 32,96,192)",
             ok, r.quadros, r.largura, r.altura, r.r, r.g, r.b);
#ifdef PS2_DESENHO_PS2GL
    ok = Gl_TocarMpeg(mpeg_grande, (int)size_mpeg_grande, 0, 0, 0, &pulou, &g) > 0;
#else
    ok = Mpeg_Tocar(mpeg_grande, (int)size_mpeg_grande, 0, 0, frame, z, 0, 1, &pulou, &g);
#endif
    int cor_ok = abs(g.r - 0xC0) <= 24 && abs(g.g - 0x40) <= 24 && abs(g.b - 0x20) <= 24 && abs(g.rf - 0xC0) <= 24 &&
                 abs(g.gf - 0x40) <= 24 && abs(g.bf - 0x20) <= 24;
    if (ok && g.largura == 640 && g.altura == 448 && g.quadros >= 4 && cor_ok && g.fora == 0)
        Log("PS2ENGINE:MPEGGRANDE OK %d quadros de %dx%d (%d macroblocos, em 2 pedacos), meio (%d,%d,%d), fim (%d,%d,%d), nada escrito fora",
            g.quadros, g.largura, g.altura, (g.largura >> 4) * (g.altura >> 4), g.r, g.g, g.b, g.rf, g.gf, g.bf);
    else Log("PS2ENGINE:MPEGGRANDE FAIL tocou %d, %d quadros de %dx%d, meio (%d,%d,%d), fim (%d,%d,%d) (esperado 192,64,32), %d bytes escritos fora%s%s",
             ok, g.quadros, g.largura, g.altura, g.r, g.g, g.b, g.rf, g.gf, g.bf, g.fora,
#ifdef PS2_DESENHO_PS2GL
             Gl_VideoErro()[0] ? "; o video: " : "", Gl_VideoErro()
#else
             "", ""
#endif
    );
#ifndef PS2_DESENHO_PS2GL
    /* MPEGFLUXO (HE7, 28/11/2026): o mesmo clipe grande gravado na pasta do jogo e tocado pelo fluxo do disco (o anel e a
     * thread de leitura): os mesmos quadros e as mesmas cores do tocado da memória */
    const char *cam = "host:mpeg_fluxo.m2v";
    if (!s_log_host) {
        Log("PS2ENGINE:MPEGFLUXO SKIP sem o host: do PC para gravar o clipe (rodando pelo disco)");
        return;
    }
    int fd = open(cam, O_WRONLY | O_CREAT | O_TRUNC), gravou = 0;
    if (fd >= 0) {
        gravou = write(fd, mpeg_grande, size_mpeg_grande) == (int)size_mpeg_grande;
        close(fd);
    }
    MpegResultado f;
    int pedacos = 0, esperas = 0, erro = 0;
    ok = gravou && Mpeg_TocarArquivo(cam, 0, 0, frame, z, 0, 1, &pulou, &f);
    Mpeg_FluxoEstado(&pedacos, &esperas, &erro);
    if (ok && f.quadros == g.quadros && f.r == g.r && f.g == g.g && f.b == g.b && f.rf == g.rf && f.fora == 0 && !erro)
        Log("PS2ENGINE:MPEGFLUXO OK %d quadros de %dx%d pelo disco em %d pedacos (%d esperas), as cores iguais as da memoria",
            f.quadros, f.largura, f.altura, pedacos, esperas);
    else Log("PS2ENGINE:MPEGFLUXO FAIL gravou %d, tocou %d: %d quadros (da memoria %d), meio (%d,%d,%d) contra (%d,%d,%d), %d pedacos, erro de leitura %d: %s",
             gravou, ok, f.quadros, g.quadros, f.r, f.g, f.b, g.r, g.g, g.b, pedacos, erro, Mpeg_Erro());
#endif
}

/* SOMTEST: toca o 1º som da tabela no SPU2 (audsrv) e mede, em 60 avos de segundo, até o SPU2 marcar o fim (ENDX). Tem
 * de durar o tempo do som: amostras / taxa, com folga de 6 quadros + 10%. O tempo vem do relógio do EE (cpu_ticks) e não
 * da conta das voltas do laço: no começo do jogo, com o carregamento, uma volta pode levar mais de um VSync, e a conta
 * das voltas fica curta (o disco do Farol, 09/11: 369 voltas para um som de 421 quadros). */
#define TICKS_POR_QUADRO 4915200u /* 294,912 MHz / 60 */
static int s_som_canal = -1, s_som_inicio, s_som_esperado, s_som_estado; /* estado: 0 nada, 1 mandou tocar, 2 tocando, 3 medido */
static u32 s_som_t_ant;
static unsigned long long s_som_ticks; /* somados a cada volta: o cpu_ticks de 32 bits dá a volta em 14,5 s */
static int s_vozes_n = -2; /* o SPU2CHEIO (item 48f): as vozes que o Som_TesteVozesComecar pegou */
static int s_ator_teste = -1; /* o ATORJOGO (item 49f): a entidade de teste com o ator */
static int s_cine_estado; /* o CINEJOGO (item 49h): 0 nada, 1 tocando, 2 acabou, 3 conferido */
static float s_cine_jog[3];
static int s_amb_teste = -1, s_amb_q0, s_amb_feito, s_amb_blocos0; /* o AMBJOGO (item 49j): a zona de teste em volta do jogador */
/* o LUAQUADRO (item 48f): o tempo do quadro() do Lua (do 31 ao 300) e a memória depois do GC */
#define TICKS_POR_US 295u /* o relógio do EE: 294,912 MHz */
#define LUA_LIMITE_US 2000
#define LUA_GC_FOLGA 16384
static u32 s_lua_pior, s_lua_soma;
static int s_lua_n, s_lua_gc0 = -1;

static void IniciarTesteSom(void)
{
    if (g_SonsCount == 0) {
        Log("PS2ENGINE:SOMTEST SKIP o projeto ainda nao tem sons da Producao IA");
        return;
    }
    if (!Som_Iniciar()) {
        Log("PS2ENGINE:SOMTEST FAIL o audsrv nao iniciou (LIBSD/audsrv.irx): %s", Som_Erro());
        return;
    }
    int bytes = 0, n = Som_Carregar(&bytes);
    if (n != g_SonsCount && n != SONS_MAX) {
        Log("PS2ENGINE:SOMTEST FAIL %d de %d som(ns) na RAM do SPU2: %s", n, g_SonsCount, Som_Erro());
        return;
    }
    s_som_canal = Som_Tocar(0, 100);
    if (s_som_canal < 0) {
        Log("PS2ENGINE:SOMTEST FAIL o som 0 nao tocou (%d): %s", s_som_canal, Som_Erro());
        return;
    }
    s_som_esperado = (int)((long long)g_Sons[0].amostras * 60 / g_Sons[0].taxa);
    s_som_estado = 1;
    Log("PS2ENGINE:SOMLOAD OK %d som(ns) na RAM do SPU2 (%d bytes); tocando %s no canal %d", n, bytes, g_Sons[0].nome, s_som_canal);
}

/* O SPU2 só liga a voz (e apaga o ENDX dela) no próximo ciclo depois do "tocar": primeiro espera o som começar e depois
 * mede até o fim, sempre a partir do quadro em que mandou tocar. */
static void AcompanharTesteSom(int quadro)
{
    if (s_som_estado != 1 && s_som_estado != 2) return;
    u32 agora = cpu_ticks();
    if (s_som_inicio == 0) {
        s_som_inicio = quadro;
        s_som_t_ant = agora;
        s_som_ticks = 0;
    }
    s_som_ticks += (u32)(agora - s_som_t_ant);
    s_som_t_ant = agora;
    int dur = (int)(s_som_ticks / TICKS_POR_QUADRO), tocando = Som_Tocando(s_som_canal, 0);
    if (s_som_estado == 1) {
        if (tocando) s_som_estado = 2;
        else if (dur > 30) {
            Log("PS2ENGINE:SOMTEST FAIL o som nao comecou a tocar em %d quadros", dur);
            s_som_estado = 3;
        }
        return;
    }
    if (!tocando) {
        int folga = 6 + s_som_esperado / 10, dif = dur > s_som_esperado ? dur - s_som_esperado : s_som_esperado - dur;
        if (dif <= folga) Log("PS2ENGINE:SOMTEST OK tocou %d quadros (esperado %d, folga %d)", dur, s_som_esperado, folga);
        else Log("PS2ENGINE:SOMTEST FAIL tocou %d quadros (esperado %d, folga %d)", dur, s_som_esperado, folga);
        s_som_estado = 3;
        /* DT-482: o Doppler pela voz, com o som já na RAM do SPU2 e a voz do SOMTEST livre */
        char dm[300];
        int dp_ok = Som_TesteDoppler(dm, sizeof dm);
        Log(dp_ok ? "PS2ENGINE:DOPPLERTEST OK %s" : "PS2ENGINE:DOPPLERTEST FAIL %s", dm);
    } else if (dur > s_som_esperado * 2 + 120) {
        Log("PS2ENGINE:SOMTEST FAIL o som nao terminou em %d quadros (esperado %d)", dur, s_som_esperado);
        s_som_estado = 3;
    }
}

/* CARTAOTEST: grava um save de teste no memory card da porta 0, lê de volta e compara byte a byte (com a soma de
 * conferência), apaga e confere que sumiu. Depois a prova com o Studio (o leitor de cartão próprio, Ps2Cartao.cs):
 * - CARTAOPC: se o Studio gravou o DOPC.SAV (700 bytes i*13+5) no cartão antes, o jogo tem de ler igual; senão SKIP;
 * - o jogo deixa o PROVA.SAV (1000 bytes i*7+3) no cartão, para o Studio ler depois e conferir. */
static void TesteCartao(void)
{
    static unsigned char gravado[1000], lido[CARTAO_MAX];
    if (!Cartao_Iniciar()) {
        Log("PS2ENGINE:CARTAOTEST FAIL MCMAN/MCSERV/mcInit nao iniciaram");
        return;
    }
    int livre = Cartao_Livre();
    if (livre < 0) {
        Log("PS2ENGINE:CARTAOTEST FAIL sem memory card de PS2 formatado na porta 0 (%d)", livre);
        return;
    }
    for (int i = 0; i < (int)sizeof gravado; i++) gravado[i] = (unsigned char)(i * 7 + 3);
    int g = Cartao_Salvar("TESTE.SAV", gravado, (int)sizeof gravado);
    int l = g == (int)sizeof gravado ? Cartao_Carregar("TESTE.SAV", lido, (int)sizeof lido) : g;
    int igual = l == (int)sizeof gravado && memcmp(gravado, lido, sizeof gravado) == 0;
    int apagou = Cartao_Apagar("TESTE.SAV");
    int sumiu = Cartao_Carregar("TESTE.SAV", lido, (int)sizeof lido) == CARTAO_NAO_EXISTE;
    if (igual && apagou == 0 && sumiu) Log("PS2ENGINE:CARTAOTEST OK gravou e leu %d bytes iguais (soma FNV), apagou; %d KB livres", g, livre);
    else Log("PS2ENGINE:CARTAOTEST FAIL gravou %d, livre %d KB; leu %d, igual %d, apagou %d, sumiu %d", g, livre, l, igual, apagou, sumiu);

    int pc = Cartao_Carregar("DOPC.SAV", lido, (int)sizeof lido);
    if (pc == CARTAO_NAO_EXISTE) Log("PS2ENGINE:CARTAOPC SKIP o Studio nao gravou o DOPC.SAV neste cartao");
    else {
        int certo = pc == 700;
        for (int i = 0; certo && i < 700; i++) certo = lido[i] == (unsigned char)(i * 13 + 5);
        if (certo) Log("PS2ENGINE:CARTAOPC OK leu o save que o Studio gravou (700 bytes)");
        else Log("PS2ENGINE:CARTAOPC FAIL o DOPC.SAV do Studio veio errado (%d)", pc);
    }
    int prova = Cartao_Salvar("PROVA.SAV", gravado, (int)sizeof gravado);
    if (prova != (int)sizeof gravado) Log("PS2ENGINE:CARTAOTEST FAIL nao gravou o PROVA.SAV (%d)", prova);
}

/* CARTAOABTEST (P32, 12/11/2026): o save à prova de desligamento. A 1ª gravação vai para a cópia A e a 2ª para a B; a B
 * é estragada como uma gravação interrompida (o arquivo com lixo); a carga volta a A e avisa; a gravação seguinte vai
 * para a B estragada e a carga fica com ela, sem aviso; apagar leva as duas. Roda depois dos testes de tela do texto:
 * logo depois do CARTAOTEST, na montagem de tela de 16 bits com o UCAB e o recorte na VU1, o DIALOGOTELA e o
 * CREDITOSTELA falhavam no Play! (a causa não foi achada: ver a DT-459 em docs/DIVIDAS_TECNICAS.md). */
static void TesteCartaoAB(void)
{
    if (Cartao_Livre() < 0) {
        Log("PS2ENGINE:CARTAOABTEST FAIL sem memory card de PS2 formatado na porta 0");
        return;
    }
    unsigned char ab[16], v[16];
    Cartao_Apagar("TESTEAB.SAV");
        memset(ab, 11, sizeof ab);
        int a1 = Cartao_Salvar("TESTEAB.SAV", ab, (int)sizeof ab);
        memset(ab, 22, sizeof ab);
        int a2 = Cartao_Salvar("TESTEAB.SAV", ab, (int)sizeof ab);
        int l2 = Cartao_Carregar("TESTEAB.SAV", v, (int)sizeof v);
        int nova = l2 == (int)sizeof v && v[0] == 22 && !Cartao_CopiaRecuperada();
        int e = Cartao_GravarTexto("TESTEAB.SAVB", "PS2S interrompido no meio", 25);
        int l3 = Cartao_Carregar("TESTEAB.SAV", v, (int)sizeof v);
        int voltou = l3 == (int)sizeof v && v[0] == 11 && Cartao_CopiaRecuperada();
        memset(ab, 33, sizeof ab);
        int a3 = Cartao_Salvar("TESTEAB.SAV", ab, (int)sizeof ab);
        int l4 = Cartao_Carregar("TESTEAB.SAV", v, (int)sizeof v);
        int refeito = l4 == (int)sizeof v && v[0] == 33 && !Cartao_CopiaRecuperada();
        int apagou_ab = Cartao_Apagar("TESTEAB.SAV");
        int sumiu_ab = Cartao_Carregar("TESTEAB.SAV", v, (int)sizeof v) == CARTAO_NAO_EXISTE;
        if (a1 == 16 && a2 == 16 && e == 25 && nova && voltou && a3 == 16 && refeito && apagou_ab == 0 && sumiu_ab)
            Log("PS2ENGINE:CARTAOABTEST OK a copia interrompida volta a anterior com o aviso; a gravacao seguinte refaz a copia");
        else
            Log("PS2ENGINE:CARTAOABTEST FAIL salvar %d,%d,%d estragar %d nova %d voltou %d refeito %d apagou %d sumiu %d", a1, a2, a3, e, nova,
                voltou, refeito, apagou_ab, sumiu_ab);
}

/* TEXTOTEST: o texto de teste em amarelo puro (a cor do atlas x 128,128,0) por cima do 3D; o jogo lê a faixa da tela
 * de volta da VRAM e conta os pixels amarelos exatos, que têm de ser os pixels de cor cheia que o Studio contou no atlas */
#define TEXTO_TESTE_X 40
#define TEXTO_TESTE_Y 64

static void TesteTexto(framebuffer_t *frame)
{
    int amarelos = 0;
    /* uma linha inteira acima e abaixo: o til e o acento sobem acima da linha (na fonte de 10 px o "ã" acende a linha
     * 63 com o texto em 64; antes a faixa começava em 64 e faltavam 54 pixels, DT-100) */
    int y0 = TEXTO_TESTE_Y - g_FonteLinha, y1 = TEXTO_TESTE_Y + 2 * g_FonteLinha + FAIXA;
    if (y0 < 0) y0 = 0;
    y0 = y0 / FAIXA * FAIXA;
    if (y1 > TELA_A) y1 = TELA_A;
    for (int y = y0; y < y1; y += FAIXA) {
        Tela_Ler(frame, s_faixa, 0, y, TELA_L, FAIXA);
        for (int i = 0; i < TELA_L * FAIXA; i++) {
            if ((s_faixa[i] & 0xFFFFFF) == 0x00FFFF) amarelos++; /* bytes R, G, B: 255, 255, 0 */
        }
    }
    if (amarelos == g_TextoTestePixels)
        Log("PS2ENGINE:TEXTOTEST OK \"%s\" acendeu %d pixels amarelos, os mesmos do atlas", g_TextoTeste, amarelos);
    else Log("PS2ENGINE:TEXTOTEST FAIL \"%s\" acendeu %d pixels amarelos; o atlas tem %d", g_TextoTeste, amarelos, g_TextoTestePixels);
}

/* SAVEICONE: o save sem travar (Cartao_SalvarComecar + um Cartao_Passo por quadro) começa no quadro 140, com o jogo
 * rodando; quando acaba, o jogo lê de volta o save (os mesmos bytes), o icon.sys (o "PS2D" e o título do icone_ia.c) e
 * o JOGO.ICN (igual ao g_IconeIcn) e apaga o save de teste. Mede em quantos quadros acabou e o quadro mais lento. */
#define SAVE_TESTE 2000
static int s_sv_estado, s_sv_quadros;
static u32 s_sv_antes, s_sv_pior;
static unsigned char s_sv_dados[SAVE_TESTE], s_sv_lido[SAVE_TESTE];
static unsigned char s_sv_icone[96 * 1024] __attribute__((aligned(64))); /* o maior .icn: 1800 vértices, 76 KB */

static void TesteSaveIcone(int quadro)
{
    if (s_sv_estado == 0 && quadro == 140) {
        for (int i = 0; i < SAVE_TESTE; i++) s_sv_dados[i] = (unsigned char)(i * 7 + 3);
        int c = Cartao_SalvarComecar("ASYNC.SAV", s_sv_dados, SAVE_TESTE);
        if (c == CARTAO_SEM_CARTAO) {
            Log("PS2ENGINE:SAVEICONE SKIP sem cartao de memoria pronto na porta 1");
            s_sv_estado = 2;
            return;
        }
        if (c < 0) {
            Log("PS2ENGINE:SAVEICONE FAIL o save sem travar nao comecou (%d)", c);
            s_sv_estado = 2;
            return;
        }
        s_sv_estado = 1;
        s_sv_antes = cpu_ticks();
        return;
    }
    if (s_sv_estado != 1) return;
    u32 agora = cpu_ticks();
    if (agora - s_sv_antes > s_sv_pior) s_sv_pior = agora - s_sv_antes;
    s_sv_antes = agora;
    s_sv_quadros++;
    int r = Cartao_Passo();
    if (r == CARTAO_OCUPADO && s_sv_quadros < 600) return;
    s_sv_estado = 2;
    int lido = r == SAVE_TESTE ? Cartao_Carregar("ASYNC.SAV", s_sv_lido, SAVE_TESTE) : r;
    int igual = lido == SAVE_TESTE && memcmp(s_sv_lido, s_sv_dados, SAVE_TESTE) == 0;
    int sys = Cartao_LerArquivo("icon.sys", s_sv_icone, (int)sizeof s_sv_icone);
    int sys_ok = sys == 964 && memcmp(s_sv_icone, "PS2D", 4) == 0 && memcmp(s_sv_icone + 0xC0, g_IconeTitulo, 68) == 0;
    int icn = Cartao_LerArquivo(CARTAO_ICONE, s_sv_icone, (int)sizeof s_sv_icone);
    int icn_ok = icn == g_IconeIcnTam && memcmp(s_sv_icone, g_IconeIcn, (size_t)g_IconeIcnTam) == 0;
    /* o ícone de apagar (item 40d): o APAGAR.ICN igual ao do icone_ia.c e o nome dele no icon.sys; sem ele, o JOGO.ICN */
    int del = 0, del_ok = 1;
    if (g_IconeApagarTam > 0) {
        del = Cartao_LerArquivo(CARTAO_ICONE_APAGAR, s_sv_icone, (int)sizeof s_sv_icone);
        del_ok = del == g_IconeApagarTam && memcmp(s_sv_icone, g_IconeApagar, (size_t)g_IconeApagarTam) == 0;
    }
    if (Cartao_LerArquivo("icon.sys", s_sv_icone, (int)sizeof s_sv_icone) == 964)
        del_ok &= strcmp((const char *)(s_sv_icone + 0x184), /* o campo do ícone de apagar no icon.sys (o título em 0xC0) */ g_IconeApagarTam > 0 ? CARTAO_ICONE_APAGAR : CARTAO_ICONE) == 0;
    else del_ok = 0;
    icn_ok &= del_ok;
    Cartao_Apagar("ASYNC.SAV");
    int pior_ms10 = (int)((u64)s_sv_pior * 10000u / 294912000u);
    int ok = igual && sys_ok && icn_ok;
    Log(ok ? "PS2ENGINE:SAVEICONE OK save de %d bytes em %d quadros sem travar (o quadro mais lento %d.%d ms); icon.sys (%d bytes) e %s (%d bytes) no cartao; ao apagar: %s (%d bytes)"
           : "PS2ENGINE:SAVEICONE FAIL save de %d bytes em %d quadros (o mais lento %d.%d ms); icon.sys %d bytes, %s %d bytes; ao apagar: %s %d bytes (resultado %d, igual %d)",
        ok ? SAVE_TESTE : lido, s_sv_quadros, pior_ms10 / 10, pior_ms10 % 10, sys, CARTAO_ICONE, icn, g_IconeApagarTam > 0 ? CARTAO_ICONE_APAGAR : CARTAO_ICONE, del, ok ? 0 : r, ok ? 0 : igual);
}

/* CONSOLE: o rom0:ROMVER da BIOS (o psdevwiki: 4 algarismos da versão, a letra da região, C = console ou D = de
 * desenvolvimento, e a data AAAAMMDD). No PS2 do usuário (SCPH-90001) é a 2.30, região A. Sem o arquivo (o Play! tem uma
 * BIOS própria), SKIP. A linha também vai para o painel da ISO de teste. */
char g_RomVer[32];

static void TesteConsole(void)
{
    int fd = open("rom0:ROMVER", O_RDONLY);
    int n = fd >= 0 ? (int)read(fd, g_RomVer, sizeof g_RomVer - 1) : -1;
    if (fd >= 0) close(fd);
    if (n < 14) {
        g_RomVer[0] = 0;
        Log("PS2ENGINE:CONSOLE SKIP sem o rom0:ROMVER (BIOS do emulador)");
        return;
    }
    g_RomVer[n] = 0;
    for (int i = 0; i < n; i++)
        if (g_RomVer[i] == '\n' || g_RomVer[i] == '\r') g_RomVer[i] = 0;
    const char *reg;
    switch (g_RomVer[4]) {
    case 'J': reg = "Japao"; break;
    case 'A': reg = "America"; break;
    case 'E': reg = "Europa"; break;
    case 'H': reg = "Asia"; break;
    case 'C': reg = "China"; break;
    default: reg = "outra"; break;
    }
    Log("PS2ENGINE:CONSOLE OK BIOS %c.%c%c, regiao %c (%s), %s, %.4s-%.2s-%.2s (ROMVER %s)", g_RomVer[1], g_RomVer[2], g_RomVer[3], g_RomVer[4], reg,
        g_RomVer[5] == 'C' ? "console" : (g_RomVer[5] == 'D' ? "desenvolvimento" : "outro"), g_RomVer + 6, g_RomVer + 10, g_RomVer + 12, g_RomVer);
}

/* DISCOTEST: quando o jogo deu boot pelo disco (ps1cli ps2 iso), lê o arquivo de teste que o Ps2Iso grava em ASSETS e
 * confere todos os bytes pela mesma fórmula (Ps2Iso.ByteTeste), o tamanho e o erro de um arquivo que não existe; de
 * fora do disco (host:), SKIP */
#define DISCO_TESTE "ASSETS/TESTE.BIN"
#define DISCO_TESTE_TAMANHO 300000 /* Ps2Iso.TamanhoTeste */

/* 1 = os arquivos do jogo existem: o boot pelo disco ou (o build do disco fora dele, item 55 E6) a pasta do ELF */
static int TemDados(const char *origem) { return Disco_NoDisco(origem) || Disco_NaPasta(); }

static void TesteDisco(const char *origem)
{
    if (!TemDados(origem)) {
        Log("PS2ENGINE:DISCOTEST SKIP o jogo nao veio do disco (%s)", origem);
        return;
    }
    _Static_assert(DISCO_TESTE_TAMANHO <= MAPA_RASCUNHO, "o rascunho da arena guarda o TESTE.BIN");
    unsigned char *buf = Mapa_Rascunho();
    int tam = Disco_Tamanho(DISCO_TESTE), lido = Disco_Ler(DISCO_TESTE, buf, DISCO_TESTE_TAMANHO), erros = 0;
    for (int k = 0; k < lido; k++) {
        if (buf[k] != (unsigned char)((k * 31 + 7) ^ (k >> 8))) erros++;
    }
    int falta = Disco_Ler("ASSETS/NAOEXIST.BIN", buf, DISCO_TESTE_TAMANHO);
    if (tam == DISCO_TESTE_TAMANHO && lido == DISCO_TESTE_TAMANHO && erros == 0 && falta == DISCO_ERRO_ABRIR)
        Log("PS2ENGINE:DISCOTEST OK leu %d bytes de %s%s, todos certos; arquivo que nao existe = %d", lido, Disco_Raiz(), DISCO_TESTE, falta);
    else Log("PS2ENGINE:DISCOTEST FAIL tamanho %d, leu %d de %d, %d bytes errados, arquivo que nao existe = %d", tam, lido, DISCO_TESTE_TAMANHO, erros, falta);
#ifdef PS2_ASSETS_DISCO
    /* LEITURATEST (F25): o mesmo arquivo pelo fileXio sem esperar, com o laço seguindo */
    char lm[256];
    int l_ok = Leitura_Teste(DISCO_TESTE, buf, DISCO_TESTE_TAMANHO, lm, sizeof lm);
    Log(l_ok ? "PS2ENGINE:LEITURATEST OK %s" : "PS2ENGINE:LEITURATEST FAIL %s", lm);
#endif
}

/* JOGADORTEST: o roteiro fixo numa arena de teste (só o cubo de 2 m e uma caixa baixa de 0,5 m, sem os objetos do
 * projeto), passo a passo como no jogo. O jogo registra a posição nos pontos do roteiro (o gate refaz as mesmas contas
 * em Python e compara) e confere o que dá para saber de cabeça: para encostado no cubo, anda 3 m em 1 s, sobe na
 * caixa pulando e o pulo passa de 0,75 m. */
static const Caixa s_arena[2] = {
    { { -1.0f, 0.0f, -1.0f }, { 1.0f, 2.0f, 1.0f }, 0 },   /* o cubo */
    { { 1.5f, 0.0f, -3.0f }, { 3.0f, 0.5f, -2.0f }, 0 },   /* a caixa baixa (F22: de x 1,5; com o corpo em círculo, a de x 1,8 era contornada em x 1,7) */
};

static void TesteJogador(void)
{
    /* o roteiro: até o quadro, a direção (dx, dz) e se aperta o pulo */
    static const struct { int ate; float dx, dz; int pular; } rot[] = {
        { 90, 1, 0, 0 }, { 150, 0, 1, 0 }, { 210, 1, 0, 0 }, { 270, 0, -1, 0 }, { 330, 0, -1, 0 }, { 331, 0, -1, 1 },
        { 345, 0, -1, 0 }, { 390, 0, 0, 0 }, { 450, 0, -1, 0 },
    };
    Jogador j;
    Jogador_Iniciar(&j, -3.0f, 0.0f, 0.5f);
    float pico = 0.0f, vel_jogo = Jogador_Velocidade(-1.0f), degrau_jogo = Jogador_Degrau(-1.0f);
    int na_caixa = 0, k = 0, erros = 0;
    Jogador_Velocidade(JOG_VELOCIDADE); /* o gate conta com os 3 m/s (o jogo pode ter trocado pelo ps2.velocidade) */
    Jogador_Degrau(0.0f); /* e sem o degrau (R3): a caixa de 0,5 m é subida pulando, como na conta do gate */
    for (int q = 1; q <= 450; q++) {
        while (q > rot[k].ate) k++;
        Jogador_Passo(&j, s_arena, 2, rot[k].dx, rot[k].dz, rot[k].pular);
        if (q > 330 && j.y > pico) pico = j.y;
        if (j.no_chao && j.y > 0.49f) na_caixa = 1;
        if (q == 90 || q == 150 || q == 210 || q == 270 || q == 330 || q == 345 || q == 390 || q == 450)
            Log("PS2ENGINE:JOGADOR q=%d x=%.4f y=%.4f z=%.4f chao=%d", q, (double)j.x, (double)j.y, (double)j.z, j.no_chao);
        if (q == 90 && fabsf(j.x + 1.3f) > 1e-4f) erros |= 1;   /* encostado no cubo */
        if (q == 150 && fabsf(j.z - 3.5f) > 1e-3f) erros |= 2;  /* 3 m em 1 s */
        if (q == 330 && fabsf(j.z + 1.7f) > 1e-4f) erros |= 4;  /* encostado na caixa baixa */
    }
    if (pico < 0.75f) erros |= 8; /* o passo discreto (a velocidade antes da posição) dá 0,783 m; a conta contínua, 0,816 */
    if (!na_caixa) erros |= 16;
    if (!j.no_chao || fabsf(j.y) > 1e-4f) erros |= 32;         /* caiu da caixa de volta no chão */
    Jogador_Velocidade(vel_jogo);
    Jogador_Degrau(degrau_jogo);
    if (erros) Log("PS2ENGINE:JOGADORTEST FAIL erros=%d pico=%.4f na_caixa=%d", erros, (double)pico, na_caixa);
    else Log("PS2ENGINE:JOGADORTEST OK encostou no cubo e na caixa, subiu nela pulando (pico %.4f m) e caiu do outro lado", (double)pico);

    /* DEGRAUTEST (R3, 10/11): o degrau subido andando, com a escada, o degrau desligado e o teto baixo (jogador.c) */
    char msg[320];
    if (Jogador_TesteDegrau(msg, (int)sizeof msg)) Log("PS2ENGINE:DEGRAUTEST OK %s", msg);
    else Log("PS2ENGINE:DEGRAUTEST FAIL %s", msg);
    /* QUINATEST (F22): o corpo em círculo contorna a quina, desliza na parede e sai da caixa pelo lado mais perto */
    if (Jogador_TesteQuina(msg, (int)sizeof msg)) Log("PS2ENGINE:QUINATEST OK %s", msg);
    else Log("PS2ENGINE:QUINATEST FAIL %s", msg);
    /* RAMPATEST (MJ5): a rampa sobe e desce andando, sem saltos, e a lateral dela barra */
    if (Jogador_TesteRampa(msg, (int)sizeof msg)) Log("PS2ENGINE:RAMPATEST OK %s", msg);
    else Log("PS2ENGINE:RAMPATEST FAIL %s", msg);
    /* FANTASMATEST (F62): a fita de posições do fantasma do contra o tempo */
    if (Fantasma_Teste(msg, (int)sizeof msg)) Log("PS2ENGINE:FANTASMATEST OK %s", msg);
    else Log("PS2ENGINE:FANTASMATEST FAIL %s", msg);
    /* FANTASMATVTEST (F63): a câmera de TV do replay (a mais perto e o ângulo pela distância) */
    if (Fantasma_TesteTv(msg, (int)sizeof msg)) Log("PS2ENGINE:FANTASMATVTEST OK %s", msg);
    else Log("PS2ENGINE:FANTASMATVTEST FAIL %s", msg);
    /* PEDACOSTEST (F59): os pedaços dos objetos que quebram (o quique, o dormir, o vidro e o limite de 96) */
    if (Pedacos_Teste(msg, (int)sizeof msg)) Log("PS2ENGINE:PEDACOSTEST OK %s", msg);
    else Log("PS2ENGINE:PEDACOSTEST FAIL %s", msg);
}

/* RECORTETEST: o recorte (recorte.c) com a matriz identidade (a posição é a coordenada de recorte, w = 1), em casos
 * que dá para fazer de cabeça: dentro sai igual; um vértice passando de x = 0,99 vira 2 triângulos e a cor no corte é a
 * mistura certa; dois vértices fora viram 1; tudo fora some; e nenhum vértice de saída passa do limite. */
static int Pixel(int v) { return v & 0xFFFF; } /* X em 12.4 sem sinal */

static void TesteRecorte(void)
{
    static xyz_t xyz[32] __attribute__((aligned(16)));
    static color_t rgba[32] __attribute__((aligned(16)));
    MATRIX id;
    matrix_unit(id);
    VECTOR cor[3] = { { 1, 0, 0, 1 }, { 0, 1, 0, 1 }, { 0, 0, 1, 1 } };
    int erros = 0, n[4];
    /* 1: dentro */
    VECTOR t1[3] = { { -0.5f, -0.5f, 0, 1 }, { 0.5f, -0.5f, 0, 1 }, { 0, 0.5f, 0, 1 } };
    /* 2: C passa de x = 0,99 (1,5): o lado BC corta em t = (0,99 - 0,5) / (1,5 - 0,5) = 0,49 */
    VECTOR t2[3] = { { -0.5f, -0.5f, 0, 1 }, { 0.5f, -0.5f, 0, 1 }, { 1.5f, 0.5f, 0, 1 } };
    /* 3: B e C fora pela direita */
    VECTOR t3[3] = { { -0.5f, 0, 0, 1 }, { 2, -0.5f, 0, 1 }, { 2, 0.5f, 0, 1 } };
    /* 4: tudo fora pelo plano próximo (z > w) */
    VECTOR t4[3] = { { 0, 0, 2, 1 }, { 0.5f, 0, 3, 1 }, { 0, 0.5f, 2, 1 } };
    VECTOR *casos[4] = { t1, t2, t3, t4 };
    int k2 = -1;
    for (int c = 0; c < 4; c++) {
        Saida s = { xyz, rgba, 0, 0, 32, 0, 0 };
        n[c] = Recorte_Triangulos(casos[c], cor, 0, 3, id, &s);
        for (int i = 0; i < s.n; i++) {
            int x = Pixel(xyz[i].x), y = Pixel(xyz[i].y);
            /* 0,99 de -1..1 em 12.4: de 327 a 65208 */
            if (x < 320 || x > 65216 || y < 320 || y > 65216) erros |= 1;
        }
        if (c == 1) {
            /* o vértice do corte em BC: x = 0,99 -> (0,99 + 1) * 32768 = 65208; a cor (0, 0,51, 0,49) * 128 */
            for (int i = 0; i < s.n; i++) {
                if (Pixel(xyz[i].x) >= 65200 && rgba[i].b > 0 && rgba[i].g > 0) k2 = i;
            }
            if (k2 < 0 || rgba[k2].r != 0 || rgba[k2].g < 64 || rgba[k2].g > 66 || rgba[k2].b < 61 || rgba[k2].b > 63) erros |= 2;
        }
    }
    if (n[0] != 3 || n[1] != 6 || n[2] != 3 || n[3] != 0) erros |= 4;
    if (erros) Log("PS2ENGINE:RECORTETEST FAIL erros=%d vertices %d %d %d %d", erros, n[0], n[1], n[2], n[3]);
    else Log("PS2ENGINE:RECORTETEST OK dentro=%d corte de 1 vertice=%d de 2=%d fora=%d; cor no corte (%d,%d,%d)", n[0], n[1], n[2], n[3],
             rgba[k2].r, rgba[k2].g, rgba[k2].b);
}

/* PACOTETEST: no build do disco (PS2_ASSETS_DISCO), os objetos e os sons vêm do ASSETS/PACOTE.BIN: o jogo lê, confere a
 * assinatura, o tamanho, a soma FNV-1a e cada bloco, e passa a usar o pacote (o MODELTEST, o TEXTEST e o SOMTEST depois
 * usam o que veio dele). No build normal os assets estão no ELF: SKIP. */
static void TestePacote(const char *origem)
{
#ifdef PS2_ASSETS_DISCO
    if (!TemDados(origem)) {
        Log("PS2ENGINE:PACOTETEST FAIL o build do disco precisa dar boot pelo disco ou de uma pasta com o ASSETS/PACOTE.BIN (%s)", origem);
        return;
    }
    if (Disco_NaPasta()) {
        /* E6: no pendrive, a pilha USB de armazenamento se o loader não deixou uma */
        int ok = Disco_PrepararPasta("ASSETS/PACOTE.BIN");
        char c[200];
        Disco_Caminho(c, sizeof c, "ASSETS/PACOTE.BIN");
        Log(ok ? "PS2ENGINE:PASTALIDA OK o pacote abre na pasta do ELF: %s%s" : "PS2ENGINE:PASTALIDA FAIL %s%s", c, ok ? "" : Disco_ErroUsb());
        if (!ok) return;
    }
    if (!Pacote_Carregar("ASSETS/PACOTE.BIN")) Log("PS2ENGINE:PACOTETEST FAIL %s", Pacote_Erro());
    else {
        int ver, ent, comp, arr, reais;
        Pacote_Info(&ver, &ent, &comp, &arr, &reais);
        /* o diretório: cada objeto e cada som achados pelo nome (a busca binária pela chave FNV-1a) */
        int achados = 0;
        for (int i = 0; i < g_ModelosCount; i++) achados += Pacote_Achar(1, g_Modelos[i].nome) == i;
        for (int i = 0; i < g_SonsCount; i++) achados += Pacote_Achar(2, g_Sons[i].nome) == i;
        Log("PS2ENGINE:PACOTETEST OK %d objeto(s) e %d som(ns) do disco (%d bytes, soma conferida); versao %d: %d entradas em setores de 2048, %d em LZ4 "
            "(%d bytes descomprimidos), %d textura(s) arrumada(s) para o GS, %d de %d achadas pelo nome; personagem do pacote: %d vertices, %d ossos",
            g_ModelosCount, g_SonsCount, Pacote_Bytes(), ver, ent, comp, reais, arr, achados, g_ModelosCount + g_SonsCount,
            Pacote_TemPersonagem() ? g_PersIa.verts : 0, Pacote_TemPersonagem() ? g_PersIa.ossos : 0);
    }
#else
    (void)origem;
    Log("PS2ENGINE:PACOTETEST SKIP os assets estao embutidos no ELF");
#endif
}

/* ------------------------------------------------------------------ o laço */

#ifndef PS2_DESENHO_PS2GL
/* L3 + R3 (DT-103): cada host:texN.bin presente e o host:vu1.bin, se mudaram desde a última vez (a soma dos bytes) */
#ifndef PS2_ENTREGA
/* F4 (28/11/2026): a recarga sozinha. O ps1cli ps2 recarregar --vigiar grava o que mudou e soma 1 no número do
 * host:recarga.marca; a cada 2 s o jogo lê o número e, quando muda, recarrega como o L3 + R3. O 1º número visto é só
 * a base (a marca de uma vigia de antes não recarrega no boot). O open do host: fica fora da conta do malloc (F2). */
static int RecargaMarcada(int quadro)
{
    static int ultimo = -1;
    if (!s_log_host || quadro % 120 != 0) return 0;
    char t[16] = "";
    int mc = MallocConta_Pausar();
    int fd = open("host:recarga.marca", O_RDONLY);
    if (fd >= 0) {
        read(fd, t, sizeof t - 1);
        close(fd);
    }
    MallocConta_Voltar(mc);
    if (fd < 0) return 0;
    int n = atoi(t), mudou = ultimo >= 0 && n != ultimo;
    ultimo = n;
    return mudou;
}
#else
#define RecargaMarcada(q) 0
#endif

static void RecarregarDoHost(char *aviso, int max)
{
    Quadro_Esperar(); /* DT-303: as texturas da RAM e o microprograma mudam; a cadeia em voo ainda lê as de agora */
    static u32 soma_tex[MODELOS_MAX];
    unsigned char *buf = Mapa_Rascunho(); /* (o rascunho da arena: nada no bss) */
    char arq[32], m[200];
    for (int k = 0; k < g_ModelosCount && k < MODELOS_MAX; k++) {
        snprintf(arq, sizeof arq, "host:tex%d.bin", k);
        int n = Disco_LerArquivo(arq, buf, MAPA_RASCUNHO);
        if (n <= 0) continue;
        u32 h = 2166136261u;
        for (int i = 0; i < n; i++) h = (h ^ buf[i]) * 16777619u;
        if (h == soma_tex[k]) continue;
        soma_tex[k] = h;
        int ok = Mundo_RecarregarTextura(buf, n, m, sizeof m);
        if (ok) Log("PS2ENGINE:RECARGA OK %s", m);
        else Log("PS2ENGINE:RECARGA FALHOU %s: %s", arq, m);
        snprintf(aviso, (size_t)max, "%s", m);
    }
#ifdef PS2_DESENHO_VU1
    static u32 soma_vu1;
    int n = Disco_LerArquivo("host:vu1.bin", buf, 16384);
    if (n > 0) {
        u32 h = 2166136261u;
        for (int i = 0; i < n; i++) h = (h ^ buf[i]) * 16777619u;
        if (h != soma_vu1) {
            soma_vu1 = h;
            int ok = Vu1_Recarregar(buf, (u32)n, m, sizeof m);
            Log(ok ? "PS2ENGINE:RECARGA OK %s" : "PS2ENGINE:RECARGA FALHOU host:vu1.bin: %s", m);
            snprintf(aviso, (size_t)max, "%s", m);
        }
    }
#endif
}
#else
#define RecargaMarcada(q) 0 /* o ps2gl não recarrega a textura nem a VU1 */
#endif
/* POSEVIVO (a pose ao vivo do celular, pose_ao_vivo.h; só nos builds de teste): grava no host: um arquivo de pose
 * como o Studio grava e confere o leitor (a pose nova, a mesma sequência, o cabeçalho e o tamanho errados, o arquivo que
 * não existe, a pose parada há 3 s), o tempo de uma leitura (tem de caber em 1/4 de quadro, 4,1 ms: ela acontece a cada
 * 4 quadros) e, com o personagem importado, que ele segue a pose no lugar do clipe (a pose "parado" levada 0,30 m em X). */
static void TestePoseAoVivo(void)
{
#ifdef PS2_FPS
    if (!s_log_host) {
        Log("PS2ENGINE:POSEVIVO SKIP sem o host: do PC (rodando pelo disco ou sem o ps2link)");
        return;
    }
    const char *arq = "host:pose_vivo_teste.bin";
    int imp = Personagem_Importado(), n = imp ? g_PersIa.ossos : 25;
    if (n > POSEVIVO_MAX_OSSOS) n = POSEVIVO_MAX_OSSOS;
    static unsigned char b[POSEVIVO_CABECALHO + POSEVIVO_MAX_OSSOS * 48 + 48] __attribute__((aligned(16)));
    static float m[POSEVIVO_MAX_OSSOS][12] __attribute__((aligned(16)));
    for (int o = 0; o < n; o++) {
        if (imp) {
            const PersIaClipe *cl = &g_PersIa.clipes[g_PersIa.parado >= 0 ? g_PersIa.parado : 0];
            memcpy(m[o], g_PersIa.mat + (cl->inicio + o) * 12, 48);
        } else {
            memset(m[o], 0, 48);
            m[o][0] = m[o][5] = m[o][10] = 1.0f;
            m[o][7] = 0.1f * (float)o;
        }
        m[o][3] += 0.30f;
    }
    /* grava: o cabeçalho (a versão, a sequência, os ossos e o tempo) e as matrizes; extra = bytes a mais no fim */
    int g_ok = 1;
    for (int caso = 0; caso < 4; caso++) {
        int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC);
        if (fd < 0) {
            Log("PS2ENGINE:POSEVIVO FAIL nao consegui gravar %s", arq);
            return;
        }
        int seq = caso == 1 ? 8 : 7, vers = 1, tam = POSEVIVO_CABECALHO + n * 48;
        float t = 1.5f;
        memset(b, 0, sizeof b);
        memcpy(b, caso == 2 ? "POSX" : "POSV", 4);
        memcpy(b + 4, &vers, 4);
        memcpy(b + 8, &seq, 4);
        memcpy(b + 12, &n, 4);
        memcpy(b + 16, &t, 4);
        memcpy(b + POSEVIVO_CABECALHO, m, (size_t)n * 48u);
        if (caso == 3) tam += 48; /* um osso a mais do que o cabeçalho diz */
        g_ok &= write(fd, b, (size_t)tam) == tam;
        close(fd);
        if (caso == 0) {
            PoseAoVivo_Zerar();
            int r1 = PoseAoVivo_Ler(arq), r2 = PoseAoVivo_Ler(arq);
            g_ok &= r1 == 1 && r2 == 0 && PoseAoVivo_Ossos() == n;
        } else if (caso == 1) g_ok &= PoseAoVivo_Ler(arq) == 1;
        else if (caso == 2) g_ok &= PoseAoVivo_Ler(arq) == -2;
        else g_ok &= PoseAoVivo_Ler(arq) == -3;
    }
    int r_falta = PoseAoVivo_Ler("host:pose_vivo_nao_existe.bin");
    g_ok &= r_falta == -1;
    /* o tempo: 20 leituras do arquivo certo (o caso 0 de novo) */
    {
        int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC);
        int seq = 9, vers = 1, tam = POSEVIVO_CABECALHO + n * 48;
        memcpy(b, "POSV", 4);
        memcpy(b + 4, &vers, 4);
        memcpy(b + 8, &seq, 4);
        if (fd >= 0) {
            write(fd, b, (size_t)tam);
            close(fd);
        }
    }
    u32 pior = 0, soma = 0;
    for (int k = 0; k < 20; k++) {
        u32 t0 = cpu_ticks();
        g_ok &= PoseAoVivo_Ler(arq) >= 0;
        u32 d = cpu_ticks() - t0;
        soma += d;
        if (d > pior) pior = d;
    }
    int pior_us = (int)(pior / 295u), media_us = (int)(soma / 20u / 295u);
    /* a matriz que o leitor pôs nos ossos é a do arquivo */
    static float ossos[POSEVIVO_MAX_OSSOS][12] __attribute__((aligned(16)));
    int ap = PoseAoVivo_Aplicar(ossos, n), igual = ap && memcmp(ossos, m, (size_t)n * 48u) == 0;
    int outro_n = PoseAoVivo_Aplicar(ossos, n + 1); /* o personagem com outro número de ossos: não pega */
    char seg[200] = "sem personagem importado: o leitor e a mistura";
    int seg_ok = 1;
    if (imp) {
        VECTOR *pos = s_pos_teste;
        Personagem p;
        float mn[3], mx[3], an[3], ax[3];
        Personagem_Iniciar(&p);
        p.yaw = 0.0f;
        Personagem_Pose(&p, pos, mn, mx); /* com a pose ao vivo valendo */
        PoseAoVivo_Zerar();
        Personagem_Iniciar(&p);
        p.yaw = 0.0f;
        Personagem_Pose(&p, pos, an, ax); /* o clipe de novo */
        float dx = (mn[0] + mx[0]) * 0.5f - (an[0] + ax[0]) * 0.5f;
        seg_ok = fabsf(dx - 0.30f) < 0.01f;
        /* DT-142: uma pose que sai da caixa dos clipes (o corpo 0,9 m para o lado e 1,2 m para cima, como os braços bem
         * para cima saem dela): com a pose ao vivo, a caixa do recorte (Personagem_Caixa) tem de caber todos os vértices
         * da pose, e a dos clipes não cabe (é o corte na borda da tela que a DT-142 conta) */
        float cmn[3], cmx[3], kmn[3], kmx[3];
        Personagem_Caixa(&p, kmn, kmx); /* sem a pose ao vivo: a caixa dos clipes */
        for (int o = 0; o < n; o++) {
            m[o][3] += 0.60f;
            m[o][7] += 1.20f;
        }
        int fd2 = open(arq, O_WRONLY | O_CREAT | O_TRUNC), seq2 = 11, vers2 = 1, tam2 = POSEVIVO_CABECALHO + n * 48;
        if (fd2 >= 0) {
            memcpy(b, "POSV", 4);
            memcpy(b + 4, &vers2, 4);
            memcpy(b + 8, &seq2, 4);
            memcpy(b + 12, &n, 4);
            memcpy(b + POSEVIVO_CABECALHO, m, (size_t)n * 48u);
            g_ok &= write(fd2, b, (size_t)tam2) == tam2;
            close(fd2);
        }
        PoseAoVivo_Zerar();
        int lida = PoseAoVivo_Ler(arq) == 1;
        Personagem_Iniciar(&p);
        p.yaw = 0.0f;
        Personagem_Pose(&p, pos, mn, mx); /* mn/mx: a caixa de verdade dos vértices da pose */
        Personagem_Caixa(&p, cmn, cmx);
        int cabe = lida, clipe_cabe = 1;
        for (int k = 0; k < 3; k++) {
            cabe &= cmn[k] <= mn[k] + 1e-4f && cmx[k] >= mx[k] - 1e-4f;
            clipe_cabe &= kmn[k] <= mn[k] && kmx[k] >= mx[k];
        }
        /* a folga: a caixa pelos ossos não pode ser enorme (o raio até o dobro do da pose mais 0,5 m; a altura até 1 m a mais) */
        float rv = 0.0f;
        for (int k = 0; k < 3; k += 2) {
            if (fabsf(mn[k]) > rv) rv = fabsf(mn[k]);
            if (fabsf(mx[k]) > rv) rv = fabsf(mx[k]);
        }
        int justa = cmx[0] <= 2.0f * rv + 0.5f && (cmx[1] - cmn[1]) <= (mx[1] - mn[1]) + 1.0f;
        int caixa_ok = cabe && !clipe_cabe && justa;
        Log("PS2ENGINE:POSEVIVO_CAIXA %s a pose fora dos clipes (y %.2f a %.2f m, raio %.2f) %s na caixa pelos ossos (y %.2f a %.2f, raio %.2f)%s",
            caixa_ok ? "OK" : "FAIL", (double)mn[1], (double)mx[1], (double)rv, cabe ? "cabe" : "NAO CABE", (double)cmn[1], (double)cmx[1],
            (double)cmx[0], clipe_cabe ? "; a dos clipes tambem cabia (o teste nao prova nada)" : (justa ? "; a dos clipes nao cabia" : "; a caixa ficou GRANDE demais"));
        snprintf(seg, sizeof seg, "o personagem seguiu a pose (%d ossos: o meio %.3f m em X; esperado 0,300) e voltou ao clipe sem ela",
                 n, (double)dx);
    }
    /* parada há mais de 3 s: os clipes voltam */
    PoseAoVivo_Zerar();
    PoseAoVivo_Ler(arq);
    PoseAoVivo_Passar(POSEVIVO_VALIDADE + 1);
    int velha = PoseAoVivo_Aplicar(ossos, n);
    PoseAoVivo_Zerar();
    int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC); /* o arquivo de teste fica vazio (não vale como pose) */
    if (fd >= 0) close(fd);
    int ok = g_ok && igual && !outro_n && !velha && seg_ok && pior_us <= 4166;
    if (ok)
        Log("PS2ENGINE:POSEVIVO OK leitor certo (nova, repetida, cabecalho e tamanho errados, sem arquivo, parada 3 s); leitura de %d ossos em %d us (pior %d us, limite 4166); %s",
            n, media_us, pior_us, seg);
    else
        Log("PS2ENGINE:POSEVIVO FAIL leitor %s, a pose %s, parada %s; leitura de %d ossos em %d us (pior %d us, limite 4166); %s",
            g_ok ? "certo" : "ERRADO", igual && !outro_n ? "certa" : "ERRADA", velha ? "AINDA VALE" : "volta ao clipe", n, media_us, pior_us, seg);
#else
    Log("PS2ENGINE:POSEVIVO SKIP o build final (FPS=nao) nao tem a pose ao vivo");
#endif
}

/* RECARGATEST: com o host: do PC, grava um script de teste nele e recarrega pelo mesmo caminho do L3 + R3; depois um
 * script com erro de sintaxe: a recarga recusa e o de antes continua (a variável dele não muda). Roda antes do script do
 * jogo (que abre o Lua dele do zero depois). */
static void TesteRecarga(Mundo *m)
{
    if (!s_log_host) {
        Log("PS2ENGINE:RECARGATEST SKIP sem o host: do PC (rodando pelo disco ou sem o ps2link)");
        return;
    }
    static const char BOM[] = "recarga = 0\nfunction iniciar() recarga = 42 end\n", RUIM[] = "recarga = 7\nfunction (\n";
    const char *arq = "host:recarga_teste.lua";
    char m1[240] = "", m2[240] = "";
    /* o estado do jogo fora do Lua tem de passar pela recarga intacto: o jogador e uma entidade (item 48f) */
    const float jog0[3] = { m->jog.x, m->jog.y, m->jog.z };
    int ent = Ent_Criar(ENT_NPC, 1.5f, 0.0f, 2.5f, -1);
    int r1 = 0, r2 = 1, v1 = -1, v2 = -1;
    for (int k = 0; k < 2; k++) {
        int fd = open(arq, O_WRONLY | O_CREAT | O_TRUNC);
        if (fd < 0) {
            Log("PS2ENGINE:RECARGATEST FAIL nao consegui gravar %s", arq);
            return;
        }
        const char *t = k ? RUIM : BOM;
        write(fd, t, strlen(t));
        close(fd);
        if (k == 0) {
            r1 = Script_Recarregar(arq, m1, sizeof m1);
            Script_GlobalInteiro("recarga", &v1);
        } else {
            r2 = Script_Recarregar(arq, m2, sizeof m2);
            Script_GlobalInteiro("recarga", &v2);
        }
    }
    const Entidade *e = Ent_Pegar(ent);
    int intacto = m->jog.x == jog0[0] && m->jog.y == jog0[1] && m->jog.z == jog0[2] && e && e->tipo == ENT_NPC && e->pos[0] == 1.5f && e->pos[2] == 2.5f;
    Ent_Apagar(ent);
    int ok = r1 && v1 == 42 && !r2 && v2 == 42 && intacto;
    Log(ok ? "PS2ENGINE:RECARGATEST OK %s; recarga = %d. Com erro: recusou (%.60s) e recarga = %d; o jogador e a entidade intactos" :
             "PS2ENGINE:RECARGATEST FAIL %s; recarga = %d. Com erro: %.60s; recarga = %d; o jogador e a entidade %s",
        m1, v1, m2, v2, intacto ? "intactos" : "MUDARAM");
    Script_Parar(); /* o script de teste sai; o do jogo abre o Lua dele do zero */
}

/* ------------------------------------------------------------------ o jogo online (item 50d e 50f: lobby.c e online.c) */

static Lobby s_lobby;
static int s_lobby_aberto, s_lobby_da_pausa, s_partida_quadros;
static unsigned int Relogio(void) { return cpu_ticks(); } /* (o REDECAOS mede o custo por quadro) */
static int s_vitrine[LOBBY_JOGADORES] = { -1, -1, -1, -1 }; /* a sala de espera em 3D: os outros ao lado do jogador */

/* abre o lobby com o REDE.CFG do cartão (ou a configuração padrão) */
static void LobbyAbrir(int da_pausa)
{
    RedeCfg c;
    Rede_CfgPadrao(&c);
    static char t[400];
    int n = Cartao_LerArquivo("REDE.CFG", t, sizeof t - 1);
    if (n > 0) Rede_CfgLer(&c, t, n);
    Lobby_Abrir(&s_lobby, &c, Rede_Mandar, Rede_Receber);
    s_lobby_aberto = 1;
    /* o item do cartão que vai para a sala de espera (DT-163): o que o jogo escolheu (ps2.online_item) ou o 1º do
     * INVENT.BIN do cartão (sem mexer no inventário do jogo) ou o 1º do inventário de agora */
    int qtd = 0, item = Online_ItemEscolhido(&qtd);
    if (item < 0) {
        item = qtd = 0;
        int ids[1], qs[1];
        if (!Inv_PrimeiroDoCartao(&item, &qtd) && Inv_Itens(ids, qs, 1) > 0) {
            item = ids[0];
            qtd = qs[0];
        }
    }
    s_lobby.meu_item = item;
    s_lobby.meu_item_qtd = qtd;
    /* a música do lobby em laço (a troca de página não mexe nela); no fim, a de antes volta com o fade (online.h) */
    if (Online_MusicaDoLobby() >= 0) Musica_Iniciar();
    Online_MusicaAbriu();
    s_lobby_da_pausa = da_pausa;
    Log("PS2ENGINE:LOBBY aberto %s (o REDE.CFG %s; o item do cartao %d x%d)", da_pausa ? "pela pausa" : "pelo menu", n > 0 ? "do cartao" : "padrao", item, qtd);
}

/* a fala gravada da frase n da roda (DT-163): VOZ/RODA<n>.VAG do disco pelo voz.c, quando o jogo tem */
static void FalaDaRoda(int n)
{
    char c[32];
    if (!Online_CaminhoFala(n, c, sizeof c) || Disco_Tamanho(c) < 64) return;
    int ok = Musica_Iniciar() && Voz_Iniciar() && Voz_Tocar(c, 100);
    Log("PS2ENGINE:LOBBY a fala gravada %s %s", c, ok ? "tocando" : "NAO tocou");
}

/* a sala de espera em 3D: os outros jogadores da sala (o ator do ps2.online_ator) em fila ao lado do jogador, parados,
 * virados como ele; somem fora da sala de espera */
static void LobbyVitrine(Mundo *m)
{
    int na_espera = s_lobby.estado == LOBBY_ESPERA, k = 0;
    for (int j = 0; j < LOBBY_JOGADORES; j++) {
        int id = j < s_lobby.n_jog ? s_lobby.ids[j] : -1;
        int quer = na_espera && id >= 0 && id != s_lobby.meu_id;
        Entidade *e = s_vitrine[j] >= 0 ? Ent_Pegar(s_vitrine[j]) : 0;
        if (e && e->tipo != ENT_REMOTO) e = 0;
        if (!quer) {
            if (e) Ent_Apagar(s_vitrine[j]);
            s_vitrine[j] = -1;
            continue;
        }
        k++;
        float lado = (float)((k + 1) / 2) * 1.2f * (k % 2 ? 1.0f : -1.0f);
        float x = m->jog.x + cosf(m->yaw) * lado, z = m->jog.z - sinf(m->yaw) * lado;
        if (!e) {
            s_vitrine[j] = Ent_Criar(ENT_REMOTO, x, m->jog.y, z, -1);
            if (s_vitrine[j] >= 0 && Online_AtorAtual() >= 0) Ent_Ator(s_vitrine[j], Online_AtorAtual());
            e = s_vitrine[j] >= 0 ? Ent_Pegar(s_vitrine[j]) : 0;
        }
        if (e) {
            e->pos[0] = x;
            e->pos[1] = m->jog.y;
            e->pos[2] = z;
            e->yaw = m->pers.yaw;
        }
    }
    /* o item do cartão em 3D (DT-350): na mão ou ao lado de cada um, no modo 3D ou nos dois */
    const float eu[4] = { m->jog.x, m->jog.y, m->jog.z, m->pers.yaw };
    Online_ItensQuadro(&s_lobby, s_vitrine, eu, s_lobby.quadros);
}

/* um quadro do lobby na tela (os botões são dele): 1 = a partida começou neste quadro; -1 = o lobby fechou */
static int LobbyQuadro(Mundo *m, u32 botoes, int quadro)
{
    if (s_lobby.ligar_rede) {
        int e = Rede_Ligar(&s_lobby.cfg);
        Log("PS2ENGINE:LOBBY a rede: %s (%s)", Rede_NomeEstado(e), Rede_Mensagem());
        s_lobby.ligar_rede = 0;
    }
    s_lobby.rede = Rede_Estado();
    int antes = s_lobby.estado;
    Lobby_Quadro(&s_lobby, botoes, quadro);
    if (s_lobby.estado != antes) Log("PS2ENGINE:LOBBY %s no quadro %d%s%s", Lobby_Nome(s_lobby.estado), quadro, s_lobby.msg[0] ? ": " : "", s_lobby.msg);
    if (s_lobby.salvar_cfg) {
        static char t[400];
        int n = Rede_CfgTexto(&s_lobby.cfg, t, sizeof t);
        int g = Cartao_GravarTexto("REDE.CFG", t, n);
        Log("PS2ENGINE:LOBBY o REDE.CFG %s (%d bytes)", g == n ? "gravado no cartao" : "NAO gravado", g);
        s_lobby.salvar_cfg = 0;
    }
    if (s_lobby.frase_ouvida) {
        FalaDaRoda(s_lobby.frase_ouvida);
        Script_OnlineFrase(s_lobby.frase_quem, s_lobby.frase_ouvida, g_LobbyFrases[s_lobby.frase_ouvida - 1]);
        s_lobby.frase_ouvida = 0;
    }
    if (s_lobby.item_chegou) {
        int q, it = Lobby_ItemDe(&s_lobby, s_lobby.item_chegou - 1, &q);
        Script_OnlineItem(s_lobby.item_chegou - 1, it, q);
        s_lobby.item_chegou = 0;
    }
    LobbyVitrine(m);
    for (int i = 0; i < MUNDO_TEXTO_FPS; i++) {
        char t[MUNDO_TEXTO_MAX];
        int x, y, r, g, b;
        if (s_lobby.estado != LOBBY_FORA && s_lobby.estado != LOBBY_JOGO && Lobby_Linha(&s_lobby, i, t, sizeof t, &x, &y, &r, &g, &b))
            Mundo_Texto(m, i, x, y, t, r, g, b);
        else Mundo_Texto(m, i, 0, 0, 0, 0, 0, 0);
    }
    if (s_lobby.comecou) {
        s_lobby.comecou = 0;
        s_lobby_aberto = 0;
        s_partida_quadros = 0;
        Online_MusicaFechou(1); /* (a sala da partida decide a música no 1º quadro dela) */
        Online_Comecar(&s_lobby);
        Log("PS2ENGINE:LOBBY a partida comecou na sala %d (%d jogadores, semente %u, eu %d, lider %d)", s_lobby.sala + 1, s_lobby.n_jog, s_lobby.semente,
            s_lobby.meu_id, s_lobby.lider);
        return 1;
    }
    if (s_lobby.estado == LOBBY_FORA) {
        s_lobby_aberto = 0;
        Rede_Desligar();
        Online_MusicaFechou(0);
        return -1;
    }
    return 0;
}

/* a partida online, a cada quadro (até na pausa: o servidor derruba quem fica 5 s calado) */
static void OnlineJogo(Mundo *m, int quadro)
{
    static float ant[3];
    static int lider = -1;
    float dx = m->jog.x - ant[0], dz = m->jog.z - ant[2], v = sqrtf(dx * dx + dz * dz);
    ant[0] = m->jog.x;
    ant[1] = m->jog.y;
    ant[2] = m->jog.z;
    int anim = !m->jog.no_chao ? 3 : v < 0.005f ? 0 : v < 0.06f ? 1 : 2;
    s_lobby.rede = Rede_Estado();
    if (s_lobby.rede == REDE_SEM_CABO) {
        Log("PS2ENGINE:ONLINE o cabo de rede saiu: a partida online acabou (o jogo segue sozinho)");
        Script_OnlineLider(-1);
        Online_Sair(quadro);
        return;
    }
    if (s_partida_quadros++ == 0 && Online_MusicaPartida()) Log("PS2ENGINE:ONLINE a sala da partida nao tem musica: a do lobby saiu com o fade");
    Online_Quadro(quadro, m->jog.x, m->jog.y, m->jog.z, m->pers.yaw, anim, 100, Online_Sala(Sala_Atual()));
    int quem, tipo, val[4];
    while (Online_ProximoEvento(&quem, &tipo, val)) Script_OnlineEvento(quem, tipo, val);
    if (s_lobby.frase_ouvida) {
        FalaDaRoda(s_lobby.frase_ouvida);
        Script_OnlineFrase(s_lobby.frase_quem, s_lobby.frase_ouvida, g_LobbyFrases[s_lobby.frase_ouvida - 1]);
        s_lobby.frase_ouvida = 0;
    }
    if (lider != s_lobby.lider) {
        if (lider >= 0) {
            Log("PS2ENGINE:ONLINE o lider agora e o %d (%s)", s_lobby.lider, s_lobby.lider == s_lobby.meu_id ? "eu" : Lobby_NomeDe(&s_lobby, s_lobby.lider));
            Script_OnlineLider(s_lobby.lider);
        }
        lider = s_lobby.lider;
    }
}

/* HE18 (22/11): a dica dos botões da engine (nos builds de teste), pelo modo da câmera */
static const char *DicaBotoes(void)
{
    return Camera_PrimeiraAltura() > 0.0f ? "Analógico esq. anda, dir. mira, X pula" : "Direcional anda, X pula, L1/R1 gira";
}

#ifdef PS2_MENU
/* ------------------------------------------------------------------ a estrutura do jogo (fluxo.c, item 25) */

static Fluxo s_fluxo;
static float s_aspecto_projeto; /* a proporção do começo (o projeto ou a da TV): a opção "da TV" */
static char s_save[16384];

static void FluxoTextos(Mundo *m)
{
    for (int i = 0; i < MUNDO_TEXTO_FPS; i++) { /* (a linha do FPS e a do autoteste são da engine) */
        char t[MUNDO_TEXTO_MAX];
        int x, y, r, g, b;
        if (s_fluxo.estado == FLUXO_ONLINE) return; /* (o lobby escreve as linhas dele) */
        if (s_fluxo.estado != FLUXO_JOGO && Fluxo_Linha(&s_fluxo, i, t, sizeof t, &x, &y, &r, &g, &b)) Mundo_Texto(m, i, x, y, t, r, g, b);
        else Mundo_Texto(m, i, 0, 0, 0, 0, 0, 0);
    }
}

/* um quadro do fluxo: as opções mudadas, o cartão, o carregamento (em passos de verdade) e os textos */
static void FluxoQuadro(Mundo *m, framebuffer_t *frame, int quadro, int antes)
{
    if (s_fluxo.estado != antes) Log("PS2ENGINE:FLUXO %s no quadro %d", Fluxo_Nome(s_fluxo.estado), quadro);
    if (s_fluxo.opcoes_mudaram) {
        const FluxoOpcoes *o = &s_fluxo.op;
        Musica_Volume(o->musica);
        Som_VolumeGeral(o->efeitos);
        Amb_VolumeGeral(o->efeitos);
        Controle_VibracaoLigada(o->vibracao);
        TelaFx_Brilho((float)o->brilho / 5.0f); /* 07/11: o brilho da opção (telafx.c) */
        /* 09/11 (o resto do M10): o idioma, o mono, o ritmo do texto e a bola que confirma */
        Idioma_Escolher(o->idioma);
        Som3d_Mono(o->mono);
        Musica_Mono(o->mono);
        Dialogo_Ritmo(o->texto);
        Voz_VolumeGeral(o->voz);                         /* ED2 (21/11): o volume das falas */
        Mundo_CameraOpcoes(o->cam_sens, o->cam_inverter); /* ED1 (21/11): a câmera */
        static int botoes_antes = 0;
        if (o->botoes != botoes_antes) { /* só na mudança: trocar X e bola de novo desfaz (a troca do script fica) */
            Controle_Trocar(PAD_CROSS, PAD_CIRCLE);
            botoes_antes = o->botoes;
        }
        s_pausa_solto = o->pausa_solto;
        Mundo_Aspecto(m, o->tela_larga == 1 ? AspectoTela(1) : (o->tela_larga == 2 ? AspectoTela(0) : s_aspecto_projeto));
        Dialogo_LegendaLigada(o->legendas);
        Dialogo_Aspecto16x9(o->tela_larga == 1 ? 1 : (o->tela_larga == 2 ? 0 : (s_aspecto_projeto > AspectoTela(0) + 0.01f ? 1 : 0)));
#ifndef PS2_DESENHO_PS2GL
        /* o vídeo (17/11): a TV de tubo (480i) ou a moderna (480p, só pelo cabo componente); o fluxo volta sozinho ao
         * 480i se o 480p não for confirmado com o X em 10 s */
        if (o->video && !s_progressivo) {
            Video480p(frame);
            Log("PS2ENGINE:VIDEOMODO 480p pela opcao do menu (TV moderna; volta ao 480i em 10 s sem o X)");
        } else if (!o->video && s_progressivo) {
            Video480i(frame);
            Log("PS2ENGINE:VIDEOMODO 480i pela opcao do menu (TV de tubo)");
        }
        /* a posição da imagem na TV, DEPOIS da troca (P00 item 2, 21/11): o Video480p e o Video480i voltam a tela a (0, 0) */
        graph_set_screen(o->tela_x, o->tela_y, (int)frame->width, (int)frame->height);
        if (s_progressivo) Tela480pAcertar(o->tela_x, o->tela_y, (int)frame->height);
#else
        (void)frame;
#endif
        Script_Opcoes(o);
        s_fluxo.opcoes_mudaram = 0;
    }
    if (s_fluxo.salvar_opcoes) {
        int r = Cartao_Salvar("OPCOES.BIN", &s_fluxo.op, (int)sizeof s_fluxo.op);
        Log(r == (int)sizeof s_fluxo.op ? "PS2ENGINE:FLUXOOPCOES OK gravadas no cartao (musica %d, efeitos %d, vibracao %d, tela %d, posicao %d,%d)"
                                        : "PS2ENGINE:FLUXOOPCOES FAIL o cartao nao gravou (%d)",
            r == (int)sizeof s_fluxo.op ? s_fluxo.op.musica : r, s_fluxo.op.efeitos, s_fluxo.op.vibracao, s_fluxo.op.tela_larga, s_fluxo.op.tela_x,
            s_fluxo.op.tela_y);
        s_fluxo.salvar_opcoes = 0;
    }
    if (s_fluxo.estado == FLUXO_CARREGANDO) {
        /* os passos: (1) o save lido do cartão, se é o Continuar; (2) o script avisado; (3) o jogo */
        static int n_save, lua;
        if (s_fluxo.quadros == 1) {
            n_save = s_fluxo.pediu == FLUXO_CONTINUAR ? Cartao_Carregar("SAVE.BIN", s_save, sizeof s_save) : 0;
            /* as marcas do mundo: o Começar zera, o Continuar lê do cartão */
            if (s_fluxo.pediu == FLUXO_CONTINUAR) Marcas_Carregar();
            else Marcas_Zerar();
            s_fluxo.progresso = 40;
        } else if (s_fluxo.quadros == 2) {
            lua = Script_Comecar(s_fluxo.pediu == FLUXO_CONTINUAR, s_save, n_save > 0 ? n_save : 0);
            if (s_fluxo.pediu == FLUXO_PARTIDA_ONLINE) Script_OnlineComecar(s_lobby.semente, s_lobby.meu_id, s_lobby.lider); /* (item 50d) */
            s_fluxo.progresso = 80;
        } else if (s_fluxo.quadros >= 3) {
            Fluxo_Pronto(&s_fluxo);
            Log("PS2ENGINE:FLUXO %s no quadro %d", Fluxo_Nome(s_fluxo.estado), quadro);
            Log(lua >= 0 && n_save >= 0 ? "PS2ENGINE:FLUXOJOGO OK o jogo pelo menu no quadro %d (%s; o save %d bytes; o script %s)"
                                        : "PS2ENGINE:FLUXOJOGO FAIL no quadro %d (%s; o save %d; o script %s)",
                quadro, s_fluxo.pediu == FLUXO_CONTINUAR ? "continuar" : s_fluxo.pediu == FLUXO_PARTIDA_ONLINE ? "a partida online" : "comecar", n_save,
                lua > 0 ? "chamado" : (lua == 0 ? "sem a funcao" : "com erro"));
            /* os textos da engine voltam (o script põe os dele no novo_jogo) */
            FluxoTextos(m);
#ifndef PS2_ENTREGA /* (os textos de demonstração da engine: na entrega, só os do jogo; P00 item 3, o letreiro também) */
            Mundo_Texto(m, 0, 24, 18, "VEKTOR ENGINE - modelo 3D", 128, 128, 128);
            Mundo_Texto(m, 1, 24, TELA_A - 18 - g_FonteLinha, DicaBotoes(), 96, 96, 110);
            return;
#endif
        }
    }
    if (s_fluxo.estado != FLUXO_JOGO) FluxoTextos(m);
}
#endif

/* a sala nova: o script carrega o conteúdo (entrar_sala) e o registro diz o que ela usa */
static void EntrarSala(const char *nome)
{
    u32 troca_t0 = cpu_ticks(); /* HT2: o tempo da troca de sala (a de antes sai, a nova monta pelo entrar_sala) */
    Jogador_ParamSala(nome); /* CP1: os parâmetros da sala antes do entrar_sala do Lua (o ps2.velocidade dele ainda vale) */
    Camera_Limpar(); /* as câmeras, as entidades e os decals da sala de antes somem */
    Fundo_Limpar();  /* e os fundos pré-renderizados dela (HE17) */
    Ceu_Desligar();  /* e o céu dela (HE8: o entrar_sala liga o da sala nova) */
    MusCombate_Desligar(); /* e a música de combate dela (item 50g): o entrar_sala liga a da sala nova */
    Ent_Limpar();
    Spawn_Limpar();
    Mundo_ObjetosLimpar(); /* os objetos posicionados da sala de antes (item 49a) */
#ifdef PS2_RELATORIO
    Rel_Marco("entrando na sala (a de antes vai sair)"); /* 22/11: o console parou entre o quadro 1 e a 1a sala */
#endif
    Mundo_SalaComecar();   /* HE2 etapa 2: no modo sala, os objetos e as texturas da sala de antes saem da RAM e da VRAM */
#ifdef PS2_RELATORIO
    Rel_Marco("a sala de antes saiu (Mundo_SalaComecar)");
#endif
    LuzAssada_Limpar();    /* e as lâmpadas da luz assada (item 49c) */
    Vkt_PrtLimpar();       /* e as sondas manuais GI/PRT (realismo_ps2.c) */
    BlinnBump_Limpar();    /* e o estado Blinn-Phong + bump (blinn_bump_ps2.c) */
    Amb_Limpar();          /* e os sons de ambiente (item 49j) */
    Spr_Limpar();
    Decal_Limpar();
    Pausa_Fechar();
    Reverb_Modo("desligado", 0); /* cada sala liga o dela no entrar_sala() */
    Reverb_SalaNova();           /* ou o automático pelo tamanho, se o entrar_sala não pedir um (item 52b) */
    Boca_Parar();                /* a fala da sala de antes não segue mexendo a boca */
    Boca_Falante(-1);
    if (Script_CenaSala(nome) < 0) Log("PS2ENGINE:SALA %s: a cena do cena.json deu erro no Lua", nome);
    /* 07/11: os sustos rearmam, o caderno marca a sala como vista e o diário anota (a sala pelo hash do nome) */
    {
        int sala_n = (int)(Idioma_Hash(nome) & 0x7FFFFFFFu);
        Sustos_EntrarSala(sala_n);
        Caderno_VerSala(sala_n);
        Diario_Anotar(DIARIO_SALA, sala_n & 0xFF, 0, 0u);
    }
    int lua = Script_EntrarSala(nome), ram, vram, modelos;
#ifdef PS2_RELATORIO
    Rel_Marco("o entrar_sala do Lua terminou (os objetos lidos do disco)");
#endif
    Log("PS2ENGINE:MEMETAPA sala_%s heap %u KB", nome, (unsigned)(Doutor_HeapUsado() / 1024u));
    if (Script_SpawnsSala(nome) < 0) Log("PS2ENGINE:SALA %s: os spawns do spawns.json deram erro no Lua", nome);
    Rw_SalaUso(&ram, &vram, &modelos);
    struct mallinfo mi = mallinfo();
    /* HE14 (22/11): os modelos RenderWare da sala e os objetos dela (os ps2.objeto; antes só os RenderWare contavam e
     * a sala cheia de objetos dizia "0 modelo(s)") */
    Log("PS2ENGINE:SALA %s (o script %s; %d modelo(s) e %d objeto(s), %d KB de RAM e %d KB de VRAM da sala, %d porta(s); heap livre %d KB)", nome,
        lua > 0 ? "carregou" : (lua == 0 ? "sem o entrar_sala" : "com erro"), modelos, Mundo_ObjetosContar(), ram / 1024, vram / 1024, Sala_Portas(),
        mi.fordblks / 1024);
    /* o relógio do EE a 294,912 MHz: 294 912 ciclos por ms */
    Log("PS2ENGINE:SALATROCA %s %u ms", nome, (unsigned)((cpu_ticks() - troca_t0) / 294912u));
}

#ifdef PS2_PORTA_TESTE
/*
 * PORTAPASSA (item 52c, PORTA_TESTE=sim no gate): a porta que o Studio recortou na parede (o modelo novo com as caixas
 * de colisão sem o vão e a porta da sala no vão). Um jogador de teste (o mesmo Jogador_Passo do jogo, com as caixas do
 * mundo) anda em linha reta de 1,5 m de um lado do centro da porta 0 até 1,5 m do outro: tem de chegar e passar pela
 * caixa da porta. A mesma caminhada 1,5 m ao lado tem de parar na parede. Não mexe no jogador de verdade.
 */
static int PortaAndar(const Caixa *cx, int n, float x0, float z0, float x1, float z1, const float *pmin, const float *pmax, int *passou)
{
    Jogador j;
    Jogador_Iniciar(&j, x0, 0.0f, z0);
    *passou = 0;
    for (int i = 0; i < 240; i++) {
        float dx = x1 - j.x, dz = z1 - j.z, d = sqrtf(dx * dx + dz * dz);
        if (d < 0.06f) return 1;
        Jogador_Passo(&j, cx, n, dx / d, dz / d, 0);
        if (pmin && j.x >= pmin[0] && j.x <= pmax[0] && j.z >= pmin[2] && j.z <= pmax[2] && j.y >= pmin[1] - 0.01f && j.y <= pmax[1]) *passou = 1;
    }
    return 0;
}

static void PortaPassaTeste(const Caixa *cx, int n)
{
    float mn[3], mx[3];
    if (!Sala_PortaCaixa(0, mn, mx)) {
        Log("PS2ENGINE:PORTAPASSA FAIL a sala '%s' nao tem porta", Sala_Atual());
        return;
    }
    float c[2] = { (mn[0] + mx[0]) / 2, (mn[2] + mx[2]) / 2 };
    for (int eixo = 0; eixo < 2; eixo++) {
        /* eixo 0: atravessa pelo Z (a parede fina no Z); 1: pelo X. O lado: 1,5 m na outra direção */
        float ax = eixo ? 1.5f : 0.0f, az = eixo ? 0.0f : 1.5f, lx = eixo ? 0.0f : 1.5f, lz = eixo ? 1.5f : 0.0f;
        int passou = 0, p2 = 0;
        int chegou = PortaAndar(cx, n, c[0] - ax, c[1] - az, c[0] + ax, c[1] + az, mn, mx, &passou);
        int lado = PortaAndar(cx, n, c[0] - ax + lx, c[1] - az + lz, c[0] + ax + lx, c[1] + az + lz, 0, 0, &p2);
        if (chegou && passou && !lado) {
            Log("PS2ENGINE:PORTAPASSA OK sala '%s': o jogador atravessou o vao pelo %s e passou pela porta; 1,5 m ao lado a parede segurou (%d caixas)",
                Sala_Atual(), eixo ? "X" : "Z", n);
            return;
        }
    }
    Log("PS2ENGINE:PORTAPASSA FAIL sala '%s': o jogador nao atravessou o vao da porta (centro %.2f, %.2f; %d caixas)", Sala_Atual(), (double)c[0], (double)c[1], n);
}
#endif

#ifndef PS2_DESENHO_PS2GL
/* O fim de um quadro mandado (DT-303, quadro.h): esperar o DMA, a VU1 e o GS, a mira, o vsync (ou o ritmo de 30) e a
 * tela dele na TV. Com o SOBREPOR, roda logo antes do envio do quadro seguinte (o EE já montou o seguinte) ou antes,
 * quando algo precisa do GS (um autoteste, um carregamento); sem, logo depois do envio, como era. As variáveis são as do
 * laço do main (s_fq). */
static struct {
    Mundo *m;
    framebuffer_t *frame;
    zbuffer_t *z;
    const int *quadro;
    int tela; /* a tela em que o quadro mandado desenha */
#ifdef PS2_QUEDA30
    Ritmo *ritmo;
    const int *vs_ok;
    u32 *trabalho, *flip;
    const u32 *t_volta;
#ifdef PS2_QUEDA30_TESTE
    RitmoProva *prova;
#endif
#endif
} s_fq;

static void FimDoQuadro(void)
{
#ifdef PS2_DESENHO_VU1
    Doutor_EsperarQuadro(1);
#else
    Doutor_EsperarQuadro(0);
#endif
    /* o quadro acabou no GS e o zbuffer ainda é dele (o seguinte só vai depois deste fim): a mira (8.3), se o jogo pediu */
    Mundo_LerMira(s_fq.m, s_fq.frame, s_fq.z);
#ifdef PS2_QUEDA30
    int quadro = *s_fq.quadro;
    Ritmo *ritmo = s_fq.ritmo;
    if (*s_fq.vs_ok && quadro >= RITMO_COMECO) {
        /* o trabalho dos passos deste quadro desenhado (sem a espera); no modo de 30, o próximo VSync par depois do
         * último quadro mostrado (atrasado, o próximo VSync, como no modo de 60) */
#ifdef PS2_QUEDA30_TESTE
        RitmoProva *prova = s_fq.prova;
        if (quadro >= RITMO_PROVA_LIGA && quadro < RITMO_PROVA_DESLIGA)
            while (*s_fq.trabalho + (cpu_ticks() - *s_fq.t_volta) < RITMO_PROVA_CARGA_US * 295u) {
            }
        if (quadro >= RITMO_PROVA_DESLIGA + 2000 && !prova->feito) {
            Log("PS2ENGINE:RITMO30 FAIL nao voltou a 60 ate o quadro %d (caiu no %d, modo %d, %u janelas limpas)", quadro, prova->caiu_q,
                ritmo->modo == RITMO_30 ? 30 : 60, (unsigned)ritmo->limpas);
            prova->feito = 1;
        }
#endif
        /* (o trabalho conta até aqui; o resto da volta, depois deste fim, entra no quadro seguinte: o t_volta anda) */
        u32 agora_t = cpu_ticks();
        *s_fq.trabalho += agora_t - *s_fq.t_volta;
        *(u32 *)s_fq.t_volta = agora_t;
        u32 agora = Ritmo_Vsyncs(), alvo = *s_fq.flip + (ritmo->modo == RITMO_30 ? 2u : 1u);
        if ((s32)(alvo - agora) <= 0) alvo = agora + 1;
        Ritmo_EsperarVsync(alvo);
        MostrarEndereco(s_fq.frame, s_fq.tela);
#ifdef PS2_QUEDA30_TESTE
        RitmoProvaFlip(prova, ritmo, Ritmo_Vsyncs() - *s_fq.flip, quadro);
#endif
        *s_fq.flip = Ritmo_Vsyncs();
        Ritmo_Registrar(ritmo, *s_fq.trabalho / 295u);
        *s_fq.trabalho = 0;
        *(u32 *)s_fq.t_volta = cpu_ticks(); /* a espera do vsync não é trabalho */
    } else {
        graph_wait_vsync();
        MostrarEndereco(s_fq.frame, s_fq.tela);
        *s_fq.flip = Ritmo_Vsyncs();
    }
#else
    graph_wait_vsync();
    MostrarEndereco(s_fq.frame, s_fq.tela);
#endif
    s_enviada = -1; /* nada desenhando: o próximo vai na outra da que a TV mostra */
    /* o FRAME do GS na tela do quadro que o EE monta agora: um autoteste no meio da montagem desenha e lê nela (como antes,
     * quando o DesenharNaOutra vinha antes da montagem) */
    ApontarFrame(s_fq.frame);
}
#endif

/* Lê um arquivo inteiro do disco para um bloco novo do malloc. Devolve o bloco (o tamanho em *bytes) ou 0: o arquivo
 * não existe (*bytes = 0), falta memória (*bytes = -1) ou a leitura veio curta (*bytes = -2). */
static unsigned char *ArquivoDoDisco(const char *caminho, int *bytes)
{
    int t = Disco_Tamanho(caminho);
    unsigned char *b;
    *bytes = 0;
    if (t <= 0) return 0;
    if ((b = (unsigned char *)malloc((size_t)t)) == 0) {
        *bytes = -1;
        return 0;
    }
    if (Disco_Ler(caminho, b, t) != t) {
        free(b);
        *bytes = -2;
        return 0;
    }
    *bytes = t;
    return b;
}

/* O vídeo do ps2.video, entre dois quadros do script. O .M2V (IPU) vem antes do .OGV (Theora no EE), como no Studio,
 * que grava um ou outro conforme o formato do projeto; o .OGG ao lado do .M2V é o som dele (opcional). A música do jogo
 * para durante o vídeo, porque o som do vídeo usa o mesmo fluxo da SPU2, e volta na mesma faixa depois. O vídeo usa a
 * área do zbuffer para o quadro e muda o ambiente do GS: o desenho do jogo é armado de novo no fim. Falha não para o
 * jogo: só o registro diz o que houve. */
#define VIDEO_FLUXO_ACIMA (4 * 1024 * 1024) /* HE7: o .M2V maior que isso toca pelo fluxo do disco */
static void TocarVideoPedido(const char *nome, framebuffer_t *frame, zbuffer_t *z)
{
    char arq[24];
    int formato = VIDEO_MPEG, vb = 0, sb = 0;
    snprintf(arq, sizeof arq, "VIDEO/%s.M2V", nome);
#ifndef PS2_DESENHO_PS2GL
    /* HE7: o vídeo grande vai do disco aos poucos (o anel de 256 KB), sem o arquivo inteiro na RAM */
    if (Disco_Tamanho(arq) > VIDEO_FLUXO_ACIMA) {
        char so[24];
        snprintf(so, sizeof so, "VIDEO/%s.OGG", nome);
        unsigned char *som_f = ArquivoDoDisco(so, &sb);
        int faixa_f = Musica_Faixa(), pulou_f = 0;
        MpegResultado rf;
        Musica_Parar(0);
        int tocou = Mpeg_TocarArquivo(arq, som_f, som_f ? sb : 0, frame, z, s_pad_ok ? LerControle : 0, 0, &pulou_f, &rf);
        IniciarDesenho(frame, z);
        free(som_f);
        if (faixa_f >= 0) Musica_TocarFaixa(faixa_f, 1, 0);
        if (tocou && rf.quadros > 0) Log("PS2ENGINE:VIDEOLUA OK %s %d quadros pelo fluxo do disco%s", nome, rf.quadros, pulou_f ? " (o jogador pulou)" : "");
        else Log("PS2ENGINE:VIDEOLUA FAIL %s: %s", nome, Mpeg_Erro()[0] ? Mpeg_Erro() : "nenhum quadro pelo fluxo");
        return;
    }
#endif
    unsigned char *video = ArquivoDoDisco(arq, &vb);
    if (!video && vb == 0) {
        formato = VIDEO_THEORA;
        snprintf(arq, sizeof arq, "VIDEO/%s.OGV", nome);
        video = ArquivoDoDisco(arq, &vb);
    }
    if (!video) {
        Log("PS2ENGINE:VIDEOLUA FAIL %s: %s", nome, vb == -1 ? "sem memoria" : vb == -2 ? "leitura curta do disco" : "nao esta no disco");
        return;
    }
    unsigned char *som = 0;
    if (formato == VIDEO_MPEG) {
        snprintf(arq, sizeof arq, "VIDEO/%s.OGG", nome);
        som = ArquivoDoDisco(arq, &sb);
        if (!som) sb = 0;
    }
    int faixa = Musica_Faixa(), pulou = 0, quadros = 0;
    const char *erro = "";
    u32 (*botoes)(void) = s_pad_ok ? LerControle : 0; /* Start ou X pulam o vídeo */
    Musica_Parar(0);
#ifdef PS2_DESENHO_PS2GL
    (void)frame; /* o ps2gl toca no próprio quadro dele */
    (void)z;
    if (formato == VIDEO_MPEG) {
        MpegResultado r;
        quadros = Gl_TocarMpeg(video, vb, som, sb, botoes, &pulou, &r);
    } else quadros = Gl_TocarVideo(video, vb, botoes, &pulou);
    erro = Gl_VideoErro();
#else
    if (formato == VIDEO_MPEG) {
        MpegResultado r;
        if (Mpeg_Tocar(video, vb, som, sb, frame, z, botoes, 0, &pulou, &r)) quadros = r.quadros;
        else erro = Mpeg_Erro()[0] ? Mpeg_Erro() : "o fluxo MPEG nao abriu";
    } else {
        quadros = TelaVideo_Tocar(video, vb, frame, z, botoes, &pulou);
        erro = TelaVideo_Erro();
    }
    IniciarDesenho(frame, z);
#endif
    free(video);
    free(som);
    if (faixa >= 0) Musica_TocarFaixa(faixa, 1, 0);
    if (quadros > 0 && !erro[0]) Log("PS2ENGINE:VIDEOLUA OK %s %d quadros%s", nome, quadros, pulou ? " (o jogador pulou)" : "");
    else Log("PS2ENGINE:VIDEOLUA FAIL %s: %s", nome, erro[0] ? erro : "nenhum quadro");
}

/* M13: o menu de depuração (depurar.h). As ações vão para a engine e para o Lua; a posição do jogador é a do último quadro. */
static float s_dep_x, s_dep_z;
static int DepIr(const char *sala, const float *c) { return Sala_Ir(sala, c[0], c[1], c[2], c[3]); }
static int DepItens(void) { return Script_Depurar("itens"); }
static int DepPular(void)
{
    if (!Cin_Tocando()) return 0;
    Cin_Quadro(1);
    return 1;
}
static int DepRelato(void) { return Script_Relato(s_dep_x, s_dep_z); }
static void DepCapturar(void) { Captura_Pedir("quadro"); }
static void DepLua(const char *acao) { Script_Depurar(acao); }

#ifdef PS2_FPS
/* as salas que o menu conhece: a de agora (com o lugar onde o jogador chegou nela) e os destinos das portas dela, pela
 * chegada de cada porta; sempre_portas = 1 confere as portas mesmo sem a sala ter mudado (o menu abrindo) */
static void DepConhecerSalas(float x, float y, float z, float yaw, int sempre_portas)
{
    static char antes[DEP_NOME];
    const char *s = Sala_Atual();
    if (!s) return;
    int mudou = strncmp(antes, s, sizeof antes - 1) != 0;
    if (!mudou && !sempre_portas) return;
    if (mudou) {
        snprintf(antes, sizeof antes, "%s", s);
        Dep_Conhecer(s, x, y, z, yaw);
    }
    for (int i = 0; i < Sala_Portas(); i++) {
        float mn[3], mx[3], c[4];
        const char *d;
        int marca;
        if (Sala_PortaInfo(i, mn, mx, &d, &marca) && Sala_PortaChegada(i, c)) Dep_Conhecer(d, c[0], c[1], c[2], c[3]);
    }
}
#endif

/* A abertura em fases (M12 do porte do PS1, abertura.h): antes da intro, cada fase limpa a tela com a cor dela, põe a
 * imagem de assets/telas no meio (decodificada pelo IPU uma vez, na VRAM) e aparece, fica e some pela curva, em buffer
 * duplo (a fase desenha na tela que a TV não mostra e troca no VSync). arena: a memória do 1º pacote do quadro,
 * emprestada ao decodificador (o Farol usa o heap quase inteiro). ABERTURATEST: a conta da curva e, no meio do ficar de
 * cada fase, a cor média 8x8 do meio da tela lida de volta (a do fundo ou a do meio da imagem). */
#ifndef PS2_DESENHO_PS2GL
/* a cor média 8x8 do meio da tela (bytes R, G, B) */
static void MeioDaTela(const framebuffer_t *frame, int *rgb)
{
    Tela_Ler(frame, s_faixa, 0, TELA_A / 2 - FAIXA / 2, TELA_L, FAIXA);
    rgb[0] = rgb[1] = rgb[2] = 0;
    for (int y = FAIXA / 2 - 4; y < FAIXA / 2 + 4; y++)
        for (int x = TELA_L / 2 - 4; x < TELA_L / 2 + 4; x++) {
            u32 px = s_faixa[y * TELA_L + x];
            rgb[0] += (int)(px & 0xFF);
            rgb[1] += (int)((px >> 8) & 0xFF);
            rgb[2] += (int)((px >> 16) & 0xFF);
        }
    for (int k = 0; k < 3; k++) rgb[k] /= 64;
}

static int PiorDiferenca(const int *rgb, int r, int g, int b)
{
    int p = abs(rgb[0] - r);
    if (abs(rgb[1] - g) > p) p = abs(rgb[1] - g);
    if (abs(rgb[2] - b) > p) p = abs(rgb[2] - b);
    return p;
}
#endif

/* 1 = o programa foi reiniciado pela volta da demonstração ao título (o argumento "titulo"): sem a abertura e a intro */
static int s_volta_titulo;

static void TocarAbertura(framebuffer_t *frame, zbuffer_t *z, void *arena, int arena_bytes)
{
    if (s_volta_titulo) {
        Log("PS2ENGINE:ABERTURATEST SKIP a volta ao titulo pula a abertura");
        return;
    }
    if (g_AberturaCount <= 0) {
#if defined(PS2_ENTREGA) && !defined(PS2_DESENHO_PS2GL)
        if (!s_pad_ok || (LerControle() & (PAD_START | PAD_CROSS)) == 0) {
            for (int fr = 0; fr < 150; fr++) {
                float brilho = 0.0f, escala = 1.0f;
                char tit[64] = "";
                if (!Abertura_BootEstilizado(fr, &brilho, &escala, tit, sizeof tit)) break;
                int alvo = s_mostrando == s_telas[0] ? s_telas[1] : s_telas[0];
                frame->address = (unsigned)alvo;
                ApontarFrame(frame);
                int r = (int)(12.0f * brilho), g = (int)(18.0f * brilho), b = (int)(36.0f * brilho);
                Mpeg_ImagemDesenhar(frame, z, (unsigned char)r, (unsigned char)g, (unsigned char)b, (int)(brilho * 128.0f));
                graph_wait_vsync();
                MostrarEndereco(frame, alvo);
                if (s_pad_ok && (LerControle() & (PAD_START | PAD_CROSS)) != 0) break;
            }
        }
#endif
        Log("PS2ENGINE:ABERTURATEST SKIP o projeto nao tem abertura em fases (o \"abertura\" do ps2projeto.json)");
        return;
    }
#ifdef PS2_DESENHO_PS2GL
    (void)frame;
    (void)z;
    (void)arena;
    (void)arena_bytes;
    Log("PS2ENGINE:ABERTURATEST SKIP no ps2gl a abertura em fases nao toca (o GS e da biblioteca)");
#else
    char tm[240];
    int logica = Abertura_Teste(tm, sizeof tm), conferidas = 0, certas = 0, pulou = 0;
    int segurando = s_pad_ok && (LerControle() & (PAD_START | PAD_CROSS)) != 0;
    for (int i = 0; i < g_AberturaCount && i < ABERTURA_FASES && !pulou; i++) {
        const Ps2FaseAbertura *f = &g_Abertura[i];
        int l = 0, a = 0, tem = 0;
        if (f->imagem) {
            const Ps2ImagemIa *im = Imagem_Achar(f->imagem);
            if (!im) Log("PS2ENGINE:ABERTURA fase %d: a imagem %s nao esta em assets/telas", i + 1, f->imagem);
            else {
                Mpeg_EmprestarArena(arena, arena_bytes);
                tem = Mpeg_ImagemAbrir(im->dados, im->tamanho, z, &l, &a);
                Mpeg_EmprestarArena(0, 0);
                if (!tem) Log("PS2ENGINE:ABERTURA fase %d: a imagem %s nao abriu: %s", i + 1, f->imagem, Mpeg_Erro());
            }
        }
        int total = Abertura_Quadros(f), meio = f->aparecer + f->ficar / 2, fade[3] = { 0, 0, 0 };
        Log("PS2ENGINE:ABERTURA fase %d de %d (%d quadros, curva %s, imagem %s %dx%d)", i + 1, g_AberturaCount, total,
            f->curva == ABERTURA_SUAVE ? "suave" : "linear", f->imagem ? f->imagem : "nenhuma", l, a);
        for (int fr = 0; fr < total; fr++) {
            int alvo = s_mostrando == s_telas[0] ? s_telas[1] : s_telas[0];
            frame->address = (unsigned)alvo;
            ApontarFrame(frame);
            Mpeg_ImagemDesenhar(frame, z, f->r, f->g, f->b, Abertura_Brilho(f, fr));
            if (fr == meio && (!f->imagem || tem)) {
                int rgb[3];
                MeioDaTela(frame, rgb);
                int pior = PiorDiferenca(rgb, f->centro[0], f->centro[1], f->centro[2]);
                /* e no meio do aparecer (se ele tem 8 quadros ou mais), o mesmo meio com o brilho da curva naquele quadro */
                int meio_fade = f->aparecer / 2, br = Abertura_Brilho(f, meio_fade);
                if (f->aparecer >= 8) {
                    int pf = PiorDiferenca(fade, f->centro[0] * br / 128, f->centro[1] * br / 128, f->centro[2] * br / 128);
                    if (pf > pior) pior = pf;
                }
                conferidas++;
                if (pior <= 24) certas++;
                Log("PS2ENGINE:ABERTURA fase %d no quadro %d: o meio da tela %d,%d,%d (esperado %d,%d,%d); no quadro %d do aparecer, com o brilho %d de 128: %d,%d,%d",
                    i + 1, fr, rgb[0], rgb[1], rgb[2], f->centro[0], f->centro[1], f->centro[2], meio_fade, br, fade[0], fade[1], fade[2]);
            }
            if (fr == f->aparecer / 2 && (!f->imagem || tem)) MeioDaTela(frame, fade);
            graph_wait_vsync();
            MostrarEndereco(frame, alvo);
            if (s_pad_ok && g_AberturaPular) {
                u32 b = LerControle() & (PAD_START | PAD_CROSS);
                if (!b) segurando = 0;
                else if (!segurando) {
                    pulou = 1;
                    break;
                }
            }
        }
        Mpeg_ImagemFechar();
    }
    if (pulou && conferidas < g_AberturaCount)
        Log(logica && certas == conferidas ? "PS2ENGINE:ABERTURATEST SKIP o jogador pulou a abertura (%d de %d fases conferidas, certas); %s"
                                           : "PS2ENGINE:ABERTURATEST FAIL o jogador pulou a abertura: %d de %d fases conferidas certas; %s",
            certas, conferidas, tm);
    else
        Log(logica && certas == conferidas && conferidas == g_AberturaCount
                ? "PS2ENGINE:ABERTURATEST OK %d de %d fases com a cor certa no meio da tela; %s"
                : "PS2ENGINE:ABERTURATEST FAIL %d de %d fases com a cor certa no meio da tela; %s",
            certas, g_AberturaCount, tm);
#endif
}

/* EF62: 1 se os botões pedem o reset pelo controle (L1+L2+R1+R2+START+SELECT juntos), só no jogo */
static inline int ResetPedido(u32 botoes, int estado)
{
    const u32 reset = PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_START | PAD_SELECT;
    return (botoes & reset) == reset && estado == FLUXO_JOGO;
}

#if defined(PS2_MENU) && !defined(PS2_FITA_GRAVAR) && !defined(PS2_FITA_REPETIR)
/* O modo demonstração (M12, demo.h): a fita DEMO.BIN do disco (o disco/DEMO.BIN do projeto) ou do host:DEMO.BIN, lida
 * na hora (a memória volta logo: a fita fica nas entradas do fita.c). Devolve os quadros dela ou 0. */
static int DemoCarregar(const char *origem)
{
    unsigned char *buf = 0;
    int n = 0;
    if (TemDados(origem) && (n = Disco_Tamanho("DEMO.BIN")) > 0 && (buf = (unsigned char *)malloc((size_t)n)) != 0) {
        if (Disco_Ler("DEMO.BIN", buf, n) != n) n = 0;
    } else {
        n = 0;
        int fd = open("host:DEMO.BIN", O_RDONLY);
        if (fd >= 0) {
            n = (int)lseek(fd, 0, SEEK_END);
            lseek(fd, 0, SEEK_SET);
            if (n > 0 && (buf = (unsigned char *)malloc((size_t)n)) != 0) {
                if ((int)read(fd, buf, (size_t)n) != n) n = 0;
            } else n = 0;
            close(fd);
        }
    }
    int quadros = buf && n > 0 ? Fita_Demo(buf, n) : 0;
    free(buf);
    return quadros;
}

/* o controle deste quadro tirado da fita da demonstração (os botões, os eixos, as pressões e os lutadores) */
static u32 DemoNoQuadro(void)
{
    FitaQuadro q;
    memset(&q, 0, sizeof q);
    Fita_Quadro(&q);
    g_Controle.botoes = q.botoes;
    g_Controle.lx = (float)q.lx / 127.0f;
    g_Controle.ly = (float)q.ly / 127.0f;
    g_Controle.rx = (float)q.rx / 127.0f;
    g_Controle.ry = (float)q.ry / 127.0f;
    memcpy(g_Controle.pressao, q.pressao, sizeof q.pressao);
    for (int k = 0; k < 4; k++) Lut_PorBotoes(k, q.lut[k]);
    return q.botoes;
}

/* A volta ao título: o programa começa de novo (o LoadExecPS2 do próprio ELF, com o argumento "titulo", que pula a
 * abertura e a intro), com o IOP zerado antes, como no boot pelo disco. Só volta daqui se o reinício falhou. */
static void VoltarAoTitulo(const char *origem)
{
    static char arg[] = "titulo";
    char *args[1] = { arg };
    LogDescarregar(1); /* AEC3: o boot seguinte lê o registro de volta (LogContinuar) */
    Quadro_Esperar();
    dma_channel_wait(DMA_CHANNEL_GIF, 0);
    dma_channel_wait(DMA_CHANNEL_VIF1, 0);
    SifIopReset("", 0);
    while (!SifIopSync())
        ;
    SifInitRpc(0);
    SifExitRpc();
    LoadExecPS2(origem, 1, args);
}
#endif

/* P11 (14/11/2026): cada lugar novo que alocou dentro do laço do jogo vai para o registro uma vez (o endereço de volta: o
 * gate acha a função pelo mapa do ELF), e o resumo no quadro 330 diz quantas chamadas foram */
static int s_malloc_base; /* as chamadas até o quadro 2 (a montagem da 1ª sala) */
static int s_malloc_vezes2[MALLOC_CONTA_QUEM]; /* as vezes de cada lugar até o quadro 2 */

/* no quadro 2: guarda as vezes de cada lugar (a montagem da sala); no 330, cada lugar que alocou depois disso */
static void MallocContaQuadro2(void)
{
    const int *vezes;
    int n = MallocConta_Lugares(0, 0, &vezes);
    s_malloc_base = MallocConta_Total();
    for (int i = 0; i < n; i++) s_malloc_vezes2[i] = vezes[i];
}

static void MallocContaDepois(void)
{
    void *const *quem;
    const size_t *tam;
    const int *vezes;
    int n = MallocConta_Lugares(&quem, &tam, &vezes);
    for (int i = 0; i < n; i++)
        if (vezes[i] > s_malloc_vezes2[i])
            Log("PS2ENGINE:MALLOCQUADRO depois do quadro 2: %d vezes por 0x%08X (%u bytes na 1a)", vezes[i] - s_malloc_vezes2[i],
                (unsigned)(u32)quem[i], (unsigned)tam[i]);
}

static void MallocContaNovos(int quadro)
{
    static int vistos;
    void *const *quem;
    const size_t *tam;
    const int *vezes;
    int n = MallocConta_Lugares(&quem, &tam, &vezes);
    /* os lugares da montagem da 1ª sala (quadros 1 e 2) não vão linha a linha: no Farol eram ~25 linhas e o registro
     * enchia antes do fim da rota; o que importa (o que aloca depois) sai aqui e no resumo do quadro 330 */
    if (quadro <= 2) {
        vistos = n;
        return;
    }
    for (; vistos < n; vistos++)
        Log("PS2ENGINE:MALLOCQUADRO lugar no quadro %d: %u bytes por 0x%08X", quadro, (unsigned)tam[vistos], (unsigned)(u32)quem[vistos]);
}

int main(int argc, char *argv[])
{
    Mapa_ZerarArena(); /* os vetores grandes da arena do nível (DT-105): o crt0 só zera o bss */
    const char *origem = argc > 0 && argv[0] ? argv[0] : "";
    framebuffer_t frame;
    zbuffer_t z;
    SifInitRpc(0);
    PersIa_UsarEmbutido(); /* o personagem do ELF; no disco, o TestePacote troca pelo do pacote */
    /* A BIOS de um PS2 de verdade (o LOADFILE da ROM) não carrega módulo do IOP que está na memória do EE, e é assim
     * que o som (libsd/audsrv dentro do ELF) é carregado: sem o remendo do ps2sdk, o SifExecModuleBuffer trava no
     * console (e no PCSX2 com a BIOS dele; o Play! tem BIOS própria e não precisa). */
    int lmb = sbv_patch_enable_lmb(), prefixo = sbv_patch_disable_prefix_check();
    s_volta_titulo = argc > 1 && argv[1] && strcmp(argv[1], "titulo") == 0;
    if (s_volta_titulo) LogContinuar();
    Telem_CentralArg(argc, argv, LogCentral); /* ES16: aberto pela Central PRDS, SELECT + START por 2 s voltam a ela */
#ifndef JOGO_VERSAO
#define JOGO_VERSAO ""
#endif
    /* ES11 (29/11): a versão (o commit e a data) no registro do boot, que o relatório guarda */
    Log("PS2ENGINE:BOOT_OK modelo 3D, ps2sdk (%s)%s versao %s", origem, s_volta_titulo ? " (de novo: a volta da demonstracao ao titulo)" : "",
        JOGO_VERSAO[0] ? JOGO_VERSAO : "?");
#ifdef PS2_ASSETS_DISCO
    /* item 55, E6: fora do disco (a aba Apps do OPL, o host: do PC), os arquivos ao lado do ELF */
    if (!Disco_NoDisco(origem) && Disco_Origem(origem)) Log("PS2ENGINE:PASTA os arquivos do jogo vem da pasta do ELF: %s", Disco_Raiz());
#endif
#ifdef PS2_DEPURAR
    /* o build de depuração (make DEPURAR=1): o ps2gdb para o jogo aqui e espera o GDB do PC na porta 12; depois dos
     * pontos de parada, "continue" no GDB segue o jogo */
    Log("PS2ENGINE:GDB esperando o GDB do PC na porta 12 (build de depuracao)");
    gdb_stub_main(0, 0);
#endif
    if (lmb == 0 && prefixo == 0) Log("PS2ENGINE:IOPPATCH OK LOADFILE da ROM remendado (modulos da memoria do EE)");
    else Log("PS2ENGINE:IOPPATCH SKIP o IOP nao tem o LOADFILE da ROM (emulador com BIOS propria): lmb %d, prefixo %d", lmb, prefixo);
    Pacote_UsarEmbutidos();

#ifdef PS2_DESENHO_PS2GL
    /* o desenho pelo ps2gl ("desenho": "ps2gl"): ele cuida do GS inteiro (as duas telas, o zbuffer e as texturas) */
    int paginas = 0;
    memset(&z, 0, sizeof z);
    if (!Gl_Iniciar(&frame, &paginas)) {
        Log("PS2ENGINE:INIT_FAIL o ps2gl nao iniciou");
        SleepThread();
    }
    Log("PS2ENGINE:INIT_GS_OK %dx%d 32 bits, zbuffer 32 bits (ps2gl)", TELA_L, TELA_A);
    Doutor_Iniciar(Log, 0, 0);
    if (paginas <= 512) Log("PS2ENGINE:VRAMTEST OK ps2gl: duas telas, o zbuffer e as vagas das texturas em %d de 512 paginas de 8 KB", paginas);
    else Log("PS2ENGINE:VRAMTEST FAIL ps2gl: %d paginas de 512", paginas);
#else
    dma_channel_initialize(DMA_CHANNEL_GIF, NULL, 0);
    dma_channel_fast_waits(DMA_CHANNEL_GIF);
    IniciarGs(&frame, &z);
    IniciarDesenho(&frame, &z);
    Ps2Hw_Iniciar();
    Doutor_Iniciar(Log, &frame, &z);
#ifdef PS2_TELA16
    Log("PS2ENGINE:INIT_GS_OK %dx%d 16 bits com pontilhado, zbuffer 16 bits", TELA_L, TELA_A);
#else
    Log("PS2ENGINE:INIT_GS_OK %dx%d 32 bits, zbuffer 32 bits", TELA_L, TELA_A);
#endif
#endif
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:VIDEOMODO OK 480i pelo ps2gl (ele cuida do GS)");
#elif defined(PS2_480P)
    Video480p(&frame);
    Log("PS2ENGINE:VIDEOMODO OK 480p desde o comeco (\"modoVideo\": \"480p\"; so pelo cabo componente)");
#elif defined(PS2_SEM_480P)
    Log("PS2ENGINE:VIDEOMODO OK 480i entrelacado com o filtro anti-tremor (sem a troca para 480p)");
#else
    Log("PS2ENGINE:VIDEOMODO OK 480i entrelacado com o filtro anti-tremor; segurando triangulo + X nos primeiros 3 s passa para 480p");
#endif
    /* a tela de crash (8.8): os tratadores das exceções de erro da CPU, desenhando nesta tela */
    int crash_causas = Crash_Iniciar(&frame, &z);
    (void)crash_causas;
    Disco_AvisoFuncao(Crash_Aviso); /* EF4 (21/11): o aviso da tampa aberta e do erro de leitura do DVD */
#ifdef PS2_DESENHO_VU1
    /* o desenho pela VU1 (ps2projeto.json "desenho": "vu1"): o microprograma vai para a VU1 antes do primeiro quadro */
    if (!Vu1_Iniciar()) Log("PS2ENGINE:VU1TEST FAIL sem memoria para os pacotes da VIF1");
    else {
#ifndef PS2_ENTREGA /* a ISO de entrega (ENTREGA=sim): sem os autotestes no boot (o console travava no meio deles, 17/11) */
        char skin_msg[300];
        int skin_ok = Vu1_TesteSkin(skin_msg, sizeof skin_msg);
        Log(skin_ok ? "PS2ENGINE:SKINVU OK %s" : "PS2ENGINE:SKINVU FAIL %s", skin_msg);
        int skin4_ok = Vu1_TesteSkin4(skin_msg, sizeof skin_msg); /* I2: 3 e 4 ossos pela Skin4Luz */
        Log(skin4_ok ? "PS2ENGINE:SKIN4VU OK %s" : "PS2ENGINE:SKIN4VU FAIL %s", skin_msg);
        int luz_ok = Vu1_TesteLuz(skin_msg, sizeof skin_msg);
        Log(luz_ok ? "PS2ENGINE:LUZTEST OK %s" : "PS2ENGINE:LUZTEST FAIL %s", skin_msg);
        /* LUZHLTEST (P12): o Half-Lambert pelas entradas com luz da VU1, igual à conta do EE */
        int hl_ok = Vu1_TesteLuzHL(skin_msg, sizeof skin_msg);
        Log(hl_ok ? "PS2ENGINE:LUZHLTEST OK %s" : "PS2ENGINE:LUZHLTEST FAIL %s", skin_msg);
        /* CELVU (item 55, E1): a luz em faixas pelas entradas novas da VU1, igual à conta do EE */
        int cel_ok = Vu1_TesteCel(skin_msg, sizeof skin_msg);
        Log(cel_ok ? "PS2ENGINE:CELVU OK %s" : "PS2ENGINE:CELVU FAIL %s", skin_msg);
        /* VU1CASCO (DT-225): o descarte das faces de um lado por triângulo na entrada do casco do contorno */
        int casco_ok = Vu1_TesteCasco(skin_msg, sizeof skin_msg);
        Log(casco_ok ? "PS2ENGINE:VU1CASCO OK %s" : "PS2ENGINE:VU1CASCO FAIL %s", skin_msg);
        int folha_ok = Vu1_TesteFolhagem(skin_msg, sizeof skin_msg);
        Log(folha_ok ? "PS2ENGINE:FOLHAGEMVU OK %s" : "PS2ENGINE:FOLHAGEMVU FAIL %s", skin_msg);
        /* VU1PREFIXO (P09): nenhum lote passa do meio buffer da VU1, qualquer que seja o prefixo GIF */
        int prefixo_ok = Vu1_TestePrefixo(skin_msg, sizeof skin_msg);
        Log(prefixo_ok ? "PS2ENGINE:VU1PREFIXO OK %s" : "PS2ENGINE:VU1PREFIXO FAIL %s", skin_msg);

        /* o TPC da VU1 (DT-101): onde ela parou, lido pela VU0 como a tela de crash lê */
        int tpc_ok = Vu1_TesteTpc(skin_msg, sizeof skin_msg);
        if (tpc_ok < 0) Log("PS2ENGINE:VU1TPC SKIP o emulador nao mapeia os registradores da VU1 na VU0 (0x4xx; o Play!): %s", skin_msg);
        else Log(tpc_ok ? "PS2ENGINE:VU1TPC OK %s" : "PS2ENGINE:VU1TPC FAIL %s", skin_msg);
        /* o morph pela VU1 (DT-102): skin + 2 alvos de morph + luz, igual à conta do EE */
        int morph_ok = Vu1_TesteMorph(skin_msg, sizeof skin_msg);
        Log(morph_ok ? "PS2ENGINE:MORPHVU OK %s" : "PS2ENGINE:MORPHVU FAIL %s", skin_msg);
        /* o UCAB (2.2): o mesmo pacote com cache e pelo espelho acelerado, igual na RAM; e se o jogo usa */
        int ucab_ok = Vu1_TesteUcab(skin_msg, sizeof skin_msg);
        Log(ucab_ok ? "PS2ENGINE:UCABTEST OK %s" : "PS2ENGINE:UCABTEST FAIL %s", skin_msg);
        /* o recorte na VU1 (item 24): a saída igual à conta do EE */
        int rec_ok = Vu1_TesteRecorte(skin_msg, sizeof skin_msg);
        Log(rec_ok ? "PS2ENGINE:RECORTEVU OK %s" : "PS2ENGINE:RECORTEVU FAIL %s", skin_msg);
        /* o skin com o recorte na VU1 (DT-300): o personagem que cruza o plano próximo cortado, igual ao skin e ao recorte do EE */
        int srec_ok = Vu1_TesteSkinRecorte(skin_msg, sizeof skin_msg);
        Log(srec_ok ? "PS2ENGINE:SKINRECORTEVU OK %s" : "PS2ENGINE:SKINRECORTEVU FAIL %s", skin_msg);
#endif
    }
#else
    Log("PS2ENGINE:SKINVU SKIP o desenho nao e pela VU1 da engine (\"desenho\": \"ee\" ou \"ps2gl\"): o skin fica no EE");
    Log("PS2ENGINE:CELVU SKIP o desenho nao e pela VU1 da engine: a luz em faixas e das entradas novas da VU1 (item 55)");
    Log("PS2ENGINE:LUZTEST SKIP o desenho nao e pela VU1 da engine: a luz e a conta do EE (Luz_Cores)");
    Log("PS2ENGINE:LUZHLTEST SKIP o desenho nao e pela VU1 da engine: o Half-Lambert e a conta do EE (Luz_CoresHalfLambert)");
    Log("PS2ENGINE:VU1TPC SKIP o desenho nao e pela VU1 da engine (a tela de crash le o TPC do mesmo jeito)");
    Log("PS2ENGINE:MORPHVU SKIP o desenho nao e pela VU1 da engine: o morph e a conta do EE (Personagem_SkinEE)");
    Log("PS2ENGINE:RECORTEVU SKIP o desenho nao e pela VU1 da engine");
    Log("PS2ENGINE:SKINRECORTEVU SKIP o desenho nao e pela VU1 da engine");
#endif
#ifdef PS2_LUZ_HL
    /* P12: o build LUZ=hl começa no Half-Lambert (para a foto lado a lado com o SH); o jogo troca pelo ps2.luz_modo */
    Luz_Modo(LUZ_HALF_LAMBERT);
    Log("PS2ENGINE:LUZMODO half_lambert (LUZ=hl)");
#endif
#ifndef PS2_ENTREGA
#ifndef PS2_DESENHO_PS2GL
    TesteVram(&frame, &z);
#endif
    {
        char dmsg[300];
        int dok = Doutor_Teste(dmsg, sizeof dmsg);
        Log(dok ? "PS2ENGINE:DOUTORTEST OK %s" : "PS2ENGINE:DOUTORTEST FAIL %s", dmsg);
        int mok = Doutor_Memoria(dmsg, sizeof dmsg);
        Log(mok ? "PS2ENGINE:MEMMAPA OK %s" : "PS2ENGINE:MEMMAPA FAIL %s", dmsg);
        /* o mapa dos 32 MB (DT-105): o ELF, o heap, a arena do nível e a pilha nos lugares do linkfile */
        int mapa_ok = Mapa_Teste(dmsg, sizeof dmsg);
        Log(mapa_ok ? "PS2ENGINE:MAPATEST OK %s" : "PS2ENGINE:MAPATEST FAIL %s", dmsg);
    }
    TesteMatematica();
    TesteJogador();
    {
        /* LUTADORTEST (item 55, E3 + E7): os lutadores em ponto fixo (o gate refaz a conta em Python); DADOSTEST: o ps2.dados */
        char lm[300];
        int lt = Lut_Teste(lm, sizeof lm);
        Log(lt ? "PS2ENGINE:LUTADORTEST OK %s" : "PS2ENGINE:LUTADORTEST FAIL %s", lm);
        int dt = Dados_Teste(lm, sizeof lm);
        Log(dt > 0 ? "PS2ENGINE:DADOSTEST OK %s" : (dt < 0 ? "PS2ENGINE:DADOSTEST SKIP %s" : "PS2ENGINE:DADOSTEST FAIL %s"), lm);
    }
    TesteAnimacao();
#endif
    TestePacote(origem); /* (antes do personagem: no disco, ele vem do pacote) */
    /* HE13 (22/11): o heap usado depois de cada marco do boot e de cada sala (o tools/verify/memoria_modulos.py faz a conta) */
    Log("PS2ENGINE:MEMETAPA pacote heap %u KB", (unsigned)(Doutor_HeapUsado() / 1024u));
#ifdef PS2_RELATORIO
    {
        /* a versão de teste: o RELATORIO/ ao lado do ELF (no pendrive, pela aba Apps do OPL), já com o boot até aqui */
        static const RelAcoes rel = { Log, RelRegistro, RelFoto };
        Rel_Iniciar(&rel, Disco_Raiz());
        Rel_Marco("o pacote do disco lido");
        Telem_Iniciar(LogTelem); /* PRDS: as linhas PRDS:POS e PRDS:EVT no registro (telemetria.h) */
#ifdef PS2_REDE
        Telem_RedeArg(argc, argv); /* ES16: aberto pela Central PRDS (o argumento PRDS=), as linhas vão também ao PC */
#endif
    }
#endif
#ifndef PS2_ENTREGA
    TestePersonagemIa();
    {
        /* MISTURATEST: a mistura de animações e a inclinação nas curvas (item 52d) */
        char mm[400];
        int mi_ok = Personagem_TesteMistura(mm, sizeof mm);
        Log(mi_ok ? "PS2ENGINE:MISTURATEST OK %s" : "PS2ENGINE:MISTURATEST FAIL %s", mm);
        /* ROSTOTEST (N22): o piscar sozinho e a expressão devagar, na camada do morph */
        int ro_ok = Rosto_Teste(mm, sizeof mm);
        Log(ro_ok ? "PS2ENGINE:ROSTOTEST OK %s" : "PS2ENGINE:ROSTOTEST FAIL %s", mm);
        /* ENTFILMETEST (DT-330): o filme no ator, no relógio do filme */
        int ef_ok = Ent_TesteFilme(mm, sizeof mm);
        Log(ef_ok ? "PS2ENGINE:ENTFILMETEST OK %s" : "PS2ENGINE:ENTFILMETEST FAIL %s", mm);
        /* CLIPETEST (DT-313): o clipe do jogador pelo nome, por cima do estado */
        int cl_ok = Personagem_TesteClipe(mm, sizeof mm);
        Log(cl_ok > 0 ? "PS2ENGINE:CLIPETEST OK %s" : (cl_ok < 0 ? "PS2ENGINE:CLIPETEST %s" : "PS2ENGINE:CLIPETEST FAIL %s"), mm);
        /* MASCARATEST (P28): o clipe por cima só nas pernas, o tronco no estado (diferença 0 nas matrizes) */
        int ms_ok = Personagem_TesteMascara(mm, sizeof mm);
        Log(ms_ok > 0 ? "PS2ENGINE:MASCARATEST OK %s" : (ms_ok < 0 ? "PS2ENGINE:MASCARATEST %s" : "PS2ENGINE:MASCARATEST FAIL %s"), mm);
        /* RAIZTEST (P28): o root motion num personagem de teste: a distância do clipe e o pé apoiado parado */
        int rz_ok = Personagem_TesteRaiz(mm, sizeof mm);
        Log(rz_ok ? "PS2ENGINE:RAIZTEST OK %s" : "PS2ENGINE:RAIZTEST FAIL %s", mm);
    }
    TesteRecorte();
#endif
    s_pad_ok = IniciarControle();
    int usb_ok = Usb_Iniciar(); /* teclado e mouse USB (USBTEST no quadro 60, quando os aparelhos já se apresentaram) */
    if (!usb_ok) Log("PS2ENGINE:USBTEST FAIL %s", Usb_Erro());
    else if (usb_ok == 2) Log("PS2ENGINE:USBTEST SKIP %s", Usb_Erro());
    TesteConsole();
#ifdef PS2_ENTREGA
    /* o cartão de memória (o save e as opções): só iniciar, sem gravar o save de teste */
    if (!Cartao_Iniciar()) Log("ENTREGA: o cartao nao iniciou (MCMAN/MCSERV/mcInit)");
#else
    TesteDisco(origem);
    {
        /* PASTATEST (item 55, E6): a raiz dos arquivos pelo argv[0] (o disco, o pendrive do OPL, o host:, o HDD) */
        char pm[300];
        int pt = Disco_TesteRaiz(pm, sizeof pm);
        Log(pt ? "PS2ENGINE:PASTATEST OK %s" : "PS2ENGINE:PASTATEST FAIL %s", pm);
    }
    TesteCartao();
#endif
    /* a tela de carregamento do projeto (assets/telas/carregando.png, pelo IPU) enquanto o mundo é montado */
    if (Imagem_Achar("carregando")) {
        const Ps2ImagemIa *im = Imagem_Achar("carregando");
        MpegResultado rc;
        int mostrou = Imagem_Tela(im->dados, im->tamanho, &frame, &z, &rc);
        Log(mostrou ? "PS2ENGINE:TELACARREGANDO OK assets/telas/carregando pelo IPU (%dx%d, %d bytes)" : "PS2ENGINE:TELACARREGANDO FAIL o IPU nao abriu (%dx%d, %d bytes)",
            im->largura, im->altura, im->tamanho);
    }

    static Mundo mundo ARENA_NIVEL; /* ~1,4 MB: fora da pilha, na arena do nível (DT-105) */
#if defined(PS2_TELA_LARGA)
    float aspecto = AspectoTela(PS2_TELA_LARGA); /* a tela larga do projeto ("tela_larga": "sim" ou "nao") */
#elif defined(PS2_DESENHO_PS2GL)
    /* a mesma conta do graph_aspect_ratio do libgraph, que só vale depois do graph_initialize (o ps2gl não o chama) */
    float aspecto = (configGetTvScreenType() == TV_SCREEN_169 ? 1.78f : 1.33f) * ((float)TELA_A / (float)TELA_L);
#else
    float aspecto = graph_aspect_ratio();
#endif
#ifdef PS2_MENU
    s_aspecto_projeto = aspecto;
#endif
#ifndef PS2_DESENHO_PS2GL
    /* a fonte vai para a VRAM antes das texturas do jogo (DT-113): com a tela de 32 bits sobra pouco, e um jogo com muitas
     * texturas deixava o texto sem lugar (as texturas que não cabem vão pelo anel; a fonte não tem anel) */
    int texto_bytes = 0, texto_ok = Texto_Iniciar(TELA_L, TELA_A, &texto_bytes);
#endif
    if (!Mundo_Iniciar(&mundo, aspecto)) { /* a proporção da TV, não a dos pixels */
        Log("PS2ENGINE:INIT_FAIL sem memoria para o mundo");
        SleepThread();
    }
    Log("PS2ENGINE:MEMETAPA mundo heap %u KB", (unsigned)(Doutor_HeapUsado() / 1024u));
    /* TERRENO: o mapa de altura do projeto (terreno_ia.c) no lugar do chão de xadrez */
#ifndef PS2_ENTREGA
    if (!Terreno_Existe()) Log("PS2ENGINE:TERRENO SKIP o projeto nao tem terreno (assets/terreno/altura.png): o chao de xadrez da engine");
    else {
        char tmsg[400];
        int tok = Terreno_Teste(tmsg, sizeof tmsg);
        Log(tok ? "PS2ENGINE:TERRENO OK %s" : "PS2ENGINE:TERRENO FAIL %s", tmsg);
        /* TERRPEDACOS (DT-202): os pedaços do setor que cruza a borda (o desenho pela VU1 e só o que cruza pelo EE) */
#ifndef PS2_DESENHO_PS2GL
        int tp = Mundo_TesteTerrPedacos(tmsg, sizeof tmsg);
        Log(tp == 1 ? "PS2ENGINE:TERRPEDACOS OK %s" : (tp < 0 ? "PS2ENGINE:TERRPEDACOS SKIP %s" : "PS2ENGINE:TERRPEDACOS FAIL %s"), tmsg);
#else
        Log("PS2ENGINE:TERRPEDACOS SKIP no ps2gl o terreno vai inteiro pela biblioteca");
#endif
    }
#endif
    /* TEXTEST: as texturas de 8 bits dos objetos da IA (e as paletas) vão para a VRAM que sobra depois da tela */
    int pedidas = 0, tex_bytes = 0, tex_faltou = 0;
    for (int k = 0; k < g_ModelosCount; k++) pedidas += g_Modelos[k].tex_lado > 0;
    int carregadas = Mundo_CarregarTexturas(&mundo, &tex_bytes, &tex_faltou);
    Log("PS2ENGINE:MEMETAPA texturas heap %u KB", (unsigned)(Doutor_HeapUsado() / 1024u));
#ifdef PS2_RELATORIO
    Rel_Marco("o mundo e as texturas na VRAM");
#endif
    if (pedidas == 0) Log("PS2ENGINE:TEXTEST SKIP nenhum objeto com textura");
    else if (tex_faltou > 0 || carregadas + Mundo_TexturasNoAnel() + Mundo_TexturasRepetidas() != pedidas)
        Log("PS2ENGINE:TEXTEST FAIL %d de %d textura(s) na VRAM; %d nao couberam", carregadas, pedidas, tex_faltou);
    else {
        int de4 = 0;
        for (int k = 0; k < g_ModelosCount; k++) de4 += g_Modelos[k].tex_lado > 0 && (g_Modelos[k].tex_bits & 0xFF) == 4;
        Log("PS2ENGINE:TEXTEST OK %d textura(s) na VRAM, %d de 4 bits e %d de 8 (%d bytes com as paletas); %d repetida(s) (HE2); %d pelo anel",
            carregadas, de4, pedidas - de4, tex_bytes, Mundo_TexturasRepetidas(), Mundo_TexturasNoAnel());
    }
#ifdef PS2_DESENHO_PS2GL
    {
        /* GLATORTEX (DT-310): no ps2gl, os atores com a textura deles (uma por tipo e por variação de cor) */
        int pedem = 0;
        for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX; t++) {
            const PersIa *pa = g_AtoresIa[t].p;
            if (pa && pa->tex_lado > 0 && pa->tex && pa->clut && pa->st) pedem += pa->paletas_n >= 2 ? (pa->paletas_n < 4 ? pa->paletas_n : 4) : 1;
        }
        if (pedem == 0) Log("PS2ENGINE:GLATORTEX SKIP nenhum ator com textura");
        else Log(Gl_TexturasAtores() == pedem ? "PS2ENGINE:GLATORTEX OK %d textura(s) de ator no ps2gl (tipo x variacao de cor) de %d"
                                              : "PS2ENGINE:GLATORTEX FAIL %d textura(s) de ator no ps2gl de %d", Gl_TexturasAtores(), pedem);
    }
#endif
#ifdef PS2_ENTREGA
#ifndef PS2_DESENHO_PS2GL
    /* o bloom e os efeitos de tela (no boot de teste, ele inicia dentro do BLOOMTEST) */
    if (!Efeitos_Iniciar(&frame)) Log("ENTREGA: a imagem pequena do bloom nao coube na VRAM");
#endif
#else
#ifdef PS2_DESENHO_VU1
    {
        /* o anel de texturas (Módulo 4 e 8.1): 3 texturas por 2 espaços, lidas da tela */
        char am[300];
        int a_ok = Mundo_TesteAnel(&frame, &z, am, sizeof am);
        Log(a_ok > 0 ? "PS2ENGINE:ANELTEST OK %s" : "PS2ENGINE:ANELTEST FAIL %s", am);
    }
#else
    Log("PS2ENGINE:ANELTEST SKIP o anel de texturas e da cadeia da VU1");
#endif
    {
        /* HE4 (28/11): a transparência dos objetos (o recorte e a mistura pela paleta) */
        char tm[360];
        int t_ok = Mundo_TesteTransparencia(&frame, &z, tm, sizeof tm);
        Log(t_ok > 0 ? "PS2ENGINE:TRANSPTEST OK %s" : (t_ok < 0 ? "PS2ENGINE:TRANSPTEST SKIP %s" : "PS2ENGINE:TRANSPTEST FAIL %s"), tm);
    }
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:TEX4TEST SKIP ps2gl: as texturas de 4 bits viram RGBA no mundo_gl.cpp");
    Log("PS2ENGINE:BLOOMTEST SKIP no ps2gl o GS e da biblioteca");
    Log("PS2ENGINE:NEBLINATEST SKIP no ps2gl o GS e da biblioteca");
    Log("PS2ENGINE:DOFTESTE SKIP no ps2gl o GS e da biblioteca");
    Log("PS2ENGINE:DOFZ SKIP no ps2gl o GS e da biblioteca");
    Log("PS2ENGINE:INSPETORVRAM SKIP no ps2gl a VRAM e da biblioteca");
    Log("PS2ENGINE:MIRATEST SKIP no ps2gl o zbuffer e da biblioteca");
    {
        /* no ps2gl a orwf lê (o RWTEST roda), mas o desenho dos modelos RenderWare é só o da engine */
        char rm[300];
        int rw_id = -1, rw_ok = Rw_Teste(rm, sizeof rm, &rw_id);
        Log(rw_ok ? "PS2ENGINE:RWTEST OK %s" : "PS2ENGINE:RWTEST FAIL %s", rm);
        Rw_Apagar(rw_id);
        Log("PS2ENGINE:RWTELA SKIP no ps2gl o desenho e da biblioteca");
        int na_ok = Rw_TesteNativo(rm, sizeof rm);
        Log(na_ok ? "PS2ENGINE:RWNATIVO OK %s" : "PS2ENGINE:RWNATIVO FAIL %s", rm);
        /* o .txd nativo de PS2 (DT-106): no ps2gl só a leitura (a VRAM é da biblioteca) */
        int tp_ok = Rw_TesteTxdPs2(rm, sizeof rm, 0);
        Log(tp_ok ? "PS2ENGINE:RWTXDPS2 OK %s" : "PS2ENGINE:RWTXDPS2 FAIL %s", rm);
        int ci_ok = Rw_TesteCiclo(rm, sizeof rm, 0); /* P26: no ps2gl sem o .txd (a VRAM é da biblioteca) */
        Log(ci_ok ? "PS2ENGINE:RWCICLO OK %s" : "PS2ENGINE:RWCICLO FAIL %s", rm);
        int se_ok = Rw_TesteSetores(rm, sizeof rm); /* P39: a árvore de setores sem recursão */
        Log(se_ok ? "PS2ENGINE:RWSETOR OK %s" : "PS2ENGINE:RWSETOR FAIL %s", rm);
        /* as salas no ps2gl: a lógica e a memória (o fade não é desenhado: a tela é da biblioteca) */
        int sa_ok = Sala_Teste(0, 0, 0, rm, sizeof rm);
        Log(sa_ok ? "PS2ENGINE:SALATEST OK %s; (no ps2gl sem o fade na tela)" : "PS2ENGINE:SALATEST FAIL %s", rm);
        Log("PS2ENGINE:DIALOGOTELA SKIP no ps2gl os textos da engine nao sao desenhados");
        Log("PS2ENGINE:CREDITOSTELA SKIP no ps2gl os textos da engine nao sao desenhados");
        Log("PS2ENGINE:RWINSTTEST SKIP no ps2gl o desenho e da biblioteca");
        Log("PS2ENGINE:RWALFATEST SKIP no ps2gl o desenho e da biblioteca");
        Log("PS2ENGINE:RWTXDTEST SKIP no ps2gl a VRAM e da biblioteca (as texturas nao sobem)");
        Log("PS2ENGINE:RWTXDTELA SKIP no ps2gl o desenho e da biblioteca");
    }
#else
    {
        /* o bloom (5.1): a imagem pequena na VRAM, depois das texturas, e o teste na tela */
        char bm[300] = "";
        int b_ok = Efeitos_Iniciar(&frame) && Efeitos_TesteBloom(&frame, &z, Tela_Ler, bm, sizeof bm);
        if (!b_ok && bm[0] == 0) snprintf(bm, sizeof bm, "a imagem pequena do bloom nao coube na VRAM");
        Log(b_ok ? "PS2ENGINE:BLOOMTEST OK %s" : "PS2ENGINE:BLOOMTEST FAIL %s", bm);
        int eco_ok = TelaFx_TesteEco(&frame, &z, Tela_Ler, bm, sizeof bm); /* G2: o eco de quadro lido da tela */
        Log(eco_ok ? "PS2ENGINE:ECOTELA OK %s" : "PS2ENGINE:ECOTELA FAIL %s", bm);
        int gr_ok = TelaFx_TesteGradacao(&frame, &z, Tela_Ler, bm, sizeof bm); /* I3: a gradação de cor lida da tela */
        Log(gr_ok ? "PS2ENGINE:GRADACAOTELA OK %s" : "PS2ENGINE:GRADACAOTELA FAIL %s", bm);
        int vi_ok = TelaFx_TesteVinheta(&frame, &z, Tela_Ler, bm, sizeof bm); /* DT-485: a vinheta gradual lida da tela */
        Log(vi_ok ? "PS2ENGINE:VINHETATELA OK %s" : "PS2ENGINE:VINHETATELA FAIL %s", bm);
        int n_ok = Efeitos_TesteNeblina(&frame, &z, mundo.view_screen, Tela_Ler, bm, sizeof bm);
        Log(n_ok ? "PS2ENGINE:NEBLINATEST OK %s" : "PS2ENGINE:NEBLINATEST FAIL %s", bm);
        int nv_ok = Efeitos_TesteNevoa(&frame, &z, Tela_Ler, bm, sizeof bm); /* N25 (28/11): a névoa que anda */
        Log(nv_ok ? "PS2ENGINE:NEVOATEST OK %s" : "PS2ENGINE:NEVOATEST FAIL %s", bm);
        int pf_ok = Efeitos_TesteProfundidade(&frame, &z, mundo.view_screen, Tela_Ler, bm, sizeof bm);
        Log(pf_ok ? "PS2ENGINE:DOFTESTE OK %s" : "PS2ENGINE:DOFTESTE FAIL %s", bm);
        /* a profundidade de campo pelo Z lido como textura (DT-102): o alfa de cada pixel pela paleta do Z dele */
        int pz_ok = Efeitos_TesteProfundidadeZ(&frame, &z, mundo.view_screen, Tela_Ler, bm, sizeof bm);
        if (pz_ok < 0) Log("PS2ENGINE:DOFZ SKIP %s", bm);
        else Log(pz_ok ? "PS2ENGINE:DOFZ OK %s" : "PS2ENGINE:DOFZ FAIL %s", bm);
        /* os modelos RenderWare (item 21): a orwf no EE (o clump e o mundo gravados e lidos de volta) e o desenho */
        int rw_id = -1, rw_ok = Rw_Teste(bm, sizeof bm, &rw_id);
        Log(rw_ok ? "PS2ENGINE:RWTEST OK %s" : "PS2ENGINE:RWTEST FAIL %s", bm);
        int rt_ok = rw_id >= 0 && Mundo_TesteRwTela(&frame, &z, rw_id, bm, sizeof bm);
        Log(rt_ok ? "PS2ENGINE:RWTELA OK %s" : "PS2ENGINE:RWTELA FAIL %s", rw_id >= 0 ? bm : "sem o modelo do RWTEST");
        Rw_Apagar(rw_id);
        /* a geometria nativa de PS2 (item 23): o cubo do librw igual ao comum */
        int na_ok = Rw_TesteNativo(bm, sizeof bm);
        Log(na_ok ? "PS2ENGINE:RWNATIVO OK %s" : "PS2ENGINE:RWNATIVO FAIL %s", bm);
        /* o .txd nativo de PS2 (DT-106): os arquivos do librw lidos iguais e um deles na VRAM */
        int tp_ok = Rw_TesteTxdPs2(bm, sizeof bm, 1);
        Log(tp_ok ? "PS2ENGINE:RWTXDPS2 OK %s" : "PS2ENGINE:RWTXDPS2 FAIL %s", bm);
        int ci_ok = Rw_TesteCiclo(bm, sizeof bm, 0); /* P26: 50 cargas sem o heap crescer (o .txd ficaria na VRAM da sala) */
        Log(ci_ok ? "PS2ENGINE:RWCICLO OK %s" : "PS2ENGINE:RWCICLO FAIL %s", bm);
        int se_ok = Rw_TesteSetores(bm, sizeof bm); /* P39: a árvore de setores sem recursão */
        Log(se_ok ? "PS2ENGINE:RWSETOR OK %s" : "PS2ENGINE:RWSETOR FAIL %s", bm);
        /* as texturas do .txd (item 22): o xadrez de teste no quadrado */
        int tx_id = -1, tx_ok = Rw_TesteTxd(bm, sizeof bm, &tx_id);
        Log(tx_ok ? "PS2ENGINE:RWTXDTEST OK %s" : "PS2ENGINE:RWTXDTEST FAIL %s", bm);
        int tt_ok = tx_id >= 0 && Mundo_TesteRwTxdTela(&frame, &z, tx_id, bm, sizeof bm);
        Log(tt_ok ? "PS2ENGINE:RWTXDTELA OK %s" : "PS2ENGINE:RWTXDTELA FAIL %s", tx_id >= 0 ? bm : "sem o modelo do RWTXDTEST");
        Rw_Apagar(tx_id);
        /* o instancing e o alfa (item 28a/b): o cubo do RWTEST em 9 cópias e a textura com metade transparente */
        {
            char im[80];
            int ci = Rw_DeBuffer(g_RwCuboListaComum, g_RwCuboListaComumTam, 0, 0, 0, im, sizeof im);
            int in_ok = ci >= 0 && Mundo_TesteRwInst(&frame, &z, ci, bm, sizeof bm);
            Log(in_ok ? "PS2ENGINE:RWINSTTEST OK %s" : "PS2ENGINE:RWINSTTEST FAIL %s", ci >= 0 ? bm : im);
            Rw_Apagar(ci);
            int al_id = -1, al_ok = Rw_TesteAlfa(bm, sizeof bm, &al_id);
            al_ok = al_ok && Mundo_TesteRwAlfa(&frame, &z, al_id, bm, sizeof bm);
            Log(al_ok ? "PS2ENGINE:RWALFATEST OK %s" : "PS2ENGINE:RWALFATEST FAIL %s", bm);
            Rw_Apagar(al_id);
        }
        /* as salas isoladas e as portas (item 26b): a troca, a arena e o fade lido da tela */
        int sa_ok = Sala_Teste(&frame, &z, Tela_Ler, bm, sizeof bm);
        Log(sa_ok ? "PS2ENGINE:SALATEST OK %s" : "PS2ENGINE:SALATEST FAIL %s", bm);
        /* a mira (8.3): o Z do centro lido do zbuffer e a distância */
        int mi_ok = Efeitos_TesteMira(&frame, &z, mundo.view_screen, bm, sizeof bm);
        Log(mi_ok > 0 ? "PS2ENGINE:MIRATEST OK %s" : (mi_ok < 0 ? "PS2ENGINE:MIRATEST SKIP %s" : "PS2ENGINE:MIRATEST FAIL %s"), bm);
        /* o inspetor de VRAM (4.3): a grade desenhada e lida da tela */
        int i_ok = Inspetor_Teste(&frame, &z, s_telas[0], Tela_Ler, bm, sizeof bm);
        Log(i_ok ? "PS2ENGINE:INSPETORVRAM OK %s" : "PS2ENGINE:INSPETORVRAM FAIL %s", bm);
    }
    {
        char t4[300];
        int t4ok = Mundo_TesteTex4(&frame, t4, sizeof t4);
        Log(t4ok ? "PS2ENGINE:TEX4TEST OK %s" : "PS2ENGINE:TEX4TEST FAIL %s", t4);
        t4ok = Mundo_TesteMipTela(&frame, t4, sizeof t4); /* F24 */
        Log(t4ok ? "PS2ENGINE:MIPTELA OK %s" : "PS2ENGINE:MIPTELA FAIL %s", t4);
    }
#endif
#ifdef PS2_DESENHO_VU1
    {
        char fv[300];
        int fv_ok = Mundo_TesteFaixaVu(&frame, &z, fv, sizeof fv);
        Log(fv_ok ? "PS2ENGINE:FAIXAVU OK %s" : "PS2ENGINE:FAIXAVU FAIL %s", fv);
        /* os lotes prontos do PACOTE.BIN (item 8): a tela com e sem eles */
        int lp = Mundo_TesteLotePronto(&frame, &z, fv, sizeof fv);
        if (lp < 0) Log("PS2ENGINE:LOTEPRONTO SKIP %s", fv);
        else Log(lp ? "PS2ENGINE:LOTEPRONTO OK %s" : "PS2ENGINE:LOTEPRONTO FAIL %s", fv);
    }
#else
    Log("PS2ENGINE:FAIXAVU SKIP o desenho nao e pela VU1 da engine: o recorte do EE e o ps2gl usam a lista de triangulos");
    Log("PS2ENGINE:LOTEPRONTO SKIP o desenho nao e pela VU1 da engine: os lotes prontos sao da VU1");
#endif
    {
        /* as partículas: a física em todos os desenhos; na VU1, a saída da entrada de partículas igual à conta do EE */
        char pm[300];
        int p_ok = Particulas_Teste(pm, sizeof pm);
#ifdef PS2_DESENHO_VU1
        char pv[300];
        int pv_ok = Vu1_TesteParticulas(pv, sizeof pv);
        Log(p_ok && pv_ok ? "PS2ENGINE:PARTICULATEST OK %s; %s" : "PS2ENGINE:PARTICULATEST FAIL %s; %s", pm, pv);
#elif defined(PS2_DESENHO_PS2GL)
        Log(p_ok ? "PS2ENGINE:PARTICULATEST OK %s; (no ps2gl as particulas nao sao desenhadas)" : "PS2ENGINE:PARTICULATEST FAIL %s", pm);
#else
        Log(p_ok ? "PS2ENGINE:PARTICULATEST OK %s; desenhadas pelo EE (a mesma conta da VU1)" : "PS2ENGINE:PARTICULATEST FAIL %s", pm);
#endif
        int pf_ok = Particulas_TesteFlip(pm, sizeof pm);
        Log(pf_ok ? "PS2ENGINE:PARTFLIPTEST OK %s" : "PS2ENGINE:PARTFLIPTEST FAIL %s", pm);
    }
    {
        /* os sprites 2D no mundo (item 45c): a conta dos cantos, da animação e da projeção, em todos os desenhos */
        char sm[400]; /* + as direções pela câmera (DT-340) */
        int s_ok = Spr_Teste(sm, sizeof sm);
        Log(s_ok ? "PS2ENGINE:SPRITETEST OK %s" : "PS2ENGINE:SPRITETEST FAIL %s", sm);
        /* a camada 2D (item 43g): a lógica, em todos os desenhos */
        int c_ok = C2d_Teste(sm, sizeof sm);
        Log(c_ok ? "PS2ENGINE:CAMADA2DTEST OK %s" : "PS2ENGINE:CAMADA2DTEST FAIL %s", sm);
        /* RELATORIOTEST (18/11): as contas do FPS por sala da versão de teste (relatorio.h), em todos os builds */
        int r_ok = Rel_Teste(sm, sizeof sm);
        Log(r_ok ? "PS2ENGINE:RELATORIOTEST OK %s" : "PS2ENGINE:RELATORIOTEST FAIL %s", sm);
        /* VIGIATEST (MJ1, 24/11): a contagem e o texto da vigia de trava, em todos os builds */
        int vg_ok = Vigia_Teste(sm, sizeof sm);
        Log(vg_ok ? "PS2ENGINE:VIGIATEST OK %s" : "PS2ENGINE:VIGIATEST FAIL %s", sm);
        /* TELEMETRIATEST (19/11, PRDS): os eventos da telemetria numa caminhada simulada (telemetria.h), em todos os builds */
        int t_ok = Telem_Teste(sm, sizeof sm);
        Log(t_ok ? "PS2ENGINE:TELEMETRIATEST OK %s" : "PS2ENGINE:TELEMETRIATEST FAIL %s", sm);
        /* PARAMTEST (CP1, 03/12): os parâmetros do projeto lidos e trocados por sala (jogador.h), em todos os builds */
        int pm_ok = Jogador_ParamTeste(sm, sizeof sm);
        Log(pm_ok ? "PS2ENGINE:PARAMTEST OK %s" : "PS2ENGINE:PARAMTEST FAIL %s", sm);
    }
#ifndef PS2_DESENHO_PS2GL
    {
        char cm[300];
        int c_ok = Crash_Teste(&frame, &z, Tela_Ler, cm, sizeof cm);
        Log(c_ok ? "PS2ENGINE:CRASHTEST OK %s" : "PS2ENGINE:CRASHTEST FAIL %s", cm);
    }
#else
    Log("PS2ENGINE:CRASHTEST SKIP no ps2gl (o tratador fica instalado: %d causas), mas a tela de teste usa a leitura da VRAM da engine", crash_causas);
#endif
    {
        char dm[300]; /* P39: a espera de DMA do quadro desiste no prazo e diz o canal (em todos os desenhos) */
        int d_ok = Esperar_DmaTeste(dm, sizeof dm);
        Log(d_ok ? "PS2ENGINE:DMAESPERA OK %s" : "PS2ENGINE:DMAESPERA FAIL %s", dm);
    }
    {
        /* TELALARGA (8.2c): a escala horizontal da projeção em 16:9 é 0,75 da de 4:3 (o M00 do frustum); e volta */
        float antes = mundo.view_screen[0];
        Mundo_Aspecto(&mundo, AspectoTela(0));
        float m43 = mundo.view_screen[0], m43y = mundo.view_screen[5];
        Mundo_Aspecto(&mundo, AspectoTela(1));
        float m169 = mundo.view_screen[0], m169y = mundo.view_screen[5];
        Mundo_Aspecto(&mundo, aspecto);
        float razao = m169 / m43;
        int ok = fabsf(razao - 0.75f) < 0.001f && m43y == m169y && mundo.view_screen[0] == antes;
        Log(ok ? "PS2ENGINE:TELALARGA OK 16:9 = %.4f da escala horizontal do 4:3 (esperado 0,75; a vertical igual); agora %s" :
                 "PS2ENGINE:TELALARGA FAIL 16:9 = %.4f do 4:3; agora %s",
            (double)razao, aspecto > AspectoTela(0) + 0.01f ? "16:9" : "4:3");
    }
    {
        char im[320];
        int i_ok = Ik_Teste(im, sizeof im), cab = 0, pernas = Personagem_TemIK(&cab);
        Log(i_ok ? "PS2ENGINE:IKTEST OK %s; o personagem: %s%s" : "PS2ENGINE:IKTEST FAIL %s", im,
            pernas ? "2 pernas reconhecidas (o IK dos pes ligado)" : "sem 2 pernas reconhecidas (sem o IK dos pes)",
            cab ? ", com a cabeca (o olhar para)" : ", sem a cabeca");
        int sp_ok = Ik_TesteScratchpad(im, sizeof im); /* I4: o IK no scratchpad, medido pelos contadores */
        Log(sp_ok == 1 ? "PS2ENGINE:IKSPRTEST OK %s" : (sp_ok == 2 ? "PS2ENGINE:IKSPRTEST SKIP %s" : "PS2ENGINE:IKSPRTEST FAIL %s"), im);
        int j_ok = Personagem_TesteIK(im, sizeof im);
        Log(j_ok == 1 ? "PS2ENGINE:IKJOGO OK %s" : (j_ok == 2 ? "PS2ENGINE:IKJOGO SKIP %s" : "PS2ENGINE:IKJOGO FAIL %s"), im);
        TestePoseAoVivo();
        /* IKRAMPA (item 48f): rampas, degraus e os casos degenerados sem NaN nem joelho invertido */
        int r_ok = Ik_TesteRampa(im, sizeof im);
        Log(r_ok ? "PS2ENGINE:IKRAMPA OK %s" : "PS2ENGINE:IKRAMPA FAIL %s", im);
    }
    {
        /* FILMEMAT (item 54a): a matemática do Filme 3D (o SLERP pelo caminho curto, a grade de 59,94/50 Hz pelas amostras
         * do áudio, o Verlet com passo fixo e limite, o centro de massa pela tabela de Dempster), cada uma contra a versão
         * errada do código colado no pedido */
        char fm[256];
        int f_ok = FilmeMat_Teste(fm, sizeof fm);
        Log(f_ok ? "PS2ENGINE:FILMEMAT OK %s" : "PS2ENGINE:FILMEMAT FAIL %s", fm);
    }
    {
        /* SALACICLO (item 48f): 20 trocas de sala com 20 entidades cada, sem crescer a RAM da sala nem o heap */
        char cm[320];
        int c_ok = Sala_TesteCiclo(cm, sizeof cm);
        Log(c_ok ? "PS2ENGINE:SALACICLO OK %s" : "PS2ENGINE:SALACICLO FAIL %s", cm);
    }
    {
        char km[200];
        int k_ok = Controle_Teste(km, sizeof km);
        Log(k_ok ? "PS2ENGINE:CONTROLETEST OK %s" : "PS2ENGINE:CONTROLETEST FAIL %s", km);
        /* 07/11 (o porte do PS1): a troca de botões e o controle solto, na mesma conta */
        int tr_ok = Controle_TesteTroca(km, sizeof km);
        Log(tr_ok ? "PS2ENGINE:REMAPTEST OK %s" : "PS2ENGINE:REMAPTEST FAIL %s", km);
        Log(tr_ok ? "PS2ENGINE:PADSOLTOTEST OK %s" : "PS2ENGINE:PADSOLTOTEST FAIL %s", km);
        int ac_ok = Dialogo_TesteAcessibilidade(km, sizeof km);
        Log(ac_ok ? "PS2ENGINE:ACESSIBILIDADETEST OK %s" : "PS2ENGINE:ACESSIBILIDADETEST FAIL %s", km);
        int cp_ok = Save_TesteCheckpoint(km, sizeof km);
        Log(cp_ok ? "PS2ENGINE:CHECKPOINTTEST OK %s" : "PS2ENGINE:CHECKPOINTTEST FAIL %s", km);
        int vs_ok = VchkStream_Teste(km, sizeof km);
        Log(vs_ok ? "PS2ENGINE:VCHKSTREAMTEST OK %s" : "PS2ENGINE:VCHKSTREAMTEST FAIL %s", km);
        int aq_ok = AnimQ15_Teste(km, sizeof km);
        Log(aq_ok ? "PS2ENGINE:ANIMQ15TEST OK %s" : "PS2ENGINE:ANIMQ15TEST FAIL %s", km);
        int da_ok = Decal_AtlasTeste(km, sizeof km);
        Log(da_ok ? "PS2ENGINE:DECALATLASTEST OK %s" : "PS2ENGINE:DECALATLASTEST FAIL %s", km);
        int rz_ok = Reverb_TesteZonas(km, sizeof km);
        Log(rz_ok ? "PS2ENGINE:REVERBZONATEST OK %s" : "PS2ENGINE:REVERBZONATEST FAIL %s", km);
        int hc_ok = HudCrt_Teste(km, sizeof km);
        Log(hc_ok ? "PS2ENGINE:HUDCRTTEST OK %s" : "PS2ENGINE:HUDCRTTEST FAIL %s", km);
        int ob_ok = Obb_Teste(km, sizeof km);
        Log(ob_ok ? "PS2ENGINE:OBBTEST OK %s" : "PS2ENGINE:OBBTEST FAIL %s", km);
        int vc_ok = VertCompacto_Teste(km, sizeof km);
        Log(vc_ok ? "PS2ENGINE:VERTCOMPACTOTEST OK %s" : "PS2ENGINE:VERTCOMPACTOTEST FAIL %s", km);
        VchkStream_Iniciar(0, 0);
    }
    {
        char zm[200];
        int z_ok = Lz4_Teste(zm, sizeof zm);
        Log(z_ok ? "PS2ENGINE:LZ4TEST OK %s" : "PS2ENGINE:LZ4TEST FAIL %s", zm);
        /* F53: o LZ4 em fatias e a conferência do código */
        char fm[300];
        z_ok = Lz4_TesteFatias(fm, sizeof fm);
        Log(z_ok ? "PS2ENGINE:LZ4FATIAS OK %s" : "PS2ENGINE:LZ4FATIAS FAIL %s", fm);
        z_ok = Vigia_TesteCodigo(fm, sizeof fm);
        Log(z_ok ? "PS2ENGINE:CODIGOTEST OK %s" : "PS2ENGINE:CODIGOTEST FAIL %s", fm);
    }
    {
        /* a colisão por octree com o scratchpad: o teste e a octree do mundo */
        char om[320];
        int o_ok = Octree_Teste(om, sizeof om), nos = 0, caixas = 0;
        int mundo_ok = Mundo_Octree(&nos, &caixas);
        Log(o_ok && mundo_ok ? "PS2ENGINE:OCTREETEST OK %s; o mundo: %d caixas em %d nos" : "PS2ENGINE:OCTREETEST FAIL %s; o mundo: %d caixas em %d nos", om,
            caixas, nos);
    }
    {
        /* o LOD: a redução de uma grade de teste e os níveis que os objetos da IA ganharam */
        char lm[300];
        int l_ok = Lod_Teste(lm, sizeof lm), objs[LOD_NIVEIS], quadro[LOD_NIVEIS];
        Mundo_Lods(objs, quadro);
#ifdef PS2_DESENHO_PS2GL
        Log(l_ok ? "PS2ENGINE:LODTEST OK %s; (no ps2gl os objetos vao sempre no nivel 0)" : "PS2ENGINE:LODTEST FAIL %s", lm);
#else
        Log(l_ok ? "PS2ENGINE:LODTEST OK %s; objetos da IA: %d com nivel 1, %d com nivel 2" : "PS2ENGINE:LODTEST FAIL %s; objetos: %d, %d", lm, objs[1], objs[2]);
#endif
    }
#ifdef PS2_DESENHO_VU1
    {
        char am[300];
        int a_ok = Vu1_TesteAgua(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUATEST OK %s" : "PS2ENGINE:AGUATEST FAIL %s", am);
    }
#else
    Log("PS2ENGINE:AGUATEST SKIP o desenho nao e pela VU1 da engine (a agua vai pelo recorte do EE)");
#endif
#ifndef PS2_DESENHO_PS2GL
    {
        char am[400];
        int a_ok = Mundo_TesteAguaTela(&frame, &z, am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUATELA OK %s" : "PS2ENGINE:AGUATELA FAIL %s", am);
        /* AGUAZ (P25): a água transparente não grava o Z */
        a_ok = Mundo_TesteAguaZ(&frame, &z, am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUAZ OK %s" : "PS2ENGINE:AGUAZ FAIL %s", am);
        /* AGUAFOTOTEST (RV32): a água com a textura de um modelo correndo com a correnteza (ps2.agua_foto) */
        a_ok = Mundo_TesteAguaFoto(&mundo, &frame, &z, am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUAFOTOTEST OK %s" : "PS2ENGINE:AGUAFOTOTEST FAIL %s", am);
        /* AGUABLOCOS (DT-202): o mar em blocos (só o que cruza a borda vai pelo EE) com os mesmos vértices da água inteira */
        a_ok = Mundo_TesteAguaBlocos(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUABLOCOS OK %s" : "PS2ENGINE:AGUABLOCOS FAIL %s", am);
        /* MARTEST (AQ, 17/11): a espuma do mar cobre ~25% e muda com o tempo, o anel se espalha, a correnteza desliza */
        a_ok = Mar_Teste(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:MARTEST OK %s" : "PS2ENGINE:MARTEST FAIL %s", am);
        /* GERSTNERTEST (AQ8): as ondas da malha */
        a_ok = Mar_TesteGerstner(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:GERSTNERTEST OK %s" : "PS2ENGINE:GERSTNERTEST FAIL %s", am);
        /* BOIATEST (AQ9): o bloco boia na altura certa pela densidade, sobe, desce e inclina com a onda */
        a_ok = Mar_TesteBoia(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:BOIATEST OK %s" : "PS2ENGINE:BOIATEST FAIL %s", am);
        /* AGUAJOGTEST (AQ10): o jogador boia na onda, mergulha com o botão, volta sozinho, o fôlego acaba */
        a_ok = Jogador_TesteAgua(am, sizeof am);
        Log(a_ok ? "PS2ENGINE:AGUAJOGTEST OK %s" : "PS2ENGINE:AGUAJOGTEST FAIL %s", am);
    }
#else
    Log("PS2ENGINE:AGUATELA SKIP no ps2gl a agua nao aparece");
#endif
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:LODTELA SKIP no ps2gl os objetos vao sempre no nivel 0");
#else
    {
        char lt[300];
        int lt_ok = Mundo_TesteLodTela(&mundo, &frame, &z, lt, sizeof lt);
        Log(lt_ok ? "PS2ENGINE:LODTELA OK %s" : "PS2ENGINE:LODTELA FAIL %s", lt);
    }
#endif
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:SOMBRATEST SKIP no ps2gl a sombra nao e desenhada");
    Log("PS2ENGINE:SOMBRATELA SKIP no ps2gl a sombra nao e desenhada");
    Log("PS2ENGINE:OCLUSAOTEST SKIP no ps2gl a tela e da biblioteca (a oclusao das salas multiplica as cores do mesmo jeito)");
    Log("PS2ENGINE:SOMBRAPLANAR SKIP no ps2gl a sombra nao e desenhada");
    Log("PS2ENGINE:LANTERNASOMBRA SKIP no ps2gl a sombra nao e desenhada");
    {
        char dm[300];
        int d_ok = Decal_Teste(dm, sizeof dm);
        Log(d_ok ? "PS2ENGINE:DECALTEST OK %s" : "PS2ENGINE:DECALTEST FAIL %s", dm);
        int la_ok = Lanterna_Teste(dm, sizeof dm); /* a lanterna (07/11): a lógica (no ps2gl ela não é desenhada) */
        Log(la_ok ? "PS2ENGINE:LANTERNATEST OK %s" : "PS2ENGINE:LANTERNATEST FAIL %s", dm);
        int cl_ok = Clima_Teste(dm, sizeof dm); /* o clima (07/11): a lógica (no ps2gl ele não é desenhado) */
        Log(cl_ok ? "PS2ENGINE:CLIMATEST OK %s" : "PS2ENGINE:CLIMATEST FAIL %s", dm);
        int tf_ok = TelaFx_Teste(dm, sizeof dm); /* os efeitos de tela (07/11): a lógica (no ps2gl não são desenhados) */
        Log(tf_ok ? "PS2ENGINE:TELAFXTEST OK %s" : "PS2ENGINE:TELAFXTEST FAIL %s", dm);
        /* 07/11 (o porte do PS1, a lógica): o diário de testes, os idiomas, os sustos e o caderno */
        int di_ok = Diario_Teste(dm, sizeof dm);
        Log(di_ok ? "PS2ENGINE:DIARIOTEST OK %s" : "PS2ENGINE:DIARIOTEST FAIL %s", dm);
        int id_ok = Idioma_Teste(dm, sizeof dm);
        Log(id_ok ? "PS2ENGINE:LANGTEST OK %s" : "PS2ENGINE:LANGTEST FAIL %s", dm);
        int su_ok = Sustos_Teste(dm, sizeof dm);
        Log(su_ok ? "PS2ENGINE:SCARETEST OK %s" : "PS2ENGINE:SCARETEST FAIL %s", dm);
        int ca_ok = Caderno_Teste(dm, sizeof dm);
        Log(ca_ok ? "PS2ENGINE:CADERNOTEST OK %s" : "PS2ENGINE:CADERNOTEST FAIL %s", dm);
        int cb_ok = Combate_Teste(dm, sizeof dm);
        Log(cb_ok ? "PS2ENGINE:COMBATETEST OK %s" : "PS2ENGINE:COMBATETEST FAIL %s", dm);
        int hv_ok = HudVida_Teste(dm, sizeof dm);
        Log(hv_ok ? "PS2ENGINE:HUDTEST OK %s" : "PS2ENGINE:HUDTEST FAIL %s", dm);
        int pi_ok = Pilha_Teste(dm, sizeof dm);
        Log(pi_ok ? "PS2ENGINE:PILHATEST OK %s" : "PS2ENGINE:PILHATEST FAIL %s", dm);
        int im_ok = Impacto_Teste(dm, sizeof dm);
        Log(im_ok ? "PS2ENGINE:IMPACTOTEST OK %s" : "PS2ENGINE:IMPACTOTEST FAIL %s", dm);
        int fi_ok = Fisica_Teste(dm, sizeof dm);
        Log(fi_ok ? "PS2ENGINE:FISICATEST OK %s" : "PS2ENGINE:FISICATEST FAIL %s", dm);
        int fo_ok = Fonemas_Teste(dm, sizeof dm);
        Log(fo_ok ? "PS2ENGINE:FONEMASTEST OK %s" : "PS2ENGINE:FONEMASTEST FAIL %s", dm);
        int sv_ok = Save_Teste(dm, sizeof dm);
        Log(sv_ok ? "PS2ENGINE:SAVEVERTEST OK %s" : "PS2ENGINE:SAVEVERTEST FAIL %s", dm);
        Log("PS2ENGINE:DECALTELA SKIP no ps2gl os decals nao sao desenhados");
        int p_ok = Pausa_Teste(dm, sizeof dm);
        Log(p_ok ? "PS2ENGINE:PAUSATEST OK %s" : "PS2ENGINE:PAUSATEST FAIL %s", dm);
        int s3_ok = Som3d_Teste(dm, sizeof dm);
        Log(s3_ok ? "PS2ENGINE:SOM3DTEST OK %s" : "PS2ENGINE:SOM3DTEST FAIL %s", dm);
        int cr_ok = Creditos_Teste(dm, sizeof dm);
        Log(cr_ok ? "PS2ENGINE:CREDITOSTEST OK %s" : "PS2ENGINE:CREDITOSTEST FAIL %s", dm);
        Log("PS2ENGINE:PAUSATELA SKIP no ps2gl a tela e da biblioteca (a pausa so congela)");
    }
#else
    {
        char sm[300];
        /* DIALOGOTELA e CREDITOSTELA: a caixa do diálogo e o título dos créditos lidos da tela. Antes dos testes de desenho
         * (N21, 28/11): depois deles, na tela de 16 bits, o 1º teste de texto falhava com o LANTERNASOMBRA no lugar (a ordem
         * frágil da DT-459) */
        int dlg_ok = texto_ok && Dialogo_TesteTela(&frame, Tela_Ler, sm, sizeof sm);
        Log(dlg_ok ? "PS2ENGINE:DIALOGOTELA OK %s" : "PS2ENGINE:DIALOGOTELA FAIL %s", texto_ok ? sm : "a fonte nao esta na VRAM");
        Creditos_Altura((int)frame.height);
        int crt_ok = texto_ok && Creditos_TesteTela(&frame, Tela_Ler, sm, sizeof sm);
        Log(crt_ok ? "PS2ENGINE:CREDITOSTELA OK %s" : "PS2ENGINE:CREDITOSTELA FAIL %s", texto_ok ? sm : "a fonte nao esta na VRAM");
        int s_ok = Mundo_TesteSombra(&mundo, sm, sizeof sm);
        Log(s_ok ? "PS2ENGINE:SOMBRATEST OK %s" : "PS2ENGINE:SOMBRATEST FAIL %s", sm);
        int sm_ok = Sombra_MapaTeste(sm, sizeof sm);
        Log(sm_ok ? "PS2ENGINE:SOMBRAMAPATEST OK %s" : "PS2ENGINE:SOMBRAMAPATEST FAIL %s", sm);
        int st_ok = Mundo_TesteSombraTela(&frame, &z, sm, sizeof sm);
        Log(st_ok ? "PS2ENGINE:SOMBRATELA OK %s" : "PS2ENGINE:SOMBRATELA FAIL %s", sm);
        /* CONTORNOTELA (item 55, E1): o contorno só fora da silhueta, lido da tela */
        int ct_ok = Mundo_TesteContornoTela(&frame, &z, sm, sizeof sm);
        Log(ct_ok > 0 ? "PS2ENGINE:CONTORNOTELA OK %s" : (ct_ok < 0 ? "PS2ENGINE:CONTORNOTELA SKIP %s" : "PS2ENGINE:CONTORNOTELA FAIL %s"), sm);
        /* OCLUSAOTEST (item 52a): as corridas da oclusão de ambiente, o achar do objeto e o escuro lido da tela */
        int oc_ok = Mundo_TesteOclusao(&frame, &z, sm, sizeof sm);
        Log(oc_ok ? "PS2ENGINE:OCLUSAOTEST OK %s" : "PS2ENGINE:OCLUSAOTEST FAIL %s", sm);
        /* a sombra planar (item 28c): a matriz e a caixa achatada lida da tela */
        int sp_ok = Mundo_TestePlanarTela(&frame, &z, sm, sizeof sm);
        Log(sp_ok ? "PS2ENGINE:SOMBRAPLANAR OK %s" : "PS2ENGINE:SOMBRAPLANAR FAIL %s", sm);
        /* N21: a sombra que a lanterna projeta (a luz pontual, o facho e a caixa crescida lida da tela) */
        int ls_ok = Mundo_TesteLanternaSombraTela(&frame, &z, sm, sizeof sm);
        Log(ls_ok ? "PS2ENGINE:LANTERNASOMBRA OK %s" : "PS2ENGINE:LANTERNASOMBRA FAIL %s", sm);
        /* os decals (item 28d): a lógica e o vermelho lido da tela */
        int d_ok = Decal_Teste(sm, sizeof sm);
        Log(d_ok ? "PS2ENGINE:DECALTEST OK %s" : "PS2ENGINE:DECALTEST FAIL %s", sm);
        int la_ok = Lanterna_Teste(sm, sizeof sm); /* a lanterna (07/11): a origem, a batida na parede e no chão, o cone */
        Log(la_ok ? "PS2ENGINE:LANTERNATEST OK %s" : "PS2ENGINE:LANTERNATEST FAIL %s", sm);
        int cl_ok = Clima_Teste(sm, sizeof sm); /* o clima (07/11): a caixa, as poças, o relâmpago e o trovão */
        Log(cl_ok ? "PS2ENGINE:CLIMATEST OK %s" : "PS2ENGINE:CLIMATEST FAIL %s", sm);
        int tf_ok = TelaFx_Teste(sm, sizeof sm); /* os efeitos de tela (07/11): o corte, o clarão, o grão e o tamanho no pacote */
        Log(tf_ok ? "PS2ENGINE:TELAFXTEST OK %s" : "PS2ENGINE:TELAFXTEST FAIL %s", sm);
        int hl_ok = TelaFx_TesteHdrLut(sm, sizeof sm);
        Log(hl_ok ? "PS2ENGINE:HDRLUTTEST OK %s" : "PS2ENGINE:HDRLUTTEST FAIL %s", sm);
        /* 07/11 (o porte do PS1, a lógica): o diário de testes, os idiomas, os sustos e o caderno */
        int di_ok = Diario_Teste(sm, sizeof sm);
        Log(di_ok ? "PS2ENGINE:DIARIOTEST OK %s" : "PS2ENGINE:DIARIOTEST FAIL %s", sm);
        int id_ok = Idioma_Teste(sm, sizeof sm);
        Log(id_ok ? "PS2ENGINE:LANGTEST OK %s" : "PS2ENGINE:LANGTEST FAIL %s", sm);
        int su_ok = Sustos_Teste(sm, sizeof sm);
        Log(su_ok ? "PS2ENGINE:SCARETEST OK %s" : "PS2ENGINE:SCARETEST FAIL %s", sm);
        int ca_ok = Caderno_Teste(sm, sizeof sm);
        Log(ca_ok ? "PS2ENGINE:CADERNOTEST OK %s" : "PS2ENGINE:CADERNOTEST FAIL %s", sm);
        int cb_ok = Combate_Teste(sm, sizeof sm);
        Log(cb_ok ? "PS2ENGINE:COMBATETEST OK %s" : "PS2ENGINE:COMBATETEST FAIL %s", sm);
        int hv_ok = HudVida_Teste(sm, sizeof sm);
        Log(hv_ok ? "PS2ENGINE:HUDTEST OK %s" : "PS2ENGINE:HUDTEST FAIL %s", sm);
        int pi_ok = Pilha_Teste(sm, sizeof sm);
        Log(pi_ok ? "PS2ENGINE:PILHATEST OK %s" : "PS2ENGINE:PILHATEST FAIL %s", sm);
        int im_ok = Impacto_Teste(sm, sizeof sm);
        Log(im_ok ? "PS2ENGINE:IMPACTOTEST OK %s" : "PS2ENGINE:IMPACTOTEST FAIL %s", sm);
        int fi_ok = Fisica_Teste(sm, sizeof sm);
        Log(fi_ok ? "PS2ENGINE:FISICATEST OK %s" : "PS2ENGINE:FISICATEST FAIL %s", sm);
        int fo_ok = Fonemas_Teste(sm, sizeof sm);
        Log(fo_ok ? "PS2ENGINE:FONEMASTEST OK %s" : "PS2ENGINE:FONEMASTEST FAIL %s", sm);
        int sv_ok = Save_Teste(sm, sizeof sm);
        Log(sv_ok ? "PS2ENGINE:SAVEVERTEST OK %s" : "PS2ENGINE:SAVEVERTEST FAIL %s", sm);
        int dt_ok = Mundo_TesteDecalTela(&frame, &z, sm, sizeof sm);
        Log(dt_ok ? "PS2ENGINE:DECALTELA OK %s" : "PS2ENGINE:DECALTELA FAIL %s", sm);
        /* a pausa (item 28e): a lógica e a tela guardada, escurecida, com o cubo girando */
        int p_ok = Pausa_Teste(sm, sizeof sm);
        Log(p_ok ? "PS2ENGINE:PAUSATEST OK %s" : "PS2ENGINE:PAUSATEST FAIL %s", sm);
        {
            int s3_ok = Som3d_Teste(sm, sizeof sm);
            Log(s3_ok ? "PS2ENGINE:SOM3DTEST OK %s" : "PS2ENGINE:SOM3DTEST FAIL %s", sm);
            int cr_ok = Creditos_Teste(sm, sizeof sm);
            Log(cr_ok ? "PS2ENGINE:CREDITOSTEST OK %s" : "PS2ENGINE:CREDITOSTEST FAIL %s", sm);
        }
        {
            char im[80];
            int ci = Rw_DeBuffer(g_RwCuboListaComum, g_RwCuboListaComumTam, 0, 0, 0, im, sizeof im);
            int pt_ok = ci >= 0 && Mundo_TestePausaTela(&mundo, &frame, &z, ci, sm, sizeof sm);
            Log(pt_ok ? "PS2ENGINE:PAUSATELA OK %s" : "PS2ENGINE:PAUSATELA FAIL %s", ci >= 0 ? sm : im);
            Rw_Apagar(ci);
        }
#ifdef PS2_DESENHO_VU1
        int rt_ok = Mundo_TesteRecorteTela(&mundo, &frame, &z, sm, sizeof sm);
        Log(rt_ok > 0 ? "PS2ENGINE:RECORTETELA OK %s" : "PS2ENGINE:RECORTETELA FAIL %s", sm);
#else
        Log("PS2ENGINE:RECORTETELA SKIP o recorte na VU1 e da VU1 da engine");
#endif
    }
#endif
    {
        char exm[300];
        int mm_ok = HudPs2_TesteMinimap(exm, sizeof exm);
        Log(mm_ok ? "PS2ENGINE:MINIMAP2TEST OK %s" : "PS2ENGINE:MINIMAP2TEST FAIL %s", exm);
        int ar_ok = ArsenalRpg2_Teste(exm, sizeof exm);
        Log(ar_ok ? "PS2ENGINE:ARSENALRPGTEST OK %s" : "PS2ENGINE:ARSENALRPGTEST FAIL %s", exm);
        int fm_ok = Fis2_Teste(exm, sizeof exm);
        Log(fm_ok ? "PS2ENGINE:FISICAMUNDO2TEST OK %s" : "PS2ENGINE:FISICAMUNDO2TEST FAIL %s", exm);
        int tn_ok = Tent2_Teste(exm, sizeof exm);
        Log(tn_ok ? "PS2ENGINE:TENTACULOTEST OK %s" : "PS2ENGINE:TENTACULOTEST FAIL %s", exm);
        int bt_ok = Abertura_TesteBoot(exm, sizeof exm);
        Log(bt_ok ? "PS2ENGINE:BOOTPS2TEST OK %s" : "PS2ENGINE:BOOTPS2TEST FAIL %s", exm);
        int rl_ok = RealismoPs2_Teste(exm, sizeof exm);
        Log(rl_ok ? "PS2ENGINE:REALISMOPS2TEST OK %s" : "PS2ENGINE:REALISMOPS2TEST FAIL %s", exm);
        int bb_ok = BlinnBump_Teste(exm, sizeof exm);
        Log(bb_ok ? "PS2ENGINE:BLINNBUMPTEST OK %s" : "PS2ENGINE:BLINNBUMPTEST FAIL %s", exm);
        int bn_ok = BlinnBump_TesteNormalReal(exm, sizeof exm);
        Log(bn_ok ? "PS2ENGINE:BLINNNORMALTEST OK %s" : "PS2ENGINE:BLINNNORMALTEST FAIL %s", exm);
    }
#ifdef PS2_DESENHO_VU1
    {
        /* o reflexo (5.3): a conta da VU1 igual à do EE e o desenho lido da tela */
        char rm[300];
        int r_ok = Vu1_TesteReflexo(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:REFLEXOVU OK %s" : "PS2ENGINE:REFLEXOVU FAIL %s", rm);
        r_ok = Vu1_TesteRolaUV(rm, sizeof rm); /* ROLAUV (30/11): a textura que corre */
        Log(r_ok ? "PS2ENGINE:ROLAUVTEST OK %s" : "PS2ENGINE:ROLAUVTEST FAIL %s", rm);
        r_ok = Mundo_TesteReflexoTela(&frame, &z, rm, sizeof rm);
        Log(r_ok > 0 ? "PS2ENGINE:REFLEXOTELA OK %s" : "PS2ENGINE:REFLEXOTELA FAIL %s", rm);
        r_ok = Mundo_TesteLuzMapa(&frame, &z, rm, sizeof rm); /* F54: o 2º passe do lightmap */
        Log(r_ok > 0 ? "PS2ENGINE:LUZMAPATEST OK %s" : "PS2ENGINE:LUZMAPATEST FAIL %s", rm);
        r_ok = Mundo_TesteCascas(&frame, &z, rm, sizeof rm); /* F39: a casca do meio */
        Log(r_ok > 0 ? "PS2ENGINE:CASCASTEST OK %s" : "PS2ENGINE:CASCASTEST FAIL %s", rm);
    }
#else
    Log("PS2ENGINE:REFLEXOVU SKIP o reflexo e feito na VU1 da engine");
    Log("PS2ENGINE:ROLAUVTEST SKIP a textura que corre e da VU1 da engine");
    Log("PS2ENGINE:REFLEXOTELA SKIP o reflexo e feito na VU1 da engine");
#endif
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:PARTICULATELA SKIP no ps2gl as particulas nao sao desenhadas");
#else
    {
        char pt[300];
        int pt_ok = Mundo_TesteParticulasTela(&frame, &z, pt, sizeof pt);
        Log(pt_ok ? "PS2ENGINE:PARTICULATELA OK %s" : "PS2ENGINE:PARTICULATELA FAIL %s", pt);
    }
#endif
#ifdef PS2_DESENHO_PS2GL
    Log("PS2ENGINE:SPRITETELA SKIP no ps2gl os sprites 2D nao sao desenhados");
    {
        /* PALETATELA no ps2gl (DT-234): a textura do jogador refeita pela CLUT da variação, lida da tela */
        char pl[300];
        int pl_ok = Gl_TestePaletaTela(&frame, g_PersIa.paletas, g_PersIa.paletas_n, pl, sizeof pl);
        Log(pl_ok < 0 ? "PS2ENGINE:PALETATELA SKIP %s" : (pl_ok ? "PS2ENGINE:PALETATELA OK %s" : "PS2ENGINE:PALETATELA FAIL %s"), pl);
    }
    Log("PS2ENGINE:CABELOTELA SKIP no ps2gl o recorte do cabelo e o teste de alfa do glAlphaFunc (o teste de tela e o da VU1)");
    Log("PS2ENGINE:CAMADA2DTELA SKIP no ps2gl a camada 2D nao e desenhada");
#else
    {
        char st[300];
        int st_ok = Mundo_TesteSpritesTela(&frame, &z, st, sizeof st);
        Log(st_ok ? "PS2ENGINE:SPRITETELA OK %s" : "PS2ENGINE:SPRITETELA FAIL %s", st);
        int ct_ok = Mundo_TesteCamada2dTela(&frame, &z, st, sizeof st);
        Log(ct_ok ? "PS2ENGINE:CAMADA2DTELA OK %s" : "PS2ENGINE:CAMADA2DTELA FAIL %s", st);
        /* PALETATELA (item 53f): a troca de cor por faixa só pela CLUT, lida de volta da tela */
        int pl_ok = Mundo_TestePaletaTela(&frame, &z, st, sizeof st);
        Log(pl_ok < 0 ? "PS2ENGINE:PALETATELA SKIP %s" : (pl_ok ? "PS2ENGINE:PALETATELA OK %s" : "PS2ENGINE:PALETATELA FAIL %s"), st);
        /* CABELOTELA (DT-230): as pontas do cabelo recortadas pelo alfa, lidas da tela */
        int cb_ok = Mundo_TesteCabeloTela(&frame, &z, st, sizeof st);
        Log(cb_ok < 0 ? "PS2ENGINE:CABELOTELA SKIP %s" : (cb_ok ? "PS2ENGINE:CABELOTELA OK %s" : "PS2ENGINE:CABELOTELA FAIL %s"), st);
    }
#endif
#endif /* PS2_ENTREGA */
#ifdef PS2_DESENHO_PS2GL
    int texto_bytes = 0, texto_ok = Gl_TextoIniciar(&texto_bytes);
#endif
    if (!texto_ok) Log("PS2ENGINE:TEXTOTEST FAIL a fonte nao foi para a VRAM (%d letras no atlas)", g_FonteLetrasCount);
    else Log("PS2ENGINE:TEXTOLOAD OK fonte de %d letras na VRAM (%dx%d, %d bytes)", g_FonteLetrasCount, g_FonteLargura, g_FonteAltura, texto_bytes);
#ifdef PS2_ENTREGA
#ifndef PS2_DESENHO_PS2GL
    Creditos_Altura((int)frame.height);
#endif
#else
#ifndef PS2_DESENHO_PS2GL
    Creditos_Altura((int)frame.height);
#endif
    TesteCartaoAB(); /* P32: depois dos testes de tela do texto (DT-459) */
    /* TEXGS depois do DIALOGOTELA e do CREDITOSTELA (08/11): no Play!, depois do retângulo com a textura arrumada para o
     * GS, o desenho direto pelo GIF desses dois testes não aparece na tela lida (a ISO do Farol: 182 ok e 2 falhas); a mesma
     * ISO no PCSX2 passa nos três (189 ok, 0 falhas). É do emulador, não do console: ver a nota de campo ps2-play-texgs. */
#ifndef PS2_DESENHO_PS2GL
    {
        char gm[300];
        int g_ok = Mundo_TesteTexGs(&frame, gm, sizeof gm);
        Log(g_ok == 1 ? "PS2ENGINE:TEXGS OK %s" : (g_ok == 2 ? "PS2ENGINE:TEXGS SKIP %s" : "PS2ENGINE:TEXGS FAIL %s"), gm);
    }
#else
    Log("PS2ENGINE:TEXGS SKIP no ps2gl as texturas viram RGBA");
#endif
    Mundo_Texto(&mundo, 0, 24, 18, "VEKTOR ENGINE - modelo 3D", 128, 128, 128);
    Mundo_Texto(&mundo, 1, 24, TELA_A - 18 - g_FonteLinha, DicaBotoes(), 96, 96, 110);
#endif /* PS2_ENTREGA */
    /* o pacote: um qword por vértice sem textura, 1,5 com textura, os cabeçalhos de cada objeto e o texto */
#ifdef PS2_DESENHO_PS2GL
    int qw = 64; /* no ps2gl o desenho é da biblioteca: o pacote do mundo não é usado (a RAM fica para o vídeo) */
#else
    /* DT-143: o tamanho pelo uso do projeto (o "pacoteKb" do ps2projeto.json, medido pelo PACOTEPICO do percurso e do
     * robô); sem ele, o pior caso de todos os limites. O que um quadro passar do pacote fica de fora (PACOTECHEIO). */
#ifdef PS2_PACOTE_KB
    _Static_assert(PS2_PACOTE_KB * 64 > MUNDO_QWORDS_FIXO + 4096, "o pacoteKb do projeto nao cabe nem a parte fixa do pacote");
    int qw = PS2_PACOTE_KB * 64 < MUNDO_QWORDS ? PS2_PACOTE_KB * 64 : MUNDO_QWORDS;
    const char *qw_de = "o pacoteKb do projeto";
#else
    int qw = MUNDO_QWORDS;
    const char *qw_de = "o pior caso de todos os limites";
#endif
    /* o mínimo pelos personagens com esqueleto (o "personagensNaTela" do projeto: o PERSONAGENS do make; 1 sem ele) */
#ifndef PS2_PERSONAGENS_NA_TELA
#define PS2_PERSONAGENS_NA_TELA 1
#endif
    int pers_tipos, pers_verts, pers_min = Mundo_PacoteMinimoPersonagens(&mundo, PS2_PERSONAGENS_NA_TELA, &pers_tipos, &pers_verts);
    if (qw < pers_min) {
        qw = pers_min < MUNDO_QWORDS ? pers_min : MUNDO_QWORDS;
        qw_de = "subiu para o minimo dos personagens";
    }
#endif
    packet_t *pacotes[2] = { packet_init(qw, PACKET_NORMAL), packet_init(qw, PACKET_NORMAL) };
#ifndef PS2_DESENHO_PS2GL
    /* HE13 (21/11): sem memória para o tamanho pedido, o pacote encolhe pela metade até o mínimo (a parte fixa e os
     * personagens); o que um quadro passar fica de fora (PACOTECHEIO). Antes o jogo seguia com o pacote nulo e a cadeia
     * da VIF1 apontava para 0x10 (o DOUTOR acusava e a tela ficava parada, sem o motivo). */
    int qw_min = MUNDO_QWORDS_FIXO + 4096 > pers_min ? MUNDO_QWORDS_FIXO + 4096 : pers_min, qw_pedido = qw;
    while (!(pacotes[0] && pacotes[1]) && qw > qw_min) {
        if (pacotes[0]) packet_free(pacotes[0]);
        if (pacotes[1]) packet_free(pacotes[1]);
        qw = qw / 2 > qw_min ? qw / 2 : qw_min;
        qw_de = "encolhido por falta de memoria";
        pacotes[0] = packet_init(qw, PACKET_NORMAL);
        pacotes[1] = packet_init(qw, PACKET_NORMAL);
    }
    Mundo_TamanhoPacote(qw);
    Log(pacotes[0] && pacotes[1] ? "PS2ENGINE:PACOTE OK 2 pacotes do quadro de %d KB (%s; o pior caso %d KB, a parte fixa %d KB; o minimo dos personagens %d KB: o jogador e %d copia(s) de %d tipo(s) de ator, %d vertices)"
                                 : "PS2ENGINE:PACOTE FAIL sem memoria para os 2 pacotes do quadro de %d KB (%s; o pior caso %d KB, a parte fixa %d KB; o minimo dos personagens %d KB: o jogador e %d copia(s) de %d tipo(s) de ator, %d vertices)",
        qw / 64, qw_de, MUNDO_QWORDS / 64, MUNDO_QWORDS_FIXO / 64, pers_min / 64, PS2_PERSONAGENS_NA_TELA, pers_tipos, pers_verts);
    if (qw != qw_pedido && pacotes[0] && pacotes[1])
        Log("PS2ENGINE:PACOTE AVISO pedidos %d KB, cabem %d KB: ponha o \"pacoteKb\" do projeto pelo PACOTEPICO", qw_pedido / 64, qw / 64);
    if (!(pacotes[0] && pacotes[1])) {
        static char motivo[160];
        snprintf(motivo, sizeof motivo, "sem memoria para os 2 pacotes do quadro: nem o minimo de %d KB cabe (heap usado %u KB)",
                 qw / 64, (unsigned)(Doutor_HeapUsado() / 1024u));
        Crash_Panico(motivo);
    }
#endif
    /* o quadro dos vídeos (1,15 MB em 640x448) usa o 2º pacote enquanto toca: o jogo não desenha durante o vídeo */
    if (pacotes[1]) Mpeg_EmprestarMemoria(pacotes[1]->data, qw * 16);
    Log("PS2ENGINE:MEMETAPA quadro heap %u KB", (unsigned)(Doutor_HeapUsado() / 1024u)); /* (os 2 pacotes do quadro) */
    if (g_ModelosCount == 0) Log("PS2ENGINE:MODELTEST SKIP o projeto ainda nao tem objetos da Producao IA");
    else Log("PS2ENGINE:MODELTEST OK %d objeto(s) da Producao IA, %d vertices (%s primeiro)", g_ModelosCount, mundo.n_modelos,
                  g_Modelos[0].nome ? g_Modelos[0].nome : "no disco ate a sala");
#ifndef PS2_ENTREGA
    {
        /* OBJETOTEST (item 49a): os objetos posicionados (cópias, giro, escala, colisão, a textura compartilhada) */
        char om[320];
        int o_ok = Mundo_TesteObjetos(&mundo, om, sizeof om);
        Log(o_ok == 1 ? "PS2ENGINE:OBJETOTEST OK %s" : (o_ok < 0 ? "PS2ENGINE:OBJETOTEST SKIP %s" : "PS2ENGINE:OBJETOTEST FAIL %s"), om);
        /* PORTAGIRO (M7, o porte do PS1): o modelo da porta gira 90 graus em volta da dobradiça na troca de sala */
        int pg_ok = Sala_TestePortaModelo(om, sizeof om);
        Log(pg_ok == 1 ? "PS2ENGINE:PORTAGIRO OK %s" : (pg_ok < 0 ? "PS2ENGINE:PORTAGIRO SKIP %s" : "PS2ENGINE:PORTAGIRO FAIL %s"), om);
        /* PAREDETEST (DT-112): as caixas de colisão sem desenho (ps2.parede) */
        int p_ok = Mundo_TesteParedes(&mundo, om, sizeof om);
        Log(p_ok ? "PS2ENGINE:PAREDETEST OK %s" : "PS2ENGINE:PAREDETEST FAIL %s", om);
        /* OCLUSAOSOM (item 52b): o som atrás da parede, pelo raio contra as caixas */
        int oc_ok = Mundo_TesteOclusaoSom(&mundo, om, sizeof om);
        Log(oc_ok ? "PS2ENGINE:OCLUSAOSOM OK %s" : "PS2ENGINE:OCLUSAOSOM FAIL %s", om);
        /* NEBLINACORTE: o corte pelo fim da neblina (o terreno de outra sala atrás da parede não passa pelo EE) */
        int nc_ok = Mundo_TesteCorteNeblina(&mundo, om, sizeof om);
        Log(nc_ok > 0 ? "PS2ENGINE:NEBLINACORTE OK %s" : (nc_ok < 0 ? "PS2ENGINE:NEBLINACORTE SKIP %s" : "PS2ENGINE:NEBLINACORTE FAIL %s"), om);
        /* FPSTEST: a conta do FPS (os quadros de 1 segundo, o pior quadro e o relógio dando a volta) */
        int f_ok = Fps_Teste(om, sizeof om);
        Log(f_ok ? "PS2ENGINE:FPSTEST OK %s" : "PS2ENGINE:FPSTEST FAIL %s", om);
        /* RITMOTEST (item 55, E5): a regra da queda para 30 fps fixos com trabalhos conhecidos */
        int rt_ok = Ritmo_Teste(om, sizeof om);
        Log(rt_ok ? "PS2ENGINE:RITMOTEST OK %s" : "PS2ENGINE:RITMOTEST FAIL %s", om);
        /* LUZASSADATEST (item 49c): a conta da lâmpada, a sombra pela caixa, a ambiente e o teto */
        int l_ok = LuzAssada_Teste(om, sizeof om);
        Log(l_ok ? "PS2ENGINE:LUZASSADATEST OK %s" : "PS2ENGINE:LUZASSADATEST FAIL %s", om);
        /* LUZVIVATEST (RV19): a luz pontual, o piscar e o cone da lanterna calculados por vértice */
        int lv_ok = LuzViva_Teste(om, sizeof om);
        Log(lv_ok ? "PS2ENGINE:LUZVIVATEST OK %s" : "PS2ENGINE:LUZVIVATEST FAIL %s", om);
        /* SONDATEST (F55): as sondas de luz sob uma lâmpada vermelha, a sombra da parede e a mistura das 8 vizinhas */
        int sd_ok = LuzAssada_TesteSondas(om, sizeof om);
        Log(sd_ok ? "PS2ENGINE:SONDATEST OK %s" : "PS2ENGINE:SONDATEST FAIL %s", om);
        /* RAGDOLLTEST (F61): o corpo solto de 2 m, as hastes pela VU0 e pela conta em C, e os ossos seguindo os pontos */
        int rg_ok = Ragdoll_Teste(om, sizeof om);
        Log(rg_ok ? "PS2ENGINE:RAGDOLLTEST OK %s" : "PS2ENGINE:RAGDOLLTEST FAIL %s", om);
        /* COMBINATEST e ENIGMATEST (F49 e F50): combinar, o segredo da inspeção, o cofre e os tubos */
        int cb_ok = Inv_TesteCombinar(om, sizeof om);
        Log(cb_ok ? "PS2ENGINE:COMBINATEST OK %s" : "PS2ENGINE:COMBINATEST FAIL %s", om);
        int en_ok = Enigma_Teste(om, sizeof om);
        Log(en_ok ? "PS2ENGINE:ENIGMATEST OK %s" : "PS2ENGINE:ENIGMATEST FAIL %s", om);
        int e7_ok = Enigma2_Teste7(om, sizeof om);
        Log(e7_ok ? "PS2ENGINE:ENIGMA7TEST OK %s" : "PS2ENGINE:ENIGMA7TEST FAIL %s", om);
        /* ROBOTEST (item 52a): o detector do robô de QA (atravessou, dentro, caiu) numa parede de teste */
        int rb_ok = Mundo_TesteRobo(om, sizeof om);
        Log(rb_ok ? "PS2ENGINE:ROBOTEST OK %s" : "PS2ENGINE:ROBOTEST FAIL %s", om);
        /* ATORTEST (item 49f): os atores animados do atores.json (o vértice do Studio, o clipe de cada estado) */
        int a_ok = Ator_Teste(om, sizeof om);
        Log(a_ok == 1 ? "PS2ENGINE:ATORTEST OK %s" : (a_ok < 0 ? "PS2ENGINE:ATORTEST SKIP %s" : "PS2ENGINE:ATORTEST FAIL %s"), om);
        /* ATORSONSTEST (F7): os sons nos quadros do clipe (a volta do laço, o fim sem laço, o salto grande) */
        int as_ok = Ator_TesteSons(om, sizeof om);
        Log(as_ok ? "PS2ENGINE:ATORSONSTEST OK %s" : "PS2ENGINE:ATORSONSTEST FAIL %s", om);
        /* ATORIK (DT-164): o IK dos pés nos atores (o jogador remoto do online), com o custo por ator */
        static char ik_msg[480];
        int ik_ok = Ator_TesteIK(Relogio, ik_msg, sizeof ik_msg);
        Log(ik_ok == 1 ? "PS2ENGINE:ATORIK OK %s" : (ik_ok < 0 ? "PS2ENGINE:ATORIK SKIP %s" : "PS2ENGINE:ATORIK FAIL %s"), ik_msg);
    }
    {
        /* as faixas de triângulos (faixa.h): o teste da grade e, no desenho pela VU1, as dos objetos da IA */
        char fmsg[200];
        int f_ok = Faixa_Teste(fmsg, sizeof fmsg), soltos = 0, faixa = 0;
        int obj_ok = Mundo_Faixas(&soltos, &faixa);
        Log(f_ok && obj_ok ? "PS2ENGINE:FAIXATEST OK %s; objetos da IA na VU1: %d vertices soltos viraram faixa de %d" :
                             "PS2ENGINE:FAIXATEST FAIL %s; objetos da IA na VU1: %d vertices soltos viraram faixa de %d%s",
            fmsg, soltos, faixa, obj_ok ? "" : " (alguma faixa nao conferiu)");
    }
#endif
    TocarAbertura(&frame, &z, pacotes[0] ? pacotes[0]->data : 0, pacotes[0] ? qw * 16 : 0);
    /* INTRO: o vídeo de abertura do projeto (assets/video/intro.*), antes do jogo (e antes do SOMTEST, que mede o som
     * em quadros do jogo); Start ou X pulam. No disco, ele vem de VIDEO/INTRO.OGV (com o som Vorbis dentro) ou
     * VIDEO/INTRO.M2V (com o som em VIDEO/INTRO.OGG); fora do disco, de dentro do ELF (src/video_intro.c). */
    {
        const unsigned char *vd = 0;
        int vt = 0, formato = VIDEO_THEORA;
        unsigned char *lido = 0;
        static const char *const arq[2] = { "VIDEO/INTRO.OGV", "VIDEO/INTRO.M2V" };
        for (int f = 0; f < 2 && !vd && TemDados(origem) && !s_volta_titulo; f++) {
            if ((vt = Disco_Tamanho(arq[f])) <= 0) continue;
            if ((lido = (unsigned char *)memalign(64, (size_t)((vt + 4 + 2047) & ~2047))) == 0) {
                Log("PS2ENGINE:INTRO FAIL sem memoria para %s (%d bytes; o heap ja chegou a %u KB)", arq[f], vt, (unsigned)(Doutor_HeapUsado() / 1024u));
                continue;
            }
            if (Disco_Ler(arq[f], lido, vt) == vt) {
                vd = lido;
                formato = f;
            } else {
                Log("PS2ENGINE:INTRO FAIL nao leu %s do disco", arq[f]);
                free(lido); /* FR7 (21/11/2026, a revisão dos agy): o buffer da tentativa que falhou */
                lido = 0;
            }
        }
        const unsigned char *sd = 0;
        int st = 0;
        unsigned char *som_lido = 0;
        if (vd && formato == VIDEO_MPEG && (st = Disco_Tamanho("VIDEO/INTRO.OGG")) > 0 && (som_lido = (unsigned char *)malloc((size_t)st)) != 0) {
            if (Disco_Ler("VIDEO/INTRO.OGG", som_lido, st) == st) sd = som_lido;
            else Log("PS2ENGINE:INTRO FAIL nao leu VIDEO/INTRO.OGG do disco");
        }
        if (!vd && g_VideoIntroTamanho > 0 && !s_volta_titulo) {
            vd = g_VideoIntro;
            vt = g_VideoIntroTamanho;
            formato = g_VideoIntroFormato;
            if (g_VideoIntroSomTamanho > 0) {
                sd = g_VideoIntroSom;
                st = g_VideoIntroSomTamanho;
            }
        }
        if (sd == 0) st = 0;
        if (!vd) Log(s_volta_titulo ? "PS2ENGINE:INTRO SKIP a volta ao titulo pula a intro" : "PS2ENGINE:INTRO SKIP o projeto nao tem assets/video/intro");
        else {
            int pulou = 0;
            int n = 0;
            const char *erro = "";
#ifdef PS2_DESENHO_PS2GL
            if (formato == VIDEO_MPEG) {
                MpegResultado r;
                n = Gl_TocarMpeg(vd, vt, sd, st, s_pad_ok ? LerControle : 0, &pulou, &r);
                erro = Gl_VideoErro();
            } else {
                n = Gl_TocarVideo(vd, vt, s_pad_ok ? LerControle : 0, &pulou);
                erro = Gl_VideoErro();
            }
#else
            if (formato == VIDEO_MPEG) {
                MpegResultado r;
                if (lido) Mpeg_FluxoNoLugar(lido);
                /* 07/11/2026: o decodificador no 1º pacote do quadro, parado enquanto o vídeo toca (o 2º guarda a imagem): o
                 * Farol usa o heap quase inteiro */
                if (pacotes[0]) {
                    Quadro_Esperar();
                    Mpeg_EmprestarArena(pacotes[0]->data, qw * 16);
                }
                n = Mpeg_Tocar(vd, vt, sd, st, &frame, &z, s_pad_ok ? LerControle : 0, 0, &pulou, &r) ? r.quadros : 0;
                if (!n) erro = Mpeg_Erro()[0] ? Mpeg_Erro() : "o fluxo MPEG nao abriu";
            } else {
                n = TelaVideo_Tocar(vd, vt, &frame, &z, s_pad_ok ? LerControle : 0, &pulou);
                erro = TelaVideo_Erro();
            }
#endif
            char com_som[64] = "";
            {
                /* P31: a sincronia medida (o vídeo menos o som já tocado, em cada quadro mostrado) */
                int medio, maior, qn = SomVideo_Sinc(&medio, &maior);
                if (qn > 0 && SomVideo_Amostras() > 0)
                    Log("PS2ENGINE:VIDEOSINC %s: %d quadros medidos, desvio medio %d us e o maior %d us (positivo: o video na frente do som; 1 quadro = 33 ms)",
                        formato == VIDEO_MPEG ? "MPEG" : "Theora", qn, medio, maior);
            }
            if (SomVideo_Amostras() > 0) snprintf(com_som, sizeof com_som, ", com som (%d amostras)", SomVideo_Amostras());
            else if (SomVideo_Erro()[0]) snprintf(com_som, sizeof com_som, ", sem som: %.40s", SomVideo_Erro());
            if (n > 0 && !erro[0])
                Log("PS2ENGINE:INTRO OK %d quadros mostrados do video de abertura (%s)%s%s", n, formato == VIDEO_MPEG ? "MPEG no IPU" : "Theora no EE",
                    com_som, pulou ? " (o jogador pulou)" : "");
            else Log("PS2ENGINE:INTRO FAIL %d quadros: %s", n, erro);
        }
        Mpeg_EmprestarArena(0, 0);
        if (lido) free(lido);
        if (som_lido) free(som_lido);
    }
#ifdef PS2_RELATORIO
    Rel_Marco("a abertura e a intro tocadas (a linha INTRO diz quantos quadros)");
#endif
#ifndef PS2_ENTREGA
    TesteVideo();
    TesteMpeg(&frame, &z);
    TesteImagem(&frame, &z);
    {
        char pm[200]; /* DT-454 (10/11): o pacote do envio da textura do IPU do tamanho da imagem */
        int pk = Imagem_TestePacote(pm, sizeof pm);
        Log(pk == 1 ? "PS2ENGINE:IMAGEMPACOTE OK %s" : (pk == 2 ? "PS2ENGINE:IMAGEMPACOTE SKIP %s" : "PS2ENGINE:IMAGEMPACOTE FAIL %s"), pm);
    }
    {
        /* os testes de estresse do Doutor (7.9): 150 mil triângulos pela VU1, 30 camadas de 256x256 no GS, números extremos
         * na VU1 e os pedidos ao IOP durante 60 quadros */
        char em[320];
#ifdef PS2_DESENHO_VU1
        int e_ok = Vu1_EstresseDma(em, sizeof em);
        Log(e_ok ? "PS2ENGINE:ESTRESSEDMA OK %s" : "PS2ENGINE:ESTRESSEDMA FAIL %s", em);
        e_ok = Vu1_EstresseFloat(em, sizeof em);
        Log(e_ok ? "PS2ENGINE:ESTRESSEFLOAT OK %s" : "PS2ENGINE:ESTRESSEFLOAT FAIL %s", em);
#else
        Log("PS2ENGINE:ESTRESSEDMA SKIP o desenho nao e pela VU1 da engine");
        Log("PS2ENGINE:ESTRESSEFLOAT SKIP o desenho nao e pela VU1 da engine");
#endif
#ifndef PS2_DESENHO_PS2GL
        int g_ok = Mundo_EstresseGs(&frame, &z, em, sizeof em);
        Log(g_ok ? "PS2ENGINE:ESTRESSEGS OK %s" : "PS2ENGINE:ESTRESSEGS FAIL %s", em);
#else
        Log("PS2ENGINE:ESTRESSEGS SKIP no ps2gl o GS e da biblioteca");
#endif
        int s_ok = Estresse_Sif(TemDados(origem), em, sizeof em);
        Log(s_ok ? "PS2ENGINE:ESTRESSESIF OK %s" : "PS2ENGINE:ESTRESSESIF FAIL %s", em);
    }
    /* LUATEST: o Lua da engine; LUAJOGO: o scripts/jogo.lua do projeto (iniciar() agora, quadro(n) a cada quadro) */
    char lua_msg[200];
    if (Script_Teste(lua_msg, sizeof lua_msg)) Log("PS2ENGINE:LUATEST OK Lua 5.4: %s", lua_msg);
    else Log("PS2ENGINE:LUATEST FAIL %s", lua_msg);
    if (Script_TesteAto(lua_msg, sizeof lua_msg)) Log("PS2ENGINE:ATOTEST OK %s", lua_msg); /* RV5: o script por ato */
    else Log("PS2ENGINE:ATOTEST FAIL %s", lua_msg);
    {
        char lm[400]; /* LUAMUNDO (MV9): o ps2.veiculo e o ps2.transito pelo Lua */
        int lm_ok = Script_TesteMundo(lm, sizeof lm);
        Log(lm_ok ? "PS2ENGINE:LUAMUNDO OK %s" : "PS2ENGINE:LUAMUNDO FAIL %s", lm);
    }
    /* MUSICATEST: o mixer da música com um seno de teste (fora da linha); MUSICA: a música do projeto, em laço */
    char mus_msg[200];
    if (Musica_TesteFaixas(mus_msg, sizeof mus_msg)) Log("PS2ENGINE:MUSICAFAIXA OK %s", mus_msg);
    else Log("PS2ENGINE:MUSICAFAIXA FAIL %s", mus_msg);
    if (Musica_TesteCompasso(mus_msg, sizeof mus_msg)) Log("PS2ENGINE:MUSICACOMPASSO OK %s", mus_msg); /* F45 */
    else Log("PS2ENGINE:MUSICACOMPASSO FAIL %s", mus_msg);
    if (Musica_TesteCamadas(mus_msg, sizeof mus_msg)) Log("PS2ENGINE:MUSICACAMADAS OK %s", mus_msg); /* F32 */
    else Log("PS2ENGINE:MUSICACAMADAS FAIL %s", mus_msg);
    {
        char mc[300]; /* MUSICACOMBATE (item 50g): a música de combate automática, fora da linha */
        int c_ok = Musica_TesteCombate(mc, sizeof mc);
        Log(c_ok ? "PS2ENGINE:MUSICACOMBATE OK %s" : "PS2ENGINE:MUSICACOMBATE FAIL %s", mc);
    }
    {
        /* REDEPACOTE e REDECAOS (item 50a): o pacote de 32 bytes e o canal numa rede de mentira, sem a placa de rede */
        char rm[400];
        u32 t0 = cpu_ticks();
        int r_ok = Rede_TestePacote(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:REDEPACOTE OK %s" : "PS2ENGINE:REDEPACOTE FAIL %s", rm);
        for (int perfil = 0; perfil < 3; perfil++) {
            r_ok = Rede_TesteCaos(perfil, Relogio, rm, sizeof rm);
            Log(r_ok ? "PS2ENGINE:REDECAOS OK %s" : "PS2ENGINE:REDECAOS FAIL %s", rm);
        }
        r_ok = Rede_TesteLote(rm, sizeof rm); /* REDELOTE (o item 52): a troca juntada a cada 3 quadros */
        Log(r_ok ? "PS2ENGINE:REDELOTE OK %s" : "PS2ENGINE:REDELOTE FAIL %s", rm);
        Log("PS2ENGINE:REDE os 5 testes em %u ms de EE", (unsigned)((cpu_ticks() - t0) / 294912));
        /* REDECFG e REDEIOP (item 50c): o REDE.CFG e a pilha de verdade (o DHCP e o OLA com o servidor do PC) */
        r_ok = Rede_TesteCfg(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:REDECFG OK %s" : "PS2ENGINE:REDECFG FAIL %s", rm);
#ifdef PS2_REDE_TESTE
        RedeCfg srv;
        static const char cfg_srv[] = "servidor=" PS2_REDE_SERVIDOR;
        if (!Rede_CfgLer(&srv, cfg_srv, (int)sizeof cfg_srv - 1)) Log("PS2ENGINE:REDEIOP FAIL o build veio sem o REDE_SERVIDOR certo (%s)", PS2_REDE_SERVIDOR);
        else {
            int iop = Rede_TesteIop(srv.servidor, rm, sizeof rm);
            if (iop == 1) Log("PS2ENGINE:REDEIOP OK %s", rm);
            else if (iop == -1) Log("PS2ENGINE:REDEIOP SKIP %s (o PCSX2 sem a rede ligada, ou o console sem a placa)", rm);
            else Log("PS2ENGINE:REDEIOP FAIL %s", rm);
        }
#else
        Log("PS2ENGINE:REDEIOP SKIP a rede so liga quando o jogo pede; a pilha de verdade e provada no build REDE_TESTE (a rodada do PCSX2 com rede) ou no console");
#endif
        /* HTTPSTEST e HTTPSREDE (RM1): o HTTPS sem rede (o curl com o wolfSSL, a URL, o SNTP e as raízes) e com rede (o GET de
         * https://example.com/ com o certificado conferido, só no build REDE_TESTE depois do REDEIOP) */
        {
            int h = Https_Teste(rm, sizeof rm);
            if (h == 1) Log("PS2ENGINE:HTTPSTEST OK %s", rm);
            else if (h == -2) Log("PS2ENGINE:HTTPSTEST SKIP %s; provado na rodada https do gate", rm);
            else Log("PS2ENGINE:HTTPSTEST FAIL %s", rm);
            /* WSTEST (RM3): o WebSocket sem rede (o curl com ws e wss, a URL e a fila de mensagens) */
            h = Https_TesteWs(rm, sizeof rm);
            if (h == 1) Log("PS2ENGINE:WSTEST OK %s", rm);
            else if (h == -2) Log("PS2ENGINE:WSTEST SKIP %s; provado na rodada https do gate", rm);
            else Log("PS2ENGINE:WSTEST FAIL %s", rm);
            /* ENETTEST (RM4): o ENet sem rede (o CRC-32, o endereço, o pacote confiável, o IP inválido recusado) */
            h = EnetJogo_Teste(rm, sizeof rm);
            if (h == 1) Log("PS2ENGINE:ENETTEST OK %s", rm);
            else if (h == -2) Log("PS2ENGINE:ENETTEST SKIP %s; provado na rodada https do gate", rm);
            else Log("PS2ENGINE:ENETTEST FAIL %s", rm);
#if defined(PS2_REDE_TESTE) && defined(PS2_HTTPS)
            h = Https_TesteRede(rm, sizeof rm);
            if (h == 1) Log("PS2ENGINE:HTTPSREDE OK %s", rm);
            else if (h == -1) Log("PS2ENGINE:HTTPSREDE SKIP %s (o PCSX2 sem a rede ligada, ou o console sem a placa)", rm);
            else Log("PS2ENGINE:HTTPSREDE FAIL %s", rm);
#else
            Log("PS2ENGINE:HTTPSREDE SKIP o GET de verdade so roda no build REDE_TESTE com HTTPS=sim (a rodada do PCSX2 com rede) ou no console");
#endif
        }
        /* LOBBYTEST e COOPTEST (item 50d e 50f): o lobby com um servidor de mentira e a partida com o outro jogador */
        r_ok = Lobby_Teste(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:LOBBYTEST OK %s" : "PS2ENGINE:LOBBYTEST FAIL %s", rm);
        /* LOBBYREDETEST (RM5): a tela da rede com o DNS, a velocidade da placa e o TESTAR */
        r_ok = Lobby_TesteRede(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:LOBBYREDETEST OK %s" : "PS2ENGINE:LOBBYREDETEST FAIL %s", rm);
        r_ok = Online_Teste(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:COOPTEST OK %s" : "PS2ENGINE:COOPTEST FAIL %s", rm);
        /* LOBBYMUSICA e FALARODA (o resto do pedido 50): a música do lobby sem corte e o fade para a da sala; o caminho
         * das falas gravadas da roda (a voz de verdade: FALARODADISCO, depois do iniciar do jogo) */
        r_ok = Online_TesteMusica(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:LOBBYMUSICA OK %s" : "PS2ENGINE:LOBBYMUSICA FAIL %s", rm);
        r_ok = Online_TesteFalas(rm, sizeof rm);
        Log(r_ok ? "PS2ENGINE:FALARODA OK %s" : "PS2ENGINE:FALARODA FAIL %s", rm);
        /* ITEM3DTEST (DT-350): o item do cartão em 3D na sala de espera (texto, 3D ou os dois) */
        r_ok = Online_TesteItem3D(rm, sizeof rm);
        Log(r_ok > 0 ? "PS2ENGINE:ITEM3DTEST OK %s" : (r_ok < 0 ? "PS2ENGINE:ITEM3DTEST SKIP %s" : "PS2ENGINE:ITEM3DTEST FAIL %s"), rm);
    }
    {
        char amb_msg[260];
        int a_ok = Amb_Teste(amb_msg, sizeof amb_msg); /* AMBTEST: os sons de ambiente (item 49j), fora da linha */
        Log(a_ok ? "PS2ENGINE:AMBTEST OK %s" : "PS2ENGINE:AMBTEST FAIL %s", amb_msg);
    }
    if (Musica_Teste(mus_msg, sizeof mus_msg)) Log("PS2ENGINE:MUSICATEST OK %s", mus_msg);
    else Log("PS2ENGINE:MUSICATEST FAIL %s", mus_msg);
#endif
    int musica = 0;
    if (g_MusicaEventosCount == 0 && g_MusicaFaixasCount == 0) Log("PS2ENGINE:MUSICA SKIP o projeto nao tem assets/musica (MIDI + SoundFont, ou faixas em audio)");
    else if (!Musica_Iniciar()) Log("PS2ENGINE:MUSICA FAIL o audsrv nao aceitou o som em fluxo: %s", Som_Erro());
    else {
        char pa[160];
        if (Musica_PrepararAudio(pa, sizeof pa) != 0) Log("PS2ENGINE:MUSICA %s", pa); /* as faixas em áudio (item 42a), antes de tocar */
        Musica_Tocar(1);
        musica = 1;
    }
#ifndef PS2_ENTREGA
    TesteRecarga(&mundo);
#ifndef PS2_DESENHO_PS2GL
    {
        /* a recarga de uma textura e do microprograma pela rede (DT-103) */
        char rm[300];
        int rt = Mundo_TesteRecargaTextura(s_log_host, rm, sizeof rm);
        if (rt < 0) Log("PS2ENGINE:RECARGATEX SKIP %s", rm);
        else Log(rt ? "PS2ENGINE:RECARGATEX OK %s" : "PS2ENGINE:RECARGATEX FAIL %s", rm);
#ifdef PS2_DESENHO_VU1
        int rv = Vu1_TesteRecarga(s_log_host, rm, sizeof rm);
        Log(rv ? "PS2ENGINE:RECARGAVU OK %s" : "PS2ENGINE:RECARGAVU FAIL %s", rm);
#else
        Log("PS2ENGINE:RECARGAVU SKIP o desenho nao e pela VU1 da engine");
#endif
    }
#else
    Log("PS2ENGINE:RECARGATEX SKIP no ps2gl as texturas sao da biblioteca");
    Log("PS2ENGINE:RECARGAVU SKIP no ps2gl a VU1 e da biblioteca");
#endif
#endif /* PS2_ENTREGA */
    if (g_ParamBlocoTam && Jogador_ParamBloco(g_ParamBloco, g_ParamBlocoTam)) /* CP1: o parametros.json do projeto */
        Log("PS2ENGINE:PARAM o bloco do projeto (%u bytes): a fisica troca por sala", g_ParamBlocoTam);
    Sala_Iniciar(EntrarSala);
    {
        static const DepAcoes dep = { DepIr, DepItens, DepPular, DepRelato, DepCapturar, DepLua };
        Dep_Iniciar(&dep);
    }
#ifdef PS2_ENTREGA
#ifdef PS2_REDE_TESTE
    {
        /* RM6 (23/11, DT-494): a rede de verdade no console do usuário. A entrega tira os autotestes do boot (os que
         * travavam o SCPH-90006), mas o build de teste da rede (o ps1cli ps2 entrega --teste com REDE_TESTE=sim) roda
         * só estes: o DHCP e o OLA com o servidor do PC (REDEIOP) e, com o HTTPS, a hora pelo SNTP e o GET de
         * https://example.com/ com o certificado conferido (HTTPSREDE). O resultado vai para o RELATORIO/ do pendrive. */
        char rm[700];
        RedeCfg srv;
        static const char cfg_srv[] = "servidor=" PS2_REDE_SERVIDOR;
        if (!Rede_CfgLer(&srv, cfg_srv, (int)sizeof cfg_srv - 1)) Log("PS2ENGINE:REDEIOP FAIL o build veio sem o REDE_SERVIDOR certo (%s)", PS2_REDE_SERVIDOR);
        else {
            int iop = Rede_TesteIop(srv.servidor, rm, sizeof rm);
            Log(iop == 1 ? "PS2ENGINE:REDEIOP OK %s" : (iop == -1 ? "PS2ENGINE:REDEIOP SKIP %s (o console sem a placa ou sem o cabo)" : "PS2ENGINE:REDEIOP FAIL %s"), rm);
#ifdef PS2_RELATORIO
            Rel_Marco("o REDEIOP no console");
#endif
            /* o diagnóstico de uma vez só (o usuário: "pra eu não ter que ficar pondo e tirando"): com a rede de pé, os 4
             * jeitos de receber o OLA e, mesmo que a troca com o servidor do PC falhe, o HTTPS da internet (o DNS, o SNTP
             * e o TLS são outro caminho) */
            if (Rede_Estado() == REDE_PRONTA) {
                for (int jeito = 0; jeito < 4; jeito++) {
                    int dr = Rede_DiagRecepcao(jeito, rm, sizeof rm);
                    Log(dr ? "PS2ENGINE:REDEDIAG %d OK %s" : "PS2ENGINE:REDEDIAG %d FAIL %s", jeito, rm);
                }
#ifdef PS2_RELATORIO
                Rel_Marco("os 4 jeitos de receber (REDEDIAG)");
#endif
#ifdef PS2_HTTPS
                int h = Https_TesteRede(rm, sizeof rm);
                Log(h == 1 ? "PS2ENGINE:HTTPSREDE OK %s" : (h == -1 ? "PS2ENGINE:HTTPSREDE SKIP %s" : "PS2ENGINE:HTTPSREDE FAIL %s"), rm);
#endif
            }
        }
#ifdef PS2_RELATORIO
        Rel_Marco("o teste da rede no console (REDEIOP e HTTPSREDE)");
#endif
    }
#endif
    Dialogo_Iniciar(Texto_Largura);
#else
    {
        /* FLUXOTEST: a lógica do menu (em todos os desenhos, ligado ou não) */
        char fm[520];
        int f_ok = Fluxo_Teste(fm, sizeof fm);
        Log(f_ok ? "PS2ENGINE:FLUXOTEST OK %s" : "PS2ENGINE:FLUXOTEST FAIL %s", fm);
        {
            /* RESETTEST (EF62): a combinação inteira no jogo reinicia; faltando o START, ou fora do jogo, não */
            const u32 tudo = PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_START | PAD_SELECT;
            int r_jogo = ResetPedido(tudo | PAD_CROSS, FLUXO_JOGO), r_falta = ResetPedido(tudo & ~(u32)PAD_START, FLUXO_JOGO);
            int r_menu = ResetPedido(tudo, FLUXO_MENU);
            Log(r_jogo && !r_falta && !r_menu ? "PS2ENGINE:RESETTEST OK combinacao=%d sem_start=%d no_menu=%d"
                                              : "PS2ENGINE:RESETTEST FAIL combinacao=%d sem_start=%d no_menu=%d",
                r_jogo, r_falta, r_menu);
        }
        /* DIALOGOTEST: os diálogos e as legendas (item 27c) */
        int d_ok = Dialogo_Teste(fm, sizeof fm);
        Log(d_ok ? "PS2ENGINE:DIALOGOTEST OK %s" : "PS2ENGINE:DIALOGOTEST FAIL %s", fm);
        /* DIALOGOESCOLHA (EF59): a fala com escolhas */
        int de_ok = Dialogo_TesteEscolhas(fm, sizeof fm);
        Log(de_ok ? "PS2ENGINE:DIALOGOESCOLHA OK %s" : "PS2ENGINE:DIALOGOESCOLHA FAIL %s", fm);
        /* PRIOSOMTEST (F33): a voz roubada pela prioridade do som (a interface, o jogador, os inimigos, o ambiente) */
        int ps_ok = Som_TestePrioridade(fm, sizeof fm);
        Log(ps_ok ? "PS2ENGINE:PRIOSOMTEST OK %s" : "PS2ENGINE:PRIOSOMTEST FAIL %s", fm);
        /* DIALOGOTAGS (F42): as tags do texto (a cor, a pausa, a velocidade, o botão) */
        int dtag_ok = Dialogo_TesteTags(fm, sizeof fm);
        Log(dtag_ok ? "PS2ENGINE:DIALOGOTAGS OK %s" : "PS2ENGINE:DIALOGOTAGS FAIL %s", fm);
        Dialogo_Iniciar(Texto_Largura);
        {
            /* DIALOGOPARADO: a regra da conversa no corpo do jogador (o mesmo Jogador_Passo do jogo). Para frente + X
             * seguros durante a conversa: nada anda nem pula; fechada com os botões ainda seguros: continua parado;
             * soltos e apertados de novo: anda. */
            const u32 mov = PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT | PAD_CROSS;
            Caixa chao[1] = { { { -50.0f, -1.0f, -50.0f }, { 50.0f, 0.0f, 50.0f }, 0 } };
            Jogador jd;
            Jogador_Iniciar(&jd, 0.0f, 0.0f, 0.0f);
            for (int q = 0; q < 10; q++) Jogador_Passo(&jd, chao, 1, 0.0f, 0.0f, 0); /* assenta no chão */
            float x0 = jd.x, y0 = jd.y, z0 = jd.z, alto = jd.y;
            Dialogo_Falar("Teste", "Parado.", 0);
            int erros = 0, quadros = 0;
            while (Dialogo_Aberto() && quadros < 120) {
                u32 b = Dialogo_Entrada(PAD_UP | PAD_CROSS, 1, mov);
                erros += b != 0;
                Jogador_Passo(&jd, chao, 1, 0.0f, (b & PAD_UP) ? -1.0f : 0.0f, (b & PAD_CROSS) != 0);
                if (jd.y > alto) alto = jd.y;
                /* o X do diálogo: completa a página no quadro 20 e fecha no 40 */
                Dialogo_Quadro(quadros == 20 || quadros == 40);
                quadros++;
            }
            float andou_conversa = fabsf(jd.x - x0) + fabsf(jd.z - z0);
            int pulou_conversa = alto > y0 + 0.001f;
            /* fechada, os botões ainda seguros por 20 quadros */
            float x1 = jd.x, z1 = jd.z;
            for (int q = 0; q < 20; q++) {
                u32 b = Dialogo_Entrada(PAD_UP | PAD_CROSS, 0, mov);
                Jogador_Passo(&jd, chao, 1, 0.0f, (b & PAD_UP) ? -1.0f : 0.0f, (b & PAD_CROSS) != 0);
                if (jd.y > alto) alto = jd.y;
            }
            float andou_segurando = fabsf(jd.x - x1) + fabsf(jd.z - z1);
            int pulou_segurando = alto > y0 + 0.001f;
            /* soltos (1 quadro) e para frente de novo por 30 quadros: 30 x 3 m/s / 60 = 1,5 m */
            Dialogo_Entrada(0, 0, mov);
            float z2 = jd.z;
            for (int q = 0; q < 30; q++) {
                u32 b = Dialogo_Entrada(PAD_UP, 0, mov);
                Jogador_Passo(&jd, chao, 1, 0.0f, (b & PAD_UP) ? -1.0f : 0.0f, 0);
            }
            float andou_depois = fabsf(jd.z - z2);
            int ok = !Dialogo_Aberto() && quadros < 120 && erros == 0 && andou_conversa < 0.001f && !pulou_conversa &&
                     andou_segurando < 0.001f && !pulou_segurando && andou_depois > 1.4f && andou_depois < 1.6f;
            Log(ok ? "PS2ENGINE:DIALOGOPARADO OK na conversa (%d quadros com para frente + X): andou %.3f m, pulou %d; fechada e ainda segurando: andou %.3f m, pulou %d; soltou e andou %.2f m"
                   : "PS2ENGINE:DIALOGOPARADO FAIL na conversa (%d quadros com para frente + X): andou %.3f m, pulou %d; fechada e ainda segurando: andou %.3f m, pulou %d; soltou e andou %.2f m",
                quadros, (double)andou_conversa, pulou_conversa, (double)andou_segurando, pulou_segurando, (double)andou_depois);
            Dialogo_Iniciar(Texto_Largura);
        }
        /* CAMPOTEST e ENTIDADETEST: o campo de direções (item 19) e as entidades com as máquinas de estados (item 27) */
        int cp_ok = Campo_Teste(fm, sizeof fm);
        Log(cp_ok ? "PS2ENGINE:CAMPOTEST OK %s" : "PS2ENGINE:CAMPOTEST FAIL %s", fm);
        {   /* VEICULOTEST (MV1): o veículo, a conta conferida pela física (veiculo.h) */
            char vm[768];
            int vc_ok = Veiculo_Teste(vm, sizeof vm);
            Log(vc_ok ? "PS2ENGINE:VEICULOTEST OK %s" : "PS2ENGINE:VEICULOTEST FAIL %s", vm);
            vc_ok = Veiculo_TesteBatida(vm, sizeof vm); /* MV1b: a batida, capotar, de teto e desvirar */
            Log(vc_ok ? "PS2ENGINE:VEICULOBATIDA OK %s" : "PS2ENGINE:VEICULOBATIDA FAIL %s", vm);
            vc_ok = Veiculo_TesteEntra(vm, sizeof vm); /* MV2: entrar, sair, o controle e a câmera que segue */
            Log(vc_ok ? "PS2ENGINE:VEICULOENTRA OK %s" : "PS2ENGINE:VEICULOENTRA FAIL %s", vm);
            vc_ok = Transito_Teste(vm, sizeof vm); /* MV4: o trânsito pelo IDM, o semáforo e a curva */
            Log(vc_ok ? "PS2ENGINE:TRANSITOTEST OK %s" : "PS2ENGINE:TRANSITOTEST FAIL %s", vm);
            vc_ok = Transito_TesteCruza(vm, sizeof vm); /* MV4b: dar a vez, o obstáculo e o nascer e sumir */
            Log(vc_ok ? "PS2ENGINE:TRANSITOCRUZA OK %s" : "PS2ENGINE:TRANSITOCRUZA FAIL %s", vm);
            vc_ok = Ent_TesteIa(vm, sizeof vm); /* MV6: o cone, fugir, procurar e o caminho pelo A* */
            Log(vc_ok ? "PS2ENGINE:ENTIA OK %s" : "PS2ENGINE:ENTIA FAIL %s", vm);
            vc_ok = Transito_TesteOrcamento(vm, sizeof vm); /* MV7: o orçamento por zona e hora e o EE do passo */
            Log(vc_ok ? "PS2ENGINE:TRANSITOORC OK %s" : "PS2ENGINE:TRANSITOORC FAIL %s", vm);
        }
        /* (P28: estes dois põem o jogador a 50 e a 100 m para fazer o "longe da vista"; o limite de distância fica
         * desligado neles, e o ENTLONGETEST mede o limite) */
        float longe_antes = Ent_LongeAtual();
        Ent_Longe(0.0f);
        int en_ok = Ent_Teste(fm, sizeof fm);
        Log(en_ok ? "PS2ENGINE:ENTIDADETEST OK %s" : "PS2ENGINE:ENTIDADETEST FAIL %s", fm);
        int re_ok = Ent_TesteRaio(fm, sizeof fm); /* RV2: o tiro contra as hitboxes */
        Log(re_ok ? "PS2ENGINE:RAIOENTTEST OK %s" : "PS2ENGINE:RAIOENTTEST FAIL %s", fm);
        int pe_ok = Ent_TestePercepcao(fm, sizeof fm); /* 07/11: a parede tapa a visão e o som atrai */
        Log(pe_ok ? "PS2ENGINE:AISENSETEST OK %s" : "PS2ENGINE:AISENSETEST FAIL %s", fm);
        Ent_Longe(longe_antes);
        int co_ok = Ent_TesteCompanheiro(fm, sizeof fm); /* 09/11: o companheiro (I5) */
        Log(co_ok ? "PS2ENGINE:COMPANHEIROTEST OK %s" : "PS2ENGINE:COMPANHEIROTEST FAIL %s", fm);
        int lg_ok = Ent_TesteLonge(fm, sizeof fm); /* P28: longe do jogador, a entidade para */
        Log(lg_ok ? "PS2ENGINE:ENTLONGETEST OK %s" : "PS2ENGINE:ENTLONGETEST FAIL %s", fm);
        int mu_ok = Mult_Teste(fm, sizeof fm); /* U2 (28/11): a multidão */
        Log(mu_ok ? "PS2ENGINE:MULTIDAOTEST OK %s" : "PS2ENGINE:MULTIDAOTEST FAIL %s", fm);
        int fx_ok = Ent_TesteFaixas(fm, sizeof fm); /* U1 (28/11): a IA por faixas de distância */
        Log(fx_ok ? "PS2ENGINE:IAFAIXASTEST OK %s" : "PS2ENGINE:IAFAIXASTEST FAIL %s", fm);
        int vg_ok = Ent_TesteVagas(fm, sizeof fm); /* E3 (28/11): as vagas de ataque */
        Log(vg_ok ? "PS2ENGINE:VAGASTEST OK %s" : "PS2ENGINE:VAGASTEST FAIL %s", fm);
        int l3_ok = Mundo_TesteLinhas(fm, sizeof fm); /* TJ5c (28/11): as linhas de depuração */
        Log(l3_ok ? "PS2ENGINE:LINHA3DTEST OK %s" : "PS2ENGINE:LINHA3DTEST FAIL %s", fm);
        /* 09/11 (M13): o menu de depuração e a captura de uma cadeia montada (gravada no host: e lida de volta) */
        int dp_ok = Dep_Teste(fm, sizeof fm);
        Log(dp_ok ? "PS2ENGINE:DEPURARTEST OK %s" : "PS2ENGINE:DEPURARTEST FAIL %s", fm);
        int dm_ok = Demo_Teste(fm, sizeof fm); /* 10/11 (M12): a lógica do modo demonstração */
        Log(dm_ok ? "PS2ENGINE:DEMOTEST OK %s" : "PS2ENGINE:DEMOTEST FAIL %s", fm);
        int ct_ok = Cont_Teste(fm, sizeof fm); /* 10/11 (F1 do megaprompt): os contadores de desempenho do EE */
        Log(ct_ok == 1 ? "PS2ENGINE:CONTADORESTEST OK %s" : (ct_ok == 2 ? "PS2ENGINE:CONTADORESTEST SKIP %s" : "PS2ENGINE:CONTADORESTEST FAIL %s"), fm);
        int cc_ok = Captura_Teste("host:captura_teste.bin", fm, sizeof fm);
        Log(cc_ok == 1 ? "PS2ENGINE:CAPTURACADEIA OK %s" : (cc_ok == 2 ? "PS2ENGINE:CAPTURACADEIA SKIP %s" : "PS2ENGINE:CAPTURACADEIA FAIL %s"), fm);
        /* CINEMATEST: as cenas cinematográficas (item 49h) */
        int ci_ok = Cin_Teste(fm, sizeof fm);
        Log(ci_ok ? "PS2ENGINE:CINEMATEST OK %s" : "PS2ENGINE:CINEMATEST FAIL %s", fm);
        /* FILME3DTEST e FILMEJOGO: o Filme 3D em tempo real (item 54d): o filme montado na memória (o tempo pelos VSyncs, a
         * câmera pela âncora, os pesos do rosto, a marca da cena) e o primeiro filme do Studio no jogador de verdade */
        int f3_ok = Filme3d_Teste(fm, sizeof fm);
        Log(f3_ok ? "PS2ENGINE:FILME3DTEST OK %s" : "PS2ENGINE:FILME3DTEST FAIL %s", fm);
        int fj_ok = Filme3d_TesteJogo(fm, sizeof fm);
        Log(fj_ok == 1 ? "PS2ENGINE:FILMEJOGO OK %s" : (fj_ok < 0 ? "PS2ENGINE:FILMEJOGO SKIP %s" : "PS2ENGINE:FILMEJOGO FAIL %s"), fm);
        /* CAMERATEST: as câmeras por zona e em trilho (item 26c) */
        int c_ok = Camera_Teste(fm, sizeof fm);
        Log(c_ok ? "PS2ENGINE:CAMERATEST OK %s" : "PS2ENGINE:CAMERATEST FAIL %s", fm);
        /* OMBROTEST (RV1, 08/12): a câmera sobre o ombro e o laser da mira */
        {
            int o_ok = Camera_TesteOmbro(fm, sizeof fm);
            Log(o_ok ? "PS2ENGINE:OMBROTEST OK %s" : "PS2ENGINE:OMBROTEST FAIL %s", fm);
        }
        /* PRIMEIRATEST (HE18, 22/11): a primeira pessoa, a curva do analógico e a inércia da mira */
        {
            int p_ok = Camera_TestePrimeira(fm, sizeof fm);
            float meio = 0.0f, v = 0.0f;
            int curva_ok = Controle_TesteCurva(&meio);
            int q90 = 0, q10 = 0;
            for (; q90 < 60 && v < 0.9f; q90++) v = Mundo_MiraPasso(v, 1.0f);
            for (; q10 < 60 && v > 0.1f; q10++) v = Mundo_MiraPasso(v, 0.0f);
            int mira_ok = q90 >= 2 && q90 <= 12 && q10 >= 2 && q10 <= 12;
            size_t n = strlen(fm);
            snprintf(fm + n, sizeof fm - n, "; a curva do analogico %s (o meio do curso util da %.3f); a mira chega a 90%% em %d quadros e para (10%%) em %d",
                     curva_ok ? "certa" : "ERRADA", (double)meio, q90, q10);
            Log(p_ok && curva_ok && mira_ok ? "PS2ENGINE:PRIMEIRATEST OK %s" : "PS2ENGINE:PRIMEIRATEST FAIL %s", fm);
        }
#ifndef PS2_DESENHO_PS2GL
        /* FUNDOTEST (HE17, 22/11): o fundo pré-renderizado: a imagem e o Z subidos, o quadrado escondido atrás do perto */
        int fu_ok = Fundo_Teste(&frame, &z, fm, sizeof fm);
        Log(fu_ok == 1 ? "PS2ENGINE:FUNDOTEST OK %s" : (fu_ok < 0 ? "PS2ENGINE:FUNDOTEST SKIP %s" : "PS2ENGINE:FUNDOTEST FAIL %s"), fm);
        int fc_ok = Fundo_CamadaTeste(fm, sizeof fm);
        Log(fc_ok ? "PS2ENGINE:FUNDOCAMADATEST OK %s" : "PS2ENGINE:FUNDOCAMADATEST FAIL %s", fm);
        /* CEUTEST (HE8, 22/11): o céu nas 6 direções, lido do meio da tela */
        int ce_ok = Ceu_Teste(&frame, &z, mundo.view_screen, fm, sizeof fm);
        Log(ce_ok == 1 ? "PS2ENGINE:CEUTEST OK %s" : (ce_ok < 0 ? "PS2ENGINE:CEUTEST SKIP %s" : "PS2ENGINE:CEUTEST FAIL %s"), fm);
        /* CEUVIVOTEST (N3): o céu próprio: o degradê, as nuvens andando com o vento e o céu fechado pela chuva */
        int cv_ok = CeuVivo_Teste(&frame, &z, mundo.view_screen, fm, sizeof fm);
        Log(cv_ok == 1 ? "PS2ENGINE:CEUVIVOTEST OK %s" : (cv_ok < 0 ? "PS2ENGINE:CEUVIVOTEST SKIP %s" : "PS2ENGINE:CEUVIVOTEST FAIL %s"), fm);
#endif
        int cc_ciclo_ok = CeuVivo_TesteCiclo(fm, sizeof fm);
        Log(cc_ciclo_ok ? "PS2ENGINE:CEUCICLOTEST OK %s" : "PS2ENGINE:CEUCICLOTEST FAIL %s", fm);
        /* DETALHETEST (GP3): o capim e as pedrinhas pela semente, no chão, 1 setor por passo e o cache que cede o lugar */
        int dt_ok = Detalhe_Teste(mundo.view_screen, fm, sizeof fm);
        Log(dt_ok ? "PS2ENGINE:DETALHETEST OK %s" : "PS2ENGINE:DETALHETEST FAIL %s", fm);
        /* CAMERALUTA (item 55, E2): a câmera lateral enquadra os lutadores na tela de verdade */
        int cl_ok = Camera_TesteLuta(mundo.view_screen, fm, sizeof fm);
        Log(cl_ok ? "PS2ENGINE:CAMERALUTA OK %s" : "PS2ENGINE:CAMERALUTA FAIL %s", fm);
        /* item 52d: o amortecimento, o olhar adiante e o tremor; o braço que encosta na parede; o modo foto */
        int su_ok = Camera_TesteSuave(fm, sizeof fm);
        Log(su_ok ? "PS2ENGINE:SUAVETEST OK %s" : "PS2ENGINE:SUAVETEST FAIL %s", fm);
        int gf_ok = GameFeel_Teste(fm, sizeof fm);
        Log(gf_ok ? "PS2ENGINE:GAMEFEELTEST OK %s" : "PS2ENGINE:GAMEFEELTEST FAIL %s", fm);
        int br_ok = Camera_TesteBraco(fm, sizeof fm);
        Log(br_ok ? "PS2ENGINE:BRACOTEST OK %s" : "PS2ENGINE:BRACOTEST FAIL %s", fm);
        {
            char f2[300];
            int fo_ok = Pausa_TesteFoto(fm, sizeof fm) & Camera_TesteFoto(f2, sizeof f2);
            Log(fo_ok ? "PS2ENGINE:FOTOTEST OK %s; %s" : "PS2ENGINE:FOTOTEST FAIL %s; %s", fm, f2);
        }
        /* MARCASTEST: as 32.768 marcas do mundo (item 26), na memória e no cartão */
        int m_ok = Marcas_Teste(fm, sizeof fm);
        Log(m_ok ? "PS2ENGINE:MARCASTEST OK %s" : "PS2ENGINE:MARCASTEST FAIL %s", fm);
        /* INVTEST: o inventário padrão (item 40e), na memória e no cartão (INVENT.BIN) */
        int i_ok = Inv_Teste(fm, sizeof fm);
        Log(i_ok ? "PS2ENGINE:INVTEST OK %s" : "PS2ENGINE:INVTEST FAIL %s", fm);
        /* SPAWNTEST: os spawns de entidades (item 41): os gatilhos, a recarga e o "uma vez" pela marca */
        int sp_ok = Spawn_Teste(fm, sizeof fm);
        Log(sp_ok ? "PS2ENGINE:SPAWNTEST OK %s" : "PS2ENGINE:SPAWNTEST FAIL %s", fm);
    }
    {
        /* LUTAPITEST (item 55, E4): o golpe no quadro exato, a hitbox no osso, o hitstop, o virar e o empurrão */
        char lm[300];
        int la = Lut_TesteApi(lm, sizeof lm);
        Log(la > 0 ? "PS2ENGINE:LUTAPITEST OK %s" : (la < 0 ? "PS2ENGINE:LUTAPITEST SKIP %s" : "PS2ENGINE:LUTAPITEST FAIL %s"), lm);
        /* CONTORNOTEST (item 55, E1): o casco do ator na espessura pedida */
        int co = Mundo_TesteContorno(lm, sizeof lm);
        Log(co > 0 ? "PS2ENGINE:CONTORNOTEST OK %s" : (co < 0 ? "PS2ENGINE:CONTORNOTEST SKIP %s" : "PS2ENGINE:CONTORNOTEST FAIL %s"), lm);
    }
#endif /* PS2_ENTREGA */
    if (g_ScriptJogoTamanho == 0) Log("PS2ENGINE:LUAJOGO SKIP o projeto nao tem scripts/jogo.lua");
    else Script_Iniciar(&mundo, Log);
    Log("PS2ENGINE:MEMETAPA lua heap %u KB", (unsigned)(Doutor_HeapUsado() / 1024u));
    /* o som de teste começa por último: os autotestes acima gastam tempo sem contar quadros */
#ifdef PS2_ENTREGA
    /* a voz em fluxo, os sons do jogo na SPU2 e o reverb: só iniciar, sem os sons e as vozes de teste */
    if (!Voz_Iniciar()) Log("ENTREGA: a thread de leitura da voz nao foi criada");
    if (g_SonsCount > 0) {
        int sb = 0;
        if (!Som_Iniciar()) Log("ENTREGA: o audsrv nao iniciou: %s", Som_Erro());
        else if (Som_Carregar(&sb) <= 0) Log("ENTREGA: os sons nao subiram para o SPU2: %s", Som_Erro());
    }
    if (!(Som_Iniciar() && Reverb_Iniciar())) Log("ENTREGA: o ps2snd.irx (reverb) nao carregou");
#else
    {
        /* a voz em fluxo (item 29c): a thread de leitura, o ADPCM decodificado e a mistura (antes do som de teste: estes
         * testes gastam tempo sem contar quadros) */
        char rm[300];
        int vz = Voz_Iniciar() && Voz_Teste(rm, sizeof rm);
        Log(vz ? "PS2ENGINE:VOZTEST OK %s" : "PS2ENGINE:VOZTEST FAIL %s", Voz_Iniciar() ? rm : "a thread de leitura nao foi criada");
        /* o lip-sync (item 52b): a boca no passo das amostras da voz tocadas e a mandíbula girada */
        int bc = Voz_Iniciar() && Boca_Teste(rm, sizeof rm);
        Log(bc ? "PS2ENGINE:BOCATEST OK %s" : "PS2ENGINE:BOCATEST FAIL %s", rm);
        /* o baixo nível (item 30): a VU0 em macro nas caixas e a soma de PCM pela MMI, iguais às contas em C */
        int sd = Simd_Teste(rm, sizeof rm);
        Log("PS2ENGINE:SIMDTEST %s %s", sd ? "OK" : "FAIL", rm);
        int hw_ok = Ps2Hw_Teste(rm, sizeof rm);
        Log("PS2ENGINE:HWOPTTEST %s %s", hw_ok ? "OK" : "FAIL", rm);
        if (TemDados(origem)) {
            int vd = Voz_TesteDisco(rm, sizeof rm);
            Log(vd > 0 ? "PS2ENGINE:VOZDISCO OK %s" : (vd < 0 ? "PS2ENGINE:VOZDISCO SKIP %s" : "PS2ENGINE:VOZDISCO FAIL %s"), rm);
        } else
            Log("PS2ENGINE:VOZDISCO SKIP o jogo nao veio do disco");
        /* FALARODADISCO (DT-163): a 1ª fala gravada da roda do jogo (o iniciar já rodou: o ps2.online_falas dele vale)
         * tocada do disco pela thread, igual ao arquivo lido inteiro */
        char fc[32];
        if (!Online_CaminhoFala(1, fc, sizeof fc)) Log("PS2ENGINE:FALARODADISCO SKIP o jogo desligou as falas gravadas da roda");
        else if (Disco_Tamanho(fc) < 64) Log("PS2ENGINE:FALARODADISCO SKIP o jogo nao tem as falas gravadas da roda (%s)", fc);
        else {
            int fr = Voz_Iniciar() ? Voz_TesteArquivo(fc, rm, sizeof rm) : 0;
            Log(fr > 0 ? "PS2ENGINE:FALARODADISCO OK %s" : "PS2ENGINE:FALARODADISCO FAIL %s", fr > 0 || Voz_Iniciar() ? rm : "a thread de leitura nao foi criada");
        }
    }
    IniciarTesteSom();
    {
        /* o reverb da SPU2 (item 29b): com o som do teste tocando, o ps2snd liga o salão e desliga (o SOMTEST, medido
         * depois, prova que o audsrv seguiu tocando) */
        char rm[300];
        int rv = Som_Iniciar() && Reverb_Iniciar() ? Reverb_Teste(rm, sizeof rm) : -1;
        if (rv < 0 && !Som_Iniciar()) snprintf(rm, sizeof rm, "o audsrv nao iniciou: %s", Som_Erro());
        else if (rv < 0) snprintf(rm, sizeof rm, "o ps2snd.irx nao carregou ou nao respondeu");
        Log(rv > 0 ? "PS2ENGINE:REVERBTEST OK %s" : "PS2ENGINE:REVERBTEST FAIL %s", rm);
        /* o reverb automático pelo tamanho da sala (item 52b) */
        int ra = rv >= 0 ? Reverb_TesteAuto(rm, sizeof rm) : -1;
        Log(ra > 0 ? "PS2ENGINE:REVERBAUTO OK %s" : "PS2ENGINE:REVERBAUTO FAIL %s", ra < 0 ? "o ps2snd.irx nao carregou" : rm);
        /* a cópia abafada do som 3D atrás da parede (DT-181) */
        snprintf(rm, sizeof rm, "o audsrv nao iniciou");
        int ab = Som_Iniciar() ? Som_TesteAbafado(rm, sizeof rm) : 0;
        Log(ab > 0 ? "PS2ENGINE:ABAFADOSOM OK %s" : (ab < 0 ? "PS2ENGINE:ABAFADOSOM SKIP %s" : "PS2ENGINE:ABAFADOSOM FAIL %s"), rm);
        /* oclusão acústica real gradual multi-parede (abafa_som + Vkt_SomAvaliarLinha) */
        int ocr = Som_TesteOclusaoReal(rm, sizeof rm);
        Log(ocr ? "PS2ENGINE:OCLUSAOREAL OK %s" : "PS2ENGINE:OCLUSAOREAL FAIL %s", rm);
    }
#endif /* PS2_ENTREGA */
#ifdef PS2_RELATORIO
    Rel_Marco("os sons, a voz e o script prontos: o laço do jogo começa");
#endif
    int ctx = 0, quadro = 0, pad_estavel = 0, controle_info = 0;
    u32 botoes_vistos = 0, botoes_antes = 0;
    int aviso_quadros = 0; /* o aviso da recarga na última linha do texto */
#ifdef PS2_MENU
    {
        /* o menu (MENU=sim): o save e as opções do cartão, e a tela de título */
        FluxoOpcoes op;
#ifdef PS2_MENU_TESTE
        /* o teste começa sempre do mesmo jeito: sem o save e as opções que a rodada anterior deixou no cartão */
        int apagou_save = Cartao_Apagar("SAVE.BIN"), apagou_op = Cartao_Apagar("OPCOES.BIN");
        Log("PS2ENGINE:FLUXO_TESTE o roteiro de botoes; o cartao limpo antes (SAVE.BIN %d, OPCOES.BIN %d)", apagou_save, apagou_op);
#endif
        int tem_op = Cartao_Carregar("OPCOES.BIN", &op, (int)sizeof op) == (int)sizeof op;
        int tem_save = Cartao_Carregar("SAVE.BIN", s_save, sizeof s_save) >= 0;
        Fluxo_Iniciar(&s_fluxo, tem_save, tem_op ? &op : 0);
#if !defined(PS2_FITA_GRAVAR) && !defined(PS2_FITA_REPETIR)
        Demo_Iniciar(PS2_DEMO_SEGUNDOS * 60);
        if (s_volta_titulo) Log("PS2ENGINE:DEMO voltou ao titulo pelo reinicio (o programa de novo, sem a abertura e a intro)");
#endif
        Log("PS2ENGINE:FLUXO TITULO no quadro 0 (save %s, opcoes %s)", tem_save ? "no cartao" : "nenhum", tem_op ? "do cartao" : "de fabrica");
    }
#endif
    {
        /* FITATEST (item 49k) e a fita deste build */
        char fm2[200];
        int ft_ok = Fita_Teste(fm2, sizeof fm2);
        Log(ft_ok ? "PS2ENGINE:FITATEST OK %s" : "PS2ENGINE:FITATEST FAIL %s", fm2);
        int fq = Fita_Iniciar();
        if (Fita_Modo() == FITA_GRAVANDO) Log("PS2ENGINE:FITA gravando do primeiro quadro (ate %d quadros; Select + Start por 2 s para parar)", PS2_FITA_QUADROS);
        else if (Fita_Modo() == FITA_REPETINDO) Log("PS2ENGINE:FITA repetindo %d quadros", fq);
#ifdef PS2_FITA_REPETIR
        else Log("PS2ENGINE:REPLAYTEST FAIL sem fita (host:FITA.BIN ou cdrom0:\\FITA.BIN)");
#endif
    }
#ifdef PS2_QUEDA30
    /* a queda segura para 30 fps (item 55, E5): o contador de VSyncs e a regra do ritmo.c */
    Ritmo ritmo;
    Ritmo_Zerar(&ritmo);
    int vs_ok = Ritmo_IniciarVsync();
    Log(vs_ok ? "PS2ENGINE:RITMO ligado: a queda para 30 fps fixos (%u de %u quadros acima de %u us; volta com %u janelas limpas), conta a partir do quadro %d"
              : "PS2ENGINE:RITMO30 FAIL o tratador do VSync nao entrou (AddIntcHandler): a queda para 30 fps fica desligada",
        RITMO_ESTOUROS, RITMO_JANELA, RITMO_ORCAMENTO_US, RITMO_LIMPAS, RITMO_COMECO);
    u32 ritmo_trabalho = 0, ritmo_flip = Ritmo_Vsyncs(), t_volta = 0;
#ifdef PS2_QUEDA30_TESTE
    RitmoProva prova;
    memset(&prova, 0, sizeof prova);
#endif
#endif
#ifndef PS2_DESENHO_PS2GL
    /* o fim de cada quadro mandado (FimDoQuadro, DT-303) lê as variáveis deste laço */
    s_fq.m = &mundo;
    s_fq.frame = &frame;
    s_fq.z = &z;
    s_fq.quadro = &quadro;
#ifdef PS2_QUEDA30
    s_fq.ritmo = &ritmo;
    s_fq.vs_ok = &vs_ok;
    s_fq.trabalho = &ritmo_trabalho;
    s_fq.flip = &ritmo_flip;
    s_fq.t_volta = &t_volta;
#ifdef PS2_QUEDA30_TESTE
    s_fq.prova = &prova;
#endif
#endif
#endif
#ifdef PS2_RELATORIO
    {
        /* MJ1: a vigia de trava da versão de teste; a leitura do disco bate a cada pedaço */
        Disco_BatidaFuncao(Vigia_Bater);
        int vg = Vigia_Iniciar(VIGIA_LIMITE_VSYNCS);
        Log(vg ? "PS2ENGINE:VIGIA ligada: a tela de crash depois de %u VSyncs sem quadro" : "PS2ENGINE:VIGIA FAIL o tratador do VSync nao entrou (%u)",
            VIGIA_LIMITE_VSYNCS);
        Rel_Marco("a vigia de trava");
    }
#endif
    s_log_laco = 1; /* AEC3: daqui em diante o Log grava o arquivo no máximo 1 vez por segundo */
    for (;;) {
        VIGIA_ETAPA("a logica do quadro (controle, jogador, entidades)");
#ifdef PS2_QUEDA30
        t_volta = cpu_ticks();
        /* no modo de 30, só os passos ímpares desenham: o par roda a lógica e segue direto para o próximo */
        int desenha = !vs_ok || ritmo.modo == RITMO_60 || (quadro & 1);
#else
        const int desenha = 1;
#endif
        /* P11: a conta das alocações do laço (a carga no meio do jogo pausa em volta dela) */
        MallocContaNovos(quadro);
        MallocConta_Ligar(1);
        if (quadro == 2) MallocContaQuadro2(); /* o quadro 1 monta a sala (a carga): o resto é o jogo */
        AcompanharTesteSom(quadro + 1);
        Doutor_Comeco();
#ifdef PS2_FPS
        Cont_RodizioComecar(); /* F1: os contadores do EE na lógica do quadro (até antes do desenho); FR5: um par por quadro */
#endif
        u32 botoes = (s_pad_ok ? LerControle() : 0) | Usb_Ler(); /* o teclado USB aperta os mesmos botões */
        Lut_Entrada(botoes); /* os botões de cada lutador (item 55, E3): a fita e a rede podem trocar depois */
#if defined(PS2_MENU) && !defined(PS2_FITA_GRAVAR) && !defined(PS2_FITA_REPETIR)
        {
            /* o modo demonstração (M12): o título parado toca a fita DEMO.BIN; um botão de verdade ou o fim dela volta
             * ao título pelo reinício */
            int dq = Demo_Quadro(s_fluxo.estado == FLUXO_TITULO, botoes, Fita_Modo() == FITA_REPETINDO);
            if (dq == DEMO_COMECAR) {
                int fq = DemoCarregar(origem);
                if (fq > 0) {
                    Demo_Tocar();
                    Script_Semente(FITA_SEMENTE); /* o math.random da fita gravada (o fita.c fixa a mesma no build de gravação) */
                    Log("PS2ENGINE:DEMO comecou no quadro %d: o titulo parado %d s; a fita DEMO.BIN com %d quadros", quadro, PS2_DEMO_SEGUNDOS, fq);
                } else {
                    Demo_Desligar();
                    Log("PS2ENGINE:DEMO sem a fita DEMO.BIN (o disco/DEMO.BIN do projeto): a demonstracao fica desligada");
                }
            } else if (dq == DEMO_ACABAR) {
                Log("PS2ENGINE:DEMO acabou no quadro %d (%s, no quadro %d da fita); volta ao titulo pelo reinicio", quadro,
                    Demo_Fim() == DEMO_FIM_BOTAO ? "um botao" : "o fim da fita", Fita_Atual());
                VoltarAoTitulo(origem);
                Log("PS2ENGINE:DEMO FAIL o reinicio (LoadExecPS2 de %s) nao aconteceu", origem);
            }
            if (Demo_Tocando()) botoes = DemoNoQuadro();
            /* EF62 (21/11): o reset pelo controle (L1+L2+R1+R2+START+SELECT) volta ao título, como nos jogos da época */
            if (ResetPedido(botoes, s_fluxo.estado)) {
                Log("PS2ENGINE:RESET pelo controle no quadro %d: volta ao titulo", quadro);
                VoltarAoTitulo(origem);
            }
        }
#endif
#if defined(PS2_FITA_GRAVAR) || defined(PS2_FITA_REPETIR)
        botoes = FitaNoQuadro(botoes, &mundo); /* a fita (item 49k): grava o controle ou entrega o gravado */
#endif
        Doutor_Quadro(botoes); /* L1 + R1 + Select: as barras do tempo do quadro */
#if !defined(PS2_DESENHO_PS2GL) && !defined(PS2_480P) && !defined(PS2_SEM_480P)
        /* a convenção dos jogos de PS2 (8.2b): triângulo + X segurados nos primeiros 3 s ligam o 480p */
        if (!s_progressivo && quadro < 180 && (botoes & (PAD_TRIANGLE | PAD_CROSS)) == (PAD_TRIANGLE | PAD_CROSS)) {
            Video480p(&frame);
            Log("PS2ENGINE:VIDEOMODO 480p ligado por triangulo + X no quadro %d", quadro);
        }
#endif
        botoes_vistos |= botoes;
        /* as ferramentas do desenvolvimento (4.3): L3 + R3 recarrega o script do PC (host:jogo.lua, a pasta do ELF);
         * SELECT + R3 liga e desliga o inspetor de VRAM */
        {
            u32 novos = botoes & ~botoes_antes;
            char aviso[200] = "";
            if (((botoes & (PAD_L3 | PAD_R3)) == (PAD_L3 | PAD_R3) && (novos & (PAD_L3 | PAD_R3))) || RecargaMarcada(quadro)) {
                int r_ok = Script_Recarregar("host:jogo.lua", aviso, sizeof aviso);
                Log(r_ok ? "PS2ENGINE:RECARGA OK %s" : "PS2ENGINE:RECARGA FALHOU %s", aviso);
#ifndef PS2_DESENHO_PS2GL
                /* DT-103: as texturas (host:texN.bin) e o microprograma (host:vu1.bin) que o ps1cli ps2 recarregar gravou */
                RecarregarDoHost(aviso, sizeof aviso);
#endif
            }
#ifndef PS2_DESENHO_PS2GL
            if ((botoes & (PAD_SELECT | PAD_R3)) == (PAD_SELECT | PAD_R3) && (novos & (PAD_SELECT | PAD_R3))) Inspetor_Ligar(!Inspetor_Ligado());
#endif
            if (aviso[0]) aviso_quadros = 180;
            if (Inspetor_Ligado()) Inspetor_Legenda(aviso, sizeof aviso);
            if (aviso[0]) Mundo_Texto(&mundo, MUNDO_TEXTO_TESTE, 16, INSPETOR_Y + 120, aviso, 128, 128, 64);
            else if (aviso_quadros > 0 && --aviso_quadros == 0) Mundo_Texto(&mundo, MUNDO_TEXTO_TESTE, 0, 0, 0, 0, 0, 0);
            botoes_antes = botoes;
        }
        int mdx, mdy, mbot;
        Usb_Mouse(&mdx, &mdy, &mbot);
#if defined(PS2_FITA_GRAVAR) || defined(PS2_FITA_REPETIR)
        mdx = mdy = mbot = 0; /* a fita não guarda o mouse: nos builds de fita ele fica parado */
#endif
        mundo.yaw += (float)mdx * 0.004f; /* o mouse gira a câmera */
        if (s_pad_ok && !controle_info) {
            int modo, pressao, motores;
            if (Controle_Info(&modo, &pressao, &motores)) {
                controle_info = 1;
                Log("PS2ENGINE:CONTROLE OK no quadro %d: modo %s, pressao dos botoes %s, motores de vibracao %s", quadro, modo ? "DualShock" : "digital",
                    pressao ? "ligada" : "nao (o controle ou o PADMAN nao tem)", motores ? "ligados" : "nao (o controle ou o PADMAN nao tem)");
            }
        }
        if (s_pad_ok && !pad_estavel) {
            int st = padGetState(0, 0);
            if (st == PAD_STATE_STABLE || st == PAD_STATE_FINDCTP1) {
                pad_estavel = 1;
                Log("PS2ENGINE:PADTEST OK porta 0 pronta no quadro %d", quadro);
            } else if (quadro == 300) {
                Log("PS2ENGINE:PADTEST FAIL o controle nao ficou pronto (estado %d)", st);
                pad_estavel = -1;
            }
        }
        (void)musica;
        u32 t_med = cpu_ticks(); /* MJ10: o medidor por subsistema (fps.h) */
        Musica_Quadro(); /* a música e a voz em fluxo (sem as duas, volta na hora) */
        Fps_Medir(MED_SOM, cpu_ticks() - t_med);
        Rede_Quadro(quadro); /* a rede (item 50c): só faz algo enquanto espera o IP */
        Https_Quadro(); /* o HTTPS (RM1): só anda com pedido aberto; sem HTTPS=sim é vazio */
        EnetJogo_Quadro(); /* o ENet (RM4): só anda com a ligação aberta; sem REDE=sim é vazio */
        Telem_CentralQuadro(quadro, botoes); /* ES16: a volta à Central PRDS (só quando ela abriu o jogo) */
#ifdef PS2_MENU
        {
            u32 bf = botoes;
#ifdef PS2_MENU_TESTE
            bf |= Fluxo_RoteiroTeste(quadro); /* o gate passa pelo menu sem ninguém no controle */
#endif
            int antes = s_fluxo.estado, item_antes = s_fluxo.item;
            Fluxo_Quadro(&s_fluxo, bf);
            {
                /* os sons do menu: o "sons/blip" ao mover (o item ou um valor das opções) e o "sons/confirmar" ao trocar de
                 * tela, se o jogo tem esses efeitos (o sintetizador do Studio, a aba 📦 Conteúdo) */
                static int som_blip = -2, som_ok = -2;
                if (som_blip == -2) {
                    som_blip = som_ok = -1;
                    for (int k = 0; k < g_SonsCount; k++) {
                        if (g_Sons[k].nome && strcmp(g_Sons[k].nome, "sons/blip") == 0) som_blip = k;
                        if (g_Sons[k].nome && strcmp(g_Sons[k].nome, "sons/confirmar") == 0) som_ok = k;
                    }
                }
                if (s_fluxo.estado != antes) {
                    if (som_ok >= 0) Som_Tocar(som_ok, 80);
                } else if (som_blip >= 0 && (s_fluxo.item != item_antes || (s_fluxo.estado == FLUXO_OPCOES && s_fluxo.opcoes_mudaram)))
                    Som_Tocar(som_blip, 70);
            }
            FluxoQuadro(&mundo, &frame, quadro, antes);
            if (s_fluxo.estado == FLUXO_ONLINE) { /* o JOGAR ONLINE do menu (item 50d): o lobby na tela */
                if (!s_lobby_aberto) LobbyAbrir(0);
                int r = LobbyQuadro(&mundo, bf, quadro);
                if (r < 0) Fluxo_OnlineVoltou(&s_fluxo);
                else if (r > 0) Fluxo_OnlineComecou(&s_fluxo);
            }
        }
        int no_jogo = s_fluxo.estado == FLUXO_JOGO;
#else
        int no_jogo = 1;
#endif
        /* a pausa (item 28e): o Start no jogo (fora do fade e do diálogo) congela tudo; o quadro do Start ainda desenha o
         * mundo e guarda a tela */
#ifdef PS2_MENU_TESTE
        if (no_jogo) {
            /* o roteiro do gate no jogo: o X fecha a fala do novo_jogo(), o Start pausa e o outro volta */
            /* (item 52d) no meio da pausa, o Triângulo abre o modo foto, a câmera solta anda e vira, e o Triângulo volta */
            static const int rj[][2] = { { 200, PAD_CROSS }, { 215, PAD_CROSS }, { 250, PAD_START }, { 262, PAD_TRIANGLE }, { 266, PAD_UP },
                                         { 268, PAD_UP }, { 270, PAD_UP }, { 272, PAD_UP }, { 274, PAD_UP }, { 276, PAD_UP }, { 278, PAD_L1 },
                                         { 282, PAD_TRIANGLE }, { 290, PAD_START },
                                         { 296, PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_SELECT }, { 306, PAD_TRIANGLE } };
            for (unsigned k = 0; k < sizeof rj / sizeof rj[0]; k++)
                if (quadro >= rj[k][0] && quadro < rj[k][0] + 2) botoes |= (u32)rj[k][1];
        }
#endif
#ifdef PS2_FPS
        /* M13: o menu de depuração (L1 + L2 + R1 + R2 + Select), só nos builds de teste; aberto, o jogo espera e os botões
         * ficam com ele (o quadro que fecha também: o X que escolheu não vai para o jogo) */
        int dep_aberto = 0;
        if (no_jogo || Dep_Aberto()) {
            int dep_antes = Dep_Aberto();
            s_dep_x = mundo.jog.x;
            s_dep_z = mundo.jog.z;
            DepConhecerSalas(mundo.jog.x, mundo.jog.y, mundo.jog.z, mundo.yaw, 0);
            Dep_Onde(Sala_Atual(), mundo.jog.x, mundo.jog.y, mundo.jog.z);
            dep_aberto = Dep_Quadro(botoes);
            if (dep_aberto && !dep_antes) {
                DepConhecerSalas(mundo.jog.x, mundo.jog.y, mundo.jog.z, mundo.yaw, 1);
                Log("PS2ENGINE:DEPURAR aberto no quadro %d (%d salas conhecidas)", quadro, Dep_Salas());
            } else if (!dep_aberto && dep_antes)
                Log("PS2ENGINE:DEPURAR fechado no quadro %d: %s", quadro, Dep_Mensagem());
            if (dep_aberto || dep_antes) botoes = 0;
        }
#endif
        if (s_lobby_aberto && s_lobby_da_pausa) {
            /* o lobby aberto pela pausa (o Select, item 50d): ele fica com os botões e a pausa continua */
            if (LobbyQuadro(&mundo, botoes, quadro) > 0) {
                Pausa_Fechar();
                mundo.pausa = PAUSA_FORA;
                Script_OnlineComecar(s_lobby.semente, s_lobby.meu_id, s_lobby.lider);
            } else if (!s_lobby_aberto) Log("PS2ENGINE:LOBBY fechado, de volta a pausa");
            botoes = 0;
        } else if (no_jogo && Sala_Escuro() == 0 && !Dialogo_Aberto() && !Cin_Tocando()) {
            mundo.pausa = Pausa_Quadro(botoes);
#ifdef PS2_REDE
            static u32 sel_antes;
            if (mundo.pausa == PAUSA_ABERTA && (botoes & PAD_SELECT) && !(sel_antes & PAD_SELECT) && !Online_Ativo()) LobbyAbrir(1);
            sel_antes = botoes;
#endif
            if (Script_PediuLobby() && !Online_Ativo()) LobbyAbrir(1); /* o ps2.online_lobby() do script */
        } else {
            Pausa_Fechar();
            mundo.pausa = PAUSA_FORA;
        }
        Mundo_BotoesFoto(mundo.pausa == PAUSA_FOTO ? botoes : 0u); /* a câmera solta do modo foto (item 52d) */
        {
            static int pausa_antes, pausa_quadros;
            /* FOTOJOGO (item 52d): o que o jogo tinha ao abrir a pausa tem de estar igual ao fechar, depois do modo foto */
            static Jogador f_jog;
            static Personagem f_pers;
            static float f_yaw, f_dist, f_cam_yaw, f_cam0[3], f_cam1[3];
            static Entidade f_ent[ENT_MAX];
            static int f_fotos, f_hud_jogo, f_hud_foto;
            if (mundo.pausa == PAUSA_CAPTURAR && pausa_antes == PAUSA_FORA) {
                Log("PS2ENGINE:PAUSA aberta no quadro %d", quadro);
                pausa_quadros = 0;
                f_jog = mundo.jog;
                f_pers = mundo.pers;
                f_yaw = mundo.yaw;
                f_dist = mundo.distancia;
                f_cam_yaw = mundo.cam_yaw;
                for (int k = 0; k < ENT_MAX; k++) {
                    const Entidade *e = Ent_Pegar(k);
                    if (e) f_ent[k] = *e;
                    else memset(&f_ent[k], 0, sizeof f_ent[k]);
                }
                f_fotos = f_hud_foto = 0;
                f_hud_jogo = Mundo_HudItens();
            } else if (mundo.pausa == PAUSA_CAPTURAR)
                Log("PS2ENGINE:PAUSA de volta do modo foto no quadro %d", quadro);
            else if (mundo.pausa == PAUSA_ABERTA)
                pausa_quadros++;
            else if (mundo.pausa == PAUSA_FOTO) {
                if (pausa_antes != PAUSA_FOTO) Log("PS2ENGINE:PAUSA modo foto no quadro %d", quadro);
                pausa_quadros++;
                if (f_fotos == 1) Camera_FotoPosicao(f_cam0);
                f_fotos++;
                Camera_FotoPosicao(f_cam1);
                if (f_fotos > 1 && Mundo_HudItens() > f_hud_foto) f_hud_foto = Mundo_HudItens(); /* o quadro anterior, já no modo foto */
            } else if (pausa_antes != PAUSA_FORA) {
                Log("PS2ENGINE:PAUSA fechada no quadro %d (%d quadros parados: o script, as entidades e o jogador)", quadro, pausa_quadros);
                if (f_fotos > 0) {
                    int iguais = memcmp(&f_jog, &mundo.jog, sizeof f_jog) == 0 && memcmp(&f_pers, &mundo.pers, sizeof f_pers) == 0 &&
                                 f_yaw == mundo.yaw && f_dist == mundo.distancia && f_cam_yaw == mundo.cam_yaw;
                    int ents = 0;
                    for (int k = 0; k < ENT_MAX; k++) {
                        const Entidade *e = Ent_Pegar(k);
                        Entidade z;
                        memset(&z, 0, sizeof z);
                        ents += memcmp(e ? e : &z, &f_ent[k], sizeof z) != 0;
                    }
                    float dx = f_cam1[0] - f_cam0[0], dy = f_cam1[1] - f_cam0[1], dz = f_cam1[2] - f_cam0[2];
                    float andou = sqrtf(dx * dx + dy * dy + dz * dz);
                    int ok = iguais && ents == 0 && andou > 0.5f && f_hud_foto == 0;
                    Log(ok ? "PS2ENGINE:FOTOJOGO OK o modo foto aberto %d quadros, a camera solta andou %.2f m; o HUD: %d itens no jogo, %d no modo foto; ao voltar o jogador, o personagem, a camera e as entidades iguais"
                           : "PS2ENGINE:FOTOJOGO FAIL modo foto %d quadros, a camera andou %.2f m, HUD %d/%d, jogo igual %d, entidades diferentes %d",
                        f_fotos, (double)andou, f_hud_jogo, f_hud_foto, iguais, ents);
                }
            }
            pausa_antes = mundo.pausa;
        }
        if (mundo.pausa != PAUSA_FORA) no_jogo = 0;
#ifdef PS2_FPS
        if (dep_aberto) no_jogo = 0; /* M13: o menu de depuração aberto congela o jogo */
#endif
        if (Online_Ativo()) OnlineJogo(&mundo, quadro); /* a partida online (item 50f) */
        /* no menu o script do jogo espera e o mundo anda sem os botões (a cena fica viva atrás do menu); na troca de sala
         * (o fade), também */
        if (no_jogo) {
            float chegada[4];
            if (Sala_Quadro(mundo.jog.x, mundo.jog.y, mundo.jog.z, chegada)) {
                Jogador_Iniciar(&mundo.jog, chegada[0], chegada[1], chegada[2]);
                mundo.yaw = chegada[3];
            }
            if (Sala_Escuro() > 0) botoes = 0;
            /* a cena cinematográfica (item 49h): o Start pula; os botões não vão para o jogo enquanto ela toca */
            {
                static u32 cin_antes;
                if (Cin_Tocando()) {
                    Cin_Quadro((botoes & PAD_START) && !(cin_antes & PAD_START));
                    cin_antes = botoes;
                    botoes = 0;
                } else cin_antes = botoes;
                if (Cin_Acabou()) {
                    if (s_cine_estado == 1) s_cine_estado = 2;
                    Script_CinematicaFim(Cin_Nome());
                }
            }
            /* o diálogo: o X dele não vai para o jogo nem para as entidades (para não abrir de novo a mesma fala) */
            {
                static u32 dx_antes;
                int aberto = Dialogo_Aberto();
                if (aberto) /* EF59: cima e baixo mudam a escolha quando as opções estão na tela */
                    Dialogo_Direcao(((botoes & PAD_DOWN) && !(dx_antes & PAD_DOWN)) - ((botoes & PAD_UP) && !(dx_antes & PAD_UP)));
                int fechou = Dialogo_Quadro(aberto && (botoes & PAD_CROSS) && !(dx_antes & PAD_CROSS));
                dx_antes = botoes;
                if (fechou) Script_DialogoFim(fechou, Dialogo_Escolhida());
                /* a regra da conversa: parado enquanto ela dura, e o movimento travado até soltar depois dela */
                botoes = Dialogo_Entrada(botoes, aberto || fechou || Dialogo_Aberto(), PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT | PAD_CROSS);
            }
            /* S2: sistemas universais do PS2 (efeitos RW, ciclo 24h, tentaculos, enigmas 7-tipos, arsenal/RPG/loja, minimapa) */
            {
                static u32 s_ext_antes = 0;
                u32 novos_ext = botoes & ~s_ext_antes;
                s_ext_antes = botoes;
                const float dt_ext = 1.0f / 60.0f;
                float sol_d[3], sol_c[3], amb_c[3];
                Rw_AtualizarEfeitos(dt_ext);
                CeuVivo_PassoCiclo(dt_ext, sol_d, sol_c, amb_c);
                if (CeuVivo_CicloAtivo()) {
                    Luz_Direcional(0, sol_d[0], sol_d[1], sol_d[2], sol_c[0], sol_c[1], sol_c[2]);
                    Luz_Ambiente(amb_c[0], amb_c[1], amb_c[2]);
                }
                Tent2_Passo(dt_ext);
                {
                    static float s_fx = 0.0f, s_fz = 0.0f;
                    static int s_fini = 0;
                    float mv_x = s_fini ? (mundo.jog.x - s_fx) / dt_ext : 0.0f;
                    float mv_z = s_fini ? (mundo.jog.z - s_fz) / dt_ext : 0.0f;
                    s_fini = 1;
                    Fis2_Passo(dt_ext, &mundo.jog.x, &mundo.jog.y, &mundo.jog.z, &mundo.jog.vy, mv_x, mv_z, (botoes & PAD_CROSS) != 0);
                    s_fx = mundo.jog.x;
                    s_fz = mundo.jog.z;
                }
                Enigma2_Passo(novos_ext);
                ArsenalRpg2_Passo(dt_ext, novos_ext);
                {
                    float mnx = -20.0f, mnz = -20.0f, mxx = 20.0f, mxz = 20.0f;
                    if (mundo.n_caixas > 0) {
                        mnx = mxx = mundo.caixas[0].min[0];
                        mnz = mxz = mundo.caixas[0].min[2];
                        for (int k = 0; k < mundo.n_caixas; k++) {
                            if (mundo.caixas[k].min[0] < mnx) mnx = mundo.caixas[k].min[0];
                            if (mundo.caixas[k].max[0] > mxx) mxx = mundo.caixas[k].max[0];
                            if (mundo.caixas[k].min[2] < mnz) mnz = mundo.caixas[k].min[2];
                            if (mundo.caixas[k].max[2] > mxz) mxz = mundo.caixas[k].max[2];
                        }
                    }
                    HudPs2_MinimapaEstado(mnx, mnz, mxx, mxz, mundo.jog.x, mundo.jog.z);
                }
                if (Enigma2_Ativo() || Inv2_Aberto() || Loja2_Aberta() || Batalha2_Ativa()) botoes = 0;
            }
            /* as entidades: o campo de direções a cada CAMPO_QUADROS quadros (as paredes = as caixas do mundo), a máquina de
             * estados de cada uma e os eventos para o script */
            {
                static u32 x_antes;
                /* a busca aos pedaços (DT-202): começa a cada CAMPO_QUADROS quadros (as paredes de agora) e anda CAMPO_PASSO
                 * células por quadro; os inimigos seguem o campo anterior até ela acabar */
                if (quadro % CAMPO_QUADROS == 0 && !Campo_EmCurso()) {
                    static float mins[JOG_CAIXAS_MAX][3], maxs[JOG_CAIXAS_MAX][3];
                    for (int k = 0; k < mundo.n_caixas; k++)
                        for (int e = 0; e < 3; e++) {
                            mins[k][e] = mundo.caixas[k].min[e];
                            maxs[k][e] = mundo.caixas[k].max[e];
                        }
                    Campo_Paredes((const float(*)[3])mins, (const float(*)[3])maxs, mundo.n_caixas, mundo.jog.y + 0.2f, mundo.jog.y + 1.8f);
                    Campo_Passo(mundo.jog.x, mundo.jog.z, 1, CAMPO_PASSO);
                } else if (Campo_EmCurso())
                    Campo_Passo(mundo.jog.x, mundo.jog.z, 0, CAMPO_PASSO);
                const float jp[3] = { mundo.jog.x, mundo.jog.y, mundo.jog.z };
                Spawn_Quadro(jp);
                {
                    /* o aviso de custo: muitas entidades vivas pesam no EE e na VU1 (uma vez por sala) */
                    static int avisou_quadro = -1;
                    int vivas = 0;
                    for (int k = 0; k < ENT_MAX; k++) {
                        const Entidade *en = Ent_Pegar(k);
                        vivas += en && en->estado != EST_MORTO;
                    }
                    if (vivas > SPAWN_AVISO && avisou_quadro < 0) {
                        Log("PS2ENGINE:AVISO %d entidades vivas (acima de %d pesa no EE e na VU1)", vivas, SPAWN_AVISO);
                        avisou_quadro = quadro;
                    } else if (vivas <= SPAWN_AVISO) avisou_quadro = -1;
                }
                /* 09/11 (I5): o jogador não entra no companheiro */
                Ent_Empurrar(&mundo.jog.x, &mundo.jog.z, 0.3f);
                t_med = cpu_ticks();
                Mult_Quadro(jp); /* U2: a multidão anda e põe os 32 mais perto nos lugares de desenho (antes da IA, que os pula) */
                Ent_Quadro(jp, (botoes & PAD_CROSS) && !(x_antes & PAD_CROSS));
                Fps_Medir(MED_IA, cpu_ticks() - t_med);
                /* a música de combate da sala (item 50g); 07/11 (a tensão do PS1): com o ps2.tensao, um inimigo vivo a menos
                 * da distância dada já põe a faixa tensa, antes de perseguir */
                {
                    float jp[3] = { mundo.jog.x, mundo.jog.y, mundo.jog.z };
                    float tens = Script_Tensao();
                    MusCombate_Quadro(Ent_Perseguindo() || (tens > 0.0f && Ent_DistanciaInimigo(jp) < tens));
                    /* F32: a ameaça das camadas: perseguindo = 1; senão o inimigo mais perto dentro do raio, até 0,5 */
                    float cr = Musica_CamadasRaio();
                    if (cr > 0.0f) {
                        float d = Ent_DistanciaInimigo(jp);
                        Musica_Ameaca(Ent_Perseguindo() ? 1.0f : (d < cr ? 0.5f * (1.0f - d / cr) : 0.0f));
                    }
                }
                x_antes = botoes;
                EntEvento ev[ENT_EVENTOS];
                int n_ev = Ent_Eventos(ev, ENT_EVENTOS);
                for (int k = 0; k < n_ev; k++) {
                    if (ev[k].tipo == EV_FALAR) Boca_Falante(ev[k].id); /* quem conversa é quem mexe a boca (item 52b) */
                    if (ev[k].tipo == EV_ATAQUE && Dep_Invencivel()) continue; /* M13: o invencível do menu de depuração */
                    Script_EventoEntidade(ev[k].id, Ent_NomeEvento(ev[k].tipo), ev[k].valor);
                }
            }
            /* o vídeo pedido no quadro anterior, fora da medida do tempo do Lua (LUAQUADRO) */
            {
                const char *video = Script_VideoPedido();
                if (video) {
                    VIGIA_PAUSA(1); /* o vídeo tem o laço dele */
                    TocarVideoPedido(video, &frame, &z);
                    VIGIA_PAUSA(0);
                }
            }
            u32 t_lua = cpu_ticks();
            VIGIA_ETAPA("o script Lua (Script_Quadro)");
            Script_Quadro(quadro + 1, botoes);
            Fps_Medir(MED_LUA, cpu_ticks() - t_lua);
            VIGIA_ETAPA("a logica depois do Lua");
            if (Lut_Quantos() > 0) {
                /* os lutadores (item 55, E3): a física em ponto fixo, o hitstop, os clipes e os corpos; o jogador vai para
                 * onde o 1º está (a câmera, a sombra e o som continuam seguindo o jogador) */
                Lut_Passo(mundo.jog_alvo);
                const Lutador *l0 = Lut_Pegar(0);
                mundo.jog_externo = 1;
                mundo.jog_alvo_chao = l0->no_chao;
                mundo.jog_alvo_yaw = l0->lado > 0 ? 1.5707963f : -1.5707963f;
                mundo.jog_oculto = l0->ent >= 0;
            } else mundo.jog_externo = mundo.jog_oculto = 0;
            if (quadro + 1 > 30 && quadro + 1 <= 300 && Script_Rodando()) {
                u32 d = cpu_ticks() - t_lua;
                if (d > s_lua_pior) s_lua_pior = d;
                s_lua_soma += d;
                s_lua_n++;
            }
            t_med = cpu_ticks();
            Som_Quadro3d(mundo.vista); /* o volume e o lado dos sons 3D pela câmera do último quadro */
            Boca_Quadro();             /* o relógio do lip-sync das falas da RAM de som (item 52b) */
            {
                const float jp_amb[3] = { mundo.jog.x, mundo.jog.y, mundo.jog.z };
                Amb_Quadro(jp_amb, (const float *)mundo.vista); /* os sons de ambiente (item 49j): o volume pela posição */
            }
            Fps_Medir(MED_SOM, cpu_ticks() - t_med);
            if (Creditos_Quadro()) Script_CreditosFim(); /* os créditos sobem; no fim, o creditos_fim() do script */
        } else botoes = 0;
        int montou_obj = Mundo_ObjetosAtualizar(&mundo);
        {
            static char rel_sala[360]; /* HE2 etapa 2: a sala montada no modo sala (os objetos lidos do disco) */
            if (montou_obj > 0 && Mundo_SalaRelatorio(rel_sala, sizeof rel_sala)) {
                Log("PS2ENGINE:PACOTESALA %s", rel_sala);
#ifdef PS2_RELATORIO
                Rel_Marco("os objetos da sala montados e as texturas na VRAM");
#endif
            }
        }
        if (montou_obj < 0) {
            struct mallinfo mi = mallinfo();
            Log("PS2ENGINE:OBJETOS FAIL sem memoria para remontar os objetos posicionados (%d vertices; heap livre %d KB)", mundo.n_modelos, mi.fordblks / 1024);
        }
        else if (Mundo_ObjetosFaltaram() > 0) {
            static int avisou_obj;
            if (!avisou_obj) Log("PS2ENGINE:AVISO %d objeto(s) posicionado(s) ficaram de fora (passou de %d vertices somados)", Mundo_ObjetosFaltaram(), MODELOS_MAX_VERTS);
            avisou_obj = 1;
        }
        {
            /* a oclusão de ambiente (item 52a): uma linha por sala montada (os objetos achados na tabela do PC) */
            const char *ao_sala;
            int ao_obj, ao_com, ao_vert;
            if (Mundo_OclusaoNova(&ao_sala, &ao_obj, &ao_com, &ao_vert))
                Log("PS2ENGINE:OCLUSAO sala=%s objetos=%d com_oclusao=%d vertices=%d", ao_sala, ao_obj, ao_com, ao_vert);
            /* e no terreno (DT-200): a versão da sala posta nas cores dele, com a cor do vértice mais escuro contra a do PC */
            char aot[160];
            int aot_r = Mundo_OclusaoTerrenoNova(aot, sizeof aot);
            if (aot_r) Log(aot_r == 1 ? "PS2ENGINE:OCLUSAOTERRENO OK %s" : "PS2ENGINE:OCLUSAOTERRENO FAIL %s", aot);
#ifndef PS2_ENTREGA
            /* MJ6: a luz assada que veio pronta do PC contra a conta do console, uma vez por sala */
            char lpc[200];
            int lpc_r = Mundo_LuzPcNova(&mundo, lpc, sizeof lpc);
            if (lpc_r) Log(lpc_r == 1 ? "PS2ENGINE:LUZPC OK %s" : "PS2ENGINE:LUZPC FAIL %s", lpc);
#endif
        }
        {
            /* o robô de QA (item 52a): os botões que o teste/robo.lua apertou neste quadro (nunca na troca de sala) */
            u32 rb = Script_RoboBotoes();
            if (!Sala_Escuro()) botoes |= rb;
        }
        /* o reverb automático (item 52b): a sala nova já virou caixas de colisão; sem a escolha à mão do entrar_sala, o modo
         * vem do volume da caixa que cabe todas elas */
        if (Reverb_AutoPendente()) {
            float vol_sala;
            const char *rv = Reverb_Auto((const float *)mundo.caixas, mundo.n_caixas, &vol_sala);
            Log("PS2ENGINE:REVERBSALA %s: reverb automatico %s (%.0f m3 em %d caixa(s))", Sala_Atual(), rv, (double)vol_sala, mundo.n_caixas);
        }
        /* o script pode ter aberto uma conversa neste quadro (o "falar" de uma entidade): o jogador já fica parado nele */
        if (Dialogo_Aberto()) botoes = Dialogo_Entrada(botoes, 1, PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT | PAD_CROSS);
        int mundo_parado = 0; /* ED4b: a câmera lenta e o quadro a quadro do build de teste seguram o mundo neste quadro */
#ifndef PS2_ENTREGA
        {
            /* ED4b (21/11): a câmera livre do build de teste: SELECT+L3 liga e desliga (o SELECT+R3 é o inspetor de VRAM);
             * a posição e a sala na tela. 04/12: com o SELECT, o Triângulo liga a câmera lenta (o mundo anda 1 quadro em
             * 4), o Quadrado para o mundo e a Bola avança um quadro parado */
            static u32 livre_antes;
            static int lento, parado;
            static float lt0[3], lt_meio;
            /* LIVRETEST: liga a câmera livre, voa 9 quadros para a frente e 9 para trás e confere que voltou ao lugar */
            if (quadro == 308 && !Mundo_LivreLigada()) {
                lt0[0] = mundo.jog.x, lt0[1] = mundo.jog.y, lt0[2] = mundo.jog.z;
                Mundo_Livre(1);
            }
            if (quadro >= 309 && quadro < 327 && Mundo_LivreLigada()) botoes = quadro < 318 ? PAD_UP : PAD_DOWN;
            if (quadro == 318) lt_meio = fabsf(mundo.jog.x - lt0[0]) + fabsf(mundo.jog.z - lt0[2]);
            if (quadro == 327 && Mundo_LivreLigada()) {
                float volta = fabsf(mundo.jog.x - lt0[0]) + fabsf(mundo.jog.y - lt0[1]) + fabsf(mundo.jog.z - lt0[2]);
                Mundo_Livre(0);
                Log(lt_meio > 0.2f && volta < 0.05f ? "PS2ENGINE:LIVRETEST OK voou %.2f m e voltou a %.3f m do lugar"
                                                     : "PS2ENGINE:LIVRETEST FAIL voou %.2f m e voltou a %.3f m do lugar",
                    (double)lt_meio, (double)volta);
            }
            u32 livre_combo = PAD_SELECT | PAD_L3, sel_novos = botoes & ~livre_antes;
            if ((botoes & livre_combo) == livre_combo && (livre_antes & livre_combo) != livre_combo) {
                Mundo_Livre(!Mundo_LivreLigada());
                Log("PS2ENGINE:CAMERALIVRE %s no quadro %d", Mundo_LivreLigada() ? "ligada" : "desligada", quadro);
                if (!Mundo_LivreLigada()) Mundo_Texto(&mundo, 8, 0, 0, 0, 0, 0, 0);
            }
            if ((botoes & PAD_SELECT) && (sel_novos & PAD_TRIANGLE)) {
                lento = !lento;
                Log("PS2ENGINE:CAMERALENTA %s no quadro %d", lento ? "ligada" : "desligada", quadro);
            }
            if ((botoes & PAD_SELECT) && (sel_novos & PAD_SQUARE)) {
                parado = !parado;
                Log("PS2ENGINE:QUADROAQUADRO %s no quadro %d", parado ? "parado" : "solto", quadro);
            }
            mundo_parado = parado ? !((botoes & PAD_SELECT) && (sel_novos & PAD_CIRCLE)) : (lento && (quadro & 3) != 0);
            livre_antes = botoes;
            if (Mundo_LivreLigada()) {
                char lt[64];
                snprintf(lt, sizeof lt, "LIVRE %.1f %.1f %.1f %s", (double)mundo.jog.x, (double)mundo.jog.y, (double)mundo.jog.z, Sala_Atual());
                Mundo_Texto(&mundo, 8, 20, 400, lt, 255, 220, 0);
            }
        }
#endif
        if (!mundo_parado) {
            Mundo_Atualizar(&mundo, mundo.jog_externo ? 0u : botoes); /* na pausa ele volta sem mexer em nada (o mundo para) */
            if (!Pausa_Ligada()) Fisica_Passo(mundo.caixas, mundo.n_caixas); /* os corpos do ODE (TJ5a): param na pausa */
        }
        {
            /* a lanterna (07/11): do peito do jogador para onde o corpo olha, com o balanço quando ele anda */
            static float lan_x, lan_z;
            float dx = mundo.jog.x - lan_x, dz = mundo.jog.z - lan_z;
            lan_x = mundo.jog.x;
            lan_z = mundo.jog.z;
            int andando = dx * dx + dz * dz > 0.0001f;
            Lanterna_Quadro(mundo.jog.x, mundo.jog.y, mundo.jog.z, mundo.pers.yaw, andando, mundo.jog.no_chao ? mundo.jog.y : 0.0f, Mundo_Raio);
            {
                /* RV19: a luz viva deste quadro (o facho da lanterna e o piscar); as cores saem no Mundo_ObjetosAtualizar */
                static int lv_quadro;
                float lv_o[3], lv_d[3];
                Lanterna_Origem(lv_o);
                Lanterna_Direcao(lv_d);
                LuzViva_Facho(Lanterna_Ligada(), lv_o, lv_d);
                LuzViva_Quadro(lv_quadro++);
            }
            TelaFx_Quadro(); /* os efeitos de tela (07/11): o corte e o clarão somem */
            {
                /* o combate (07/11): o fôlego (correndo = acima da velocidade de andar, andando), o veneno e as zonas de
                 * perigo somam o dano que o jogo lê pelo ps2.dano_pendente */
                int correndo = andando && g_JogadorVelocidade > JOG_VELOCIDADE + 0.01f;
                Combate_FolegoPasso(1.0f / 60.0f, correndo);
                int tipo_zona = 0;
                /* AQ10: sem fôlego embaixo d'água, 10 de vida por segundo (o jogo lê pelo ps2.dano_pendente) */
                float afogando = mundo.jog.submerso && mundo.jog.folego <= 0.0f ? 10.0f / 60.0f : 0.0f;
                Script_DanoPendente(Combate_VenenoPasso(1.0f / 60.0f) + Combate_ZonasPasso(1.0f / 60.0f, mundo.jog.x, mundo.jog.z, &tipo_zona) + afogando,
                                    tipo_zona);
            }
            {
                /* os sustos (07/11): o som, o clarão branco, o tremor da câmera e a vibração */
                SustoDisparo sd[8];
                int ns = Sustos_Quadro(1.0f / 60.0f, mundo.jog.x, mundo.jog.z, SustoMarcaLigada, SustoLigarMarca, sd, 8);
                for (int k = 0; k < ns; k++) {
                    if ((sd[k].tipo_efeitos & SUSTO_SOM) && sd[k].som >= 0) Som_Tocar(sd[k].som, 100);
                    if (sd[k].tipo_efeitos & SUSTO_CLARAO) TelaFx_Clarao(255, 255, 255, 110, 10);
                    if (sd[k].tipo_efeitos & SUSTO_TREMOR) Camera_Tremor(sd[k].tremor);
                    if (sd[k].tipo_efeitos & SUSTO_VIBRAR) Controle_Vibrar(12, 220, 24);
                    Log("PS2ENGINE:SUSTO na sala %s (efeitos %d)", Sala_Atual(), sd[k].tipo_efeitos);
                }
            }
            /* o clima (07/11): a caixa da chuva em volta do jogador, os riscos de lado para a câmera */
            Clima_Quadro(mundo.jog.x, mundo.jog.y + 1.5f, mundo.jog.z, mundo.cam_modo != CAMERA_SEGUE ? mundo.cam_yaw : mundo.yaw,
                         mundo.jog.no_chao ? mundo.jog.y : 0.0f);
        }
        int tri = 0;
        Captura_Marcar((unsigned)quadro); /* M13: o número no cabeçalho da captura */
#ifdef PS2_FPS
        {
            u32 c_ciclos = 0, c_cache = 0;
            Cont_RodizioParar();
            Cont_Ultimo(&c_ciclos, &c_cache);
            if (quadro == 300) {
                Log("PS2ENGINE:CONTADORES no quadro 300: %u ciclos do EE na logica do quadro (antes do desenho) (%u us), %u perdas de cache (o evento 6; 0 no emulador)",
                    (unsigned)c_ciclos, (unsigned)(c_ciclos / 295u), (unsigned)c_cache);
                /* FR5: as médias do rodízio (60 quadros de cada par; o que o aparelho não conta fica em 0) */
                u32 md[CONT_PARES][2];
                if (Cont_Medias(md))
                    Log("PS2ENGINE:CONTRODIZIO por quadro: %u ciclos, %u instrucoes (IPC %u/100), desvios %u (mal previstos %u), loads %u, stores %u, cache PCR0 %u e PCR1 %u (o evento 6, DT-456)",
                        (unsigned)md[0][0], (unsigned)md[0][1], (unsigned)(md[0][0] ? (u32)((u64)md[0][1] * 100u / md[0][0]) : 0u),
                        (unsigned)md[1][0], (unsigned)md[1][1], (unsigned)md[2][0], (unsigned)md[2][1], (unsigned)md[3][0], (unsigned)md[3][1]);
            }
        }
#endif
        if (desenha) {
        VIGIA_ETAPA("o desenho (Mundo_Desenhar e o envio)");
        packet_t *p = pacotes[ctx];
#ifdef PS2_DESENHO_PS2GL
        /* o ps2gl: monta o quadro, espera o anterior acabar (frame = a tela pronta, para os autotestes) e, no fim
         * desta volta, troca as telas e manda desenhar */
        Gl_Comecar();
        t_med = cpu_ticks();
        tri = Mundo_Desenhar(&mundo, p, &frame, &z);
        Fps_Medir(MED_DESENHO, cpu_ticks() - t_med);
        Gl_Terminar(&frame);
#else
#ifdef PS2_SOBREPOR
        /* DT-303: o quadro anterior pode estar desenhando agora; este é montado na outra tela, no outro pacote do EE e na
         * outra cadeia da VIF1 (Vu1_ComecarQuadro), e só vai depois do fim dele (o FimDoQuadro, na barreira abaixo) */
        AlvoDoQuadro(&frame);
#else
        DesenharNaOutra(&frame);
#endif
        t_med = cpu_ticks();
        tri = Mundo_Desenhar(&mundo, p, &frame, &z);
        Fps_Medir(MED_DESENHO, cpu_ticks() - t_med);
        PacoteQuadro(&mundo, quadro, qw);
#ifdef PS2_SOBREPOR
        Doutor_FimEE(); /* o tempo do EE: a lógica e a montagem, sem a espera pelo quadro anterior */
        if (!Quadro_EsperarNoLugar()) ApontarFrame(&frame); /* (o fim aponta o FRAME do GS para a tela deste) */
#endif
        dma_wait_fast();
        Doutor_Envio();
#ifdef PS2_DESENHO_VU1
        Vu1_Enviar(); /* tudo pela VIF1: o que o EE montou (DIRECT), os lotes da VU1 e o texto (o doutor confere antes) */
#else
        FlushCache(0);
        if (Doutor_ValidarCadeia(p->data, 0, 1)) {
            if (Captura_Pedida()) Captura_Cadeia(p->data, 0); /* M13: a cadeia do GIF em host:quadro.bin */
            dma_channel_send_chain(DMA_CHANNEL_GIF, p->data, Mundo_UltimoTamanho(&mundo), 0, 0);
        }
#endif
        s_fq.tela = (int)frame.address;
        VIGIA_ETAPA("a espera do quadro (VU1 e GS)");
        Quadro_Enviado(FimDoQuadro);
        { /* F53: 4 KB do código conferidos por quadro (uma volta a cada ~10 s); avisa uma vez se a RAM do código mudou */
            static int codigo_avisou;
            if (Vigia_Codigo(1024) && !codigo_avisou) {
                codigo_avisou = 1;
                Log("PS2ENGINE:CODIGOMUDOU FAIL a soma do .text mudou no quadro %d (a RAM do codigo foi escrita)", quadro);
            }
        }
#ifdef PS2_SOBREPOR
        s_enviada = s_fq.tela; /* desenhando: o próximo vai na outra */
#else
        Quadro_EsperarNoLugar(); /* em série: o fim agora, como antes do DT-303 */
#endif
#endif
        ctx ^= 1;
        }
#ifdef PS2_QUEDA30
        else ritmo_trabalho += cpu_ticks() - t_volta; /* o passo só da lógica: o trabalho entra no próximo quadro desenhado */
#endif
        quadro++;
        LogDescarregar(0); /* AEC3: o registro no host: no máximo 1 vez por segundo */
#if !defined(PS2_ENTREGA) && !defined(PS2_DESENHO_PS2GL)
        /* FR1 (20/11/2026): o tempo do mar no EE nos builds de teste: a cada 2 s até o quadro 480, depois a cada 60 s
         * (MJ1, 24/11: a cada 2 s, as 186 linhas enchiam o registro do Farol antes do robô e da rota) */
        if (quadro % (quadro <= 480 ? 120 : 3600) == 0) {
            int mus[5];
            u32 pt[4];
            int mq = Mundo_MarTempos(mus);
            Mar_PassoTempos(pt);
            if (mq > 0)
                Log("PS2ENGINE:MARTEMPO %d quadros: textura %d us (onda %d, manchas %d, limiar %d, cor %d), ondas %d, fresnel %d, vertices %d, beira %d, total %d",
                    mq, mus[0], (int)(pt[0] / 295u / (u32)mq), (int)(pt[1] / 295u / (u32)mq), (int)(pt[2] / 295u / (u32)mq), (int)(pt[3] / 295u / (u32)mq),
                    mus[1], mus[2], mus[3], mus[4], mus[0] + mus[1] + mus[2] + mus[3] + mus[4]);
        }
#endif
        /* o FPS (fps.h): cada volta do laço pelo relógio do EE; nos builds de teste, no canto de cima a cada segundo */
        /* a pose ao vivo do celular (pose_ao_vivo.h): procura o host:pose_ao_vivo.bin e lê a cada 4 quadros */
        if (PoseAoVivo_Quadro() == 2) Log("PS2ENGINE:POSEVIVO_ARQUIVO achado %s (%d ossos): lido a cada %d quadros", POSEVIVO_ARQ, PoseAoVivo_Ossos(), POSEVIVO_A_CADA);
#ifndef PS2_ENTREGA
        /* HE18: a dica da engine acompanha o modo da câmera (só se a linha 1 ainda é a dica da engine, não a do jogo) */
        {
            static int dica_1p;
            int agora = Camera_PrimeiraAltura() > 0.0f;
            if (agora != dica_1p) {
                dica_1p = agora;
                const char *antes = agora ? "Direcional anda, X pula, L1/R1 gira" : "Analógico esq. anda, dir. mira, X pula";
                if (strcmp(mundo.textos[1].texto, antes) == 0) Mundo_Texto(&mundo, 1, 24, TELA_A - 18 - g_FonteLinha, DicaBotoes(), 96, 96, 110);
            }
        }
#endif
        if (desenha && Fps_Quadro(cpu_ticks())) {
            char ft[40];
            int fr, fg, fb;
            /* (22/11) encostado à direita, na linha de baixo do título: no x 390 da linha do título ele ficava por cima do
             * fim do letreiro da engine (a fonte de 16 px: o título vai até o x 424) */
            if (Fps_Mostrando() && Fps_Texto(ft, sizeof ft, &fr, &fg, &fb))
                Mundo_Texto(&mundo, MUNDO_TEXTO_FPS, TELA_L - 24 - Texto_Largura(ft), 18 + g_FonteLinha + 4, ft, fr, fg, fb);
            else Mundo_Texto(&mundo, MUNDO_TEXTO_FPS, 0, 0, 0, 0, 0, 0);
        }
        {
            /* MJ10: o medidor por subsistema; L1 + R1 + Start liga e desliga (ou o ps2.medidor) */
            static u32 med_botoes;
            const u32 med_comb = PAD_L1 | PAD_R1 | PAD_START;
            if ((botoes & med_comb) == med_comb && (med_botoes & med_comb) != med_comb) Fps_MedidorMostrar(!Fps_MedidorMostrando());
            med_botoes = botoes;
            if (Fps_MedidorQuadro()) {
                char mt[64];
                Fps_MedidorTexto(mt, sizeof mt);
                /* embaixo, acima da dica dos botões: no alto ele cobria o texto do TEXTOTEST (x 40, y 64) */
                if (Fps_MedidorMostrando()) Mundo_Texto(&mundo, MUNDO_TEXTO_MEDIDOR, 16, TELA_A - 18 - 2 * g_FonteLinha - 8, mt, 110, 110, 128);
                else Mundo_Texto(&mundo, MUNDO_TEXTO_MEDIDOR, 0, 0, 0, 0, 0, 0);
#ifndef PS2_ENTREGA
                if (quadro >= 300 && quadro < 330) Log("PS2ENGINE:MEDIDOR ms por quadro (media de 30): %s", mt);
#endif
            }
        }
        {
            /* F12: o monitor de hardware (ps2.monitor), refeito a cada 30 quadros, em vermelho com a folga do heap baixa */
            static int mon_q;
#ifndef PS2_ENTREGA
            static int mon_antes;
            if (quadro == 200) {
                mon_antes = Doutor_MonitorLigado();
                Doutor_Monitor(1, 0);
                mon_q = 0;
            }
#endif
            if (Doutor_MonitorLigado()) {
                if (mon_q-- <= 0) {
                    mon_q = 30;
                    u32 hl, pl;
                    unsigned su, st;
                    char mt[MUNDO_TEXTO_MAX];
                    Doutor_Folgas(&hl, &pl);
                    Som_Ram(&su, &st);
#ifdef PS2_DESENHO_VU1
                    int v1 = Vu1_Triangulos();
#else
                    int v1 = 0;
#endif
                    int al = Doutor_MonitorTexto(mt, sizeof mt, hl, pl, v1, tri > v1 ? tri - v1 : 0, Som_VozesAtivas(), su, st);
                    Mundo_Texto(&mundo, MUNDO_TEXTO_MONITOR, 16, TELA_A - 18 - 3 * g_FonteLinha - 12, mt, 128, al ? 32 : 128, al ? 32 : 128);
                }
            } else if (mon_q >= 0) {
                Mundo_Texto(&mundo, MUNDO_TEXTO_MONITOR, 0, 0, 0, 0, 0, 0);
                mon_q = -1;
            }
#ifndef PS2_ENTREGA
            if (quadro == 200) {
                /* MONITORTEST (F12): a conta com números conhecidos e a linha que ficou na tela */
                char mm[320];
                const char *tela = mundo.textos[MUNDO_TEXTO_MONITOR].texto;
                int ok = Doutor_TesteMonitor(mm, sizeof mm) && (strncmp(tela, "heap ", 5) == 0 || strncmp(tela, "! heap ", 7) == 0) &&
                         strstr(tela, " SPU2 ") != NULL;
                Log("PS2ENGINE:MONITORTEST %s %s; na tela: \"%s\"", ok ? "OK" : "FAIL", mm, tela);
                Doutor_Monitor(mon_antes, 0);
            }
#endif
        }
        if (quadro == 1) Log("PS2ENGINE:DRAWTEST OK primeiro quadro desenhado (%d triangulos)", tri);
        {
            /* DT-300: a 1ª vez que o jogador e um ator cruzaram a borda e foram cortados pela entrada do skin com o recorte */
            static int jr_antes, ar_antes;
            int jr, jv, ar, av;
            Mundo_SkinRecorte(&jr, &jv, &ar, &av);
            if (jr > 0 && jr_antes == 0) Log("PS2ENGINE:SKINRECORTE o jogador cruzou a borda e foi cortado na VU1 no quadro %d (%d vertices)", quadro, jv);
            if (ar > 0 && ar_antes == 0) Log("PS2ENGINE:SKINRECORTE um ator cruzou a borda e foi cortado na VU1 no quadro %d (%d vertices)", quadro, av);
            jr_antes = jr;
            ar_antes = ar;
        }
#ifndef PS2_ENTREGA /* os autotestes do laço (quadros 100 a 600): só no build de teste */
        /* XADREZ (DT-223): com objetos postos pelo jogo, nenhuma fileira do chão de xadrez do mundo de teste vai para a tela
         * (o quadro 420 vem depois dos autotestes de tela, que acabam no 360) */
        if (quadro == 420 && desenha)
            Log("PS2ENGINE:XADREZ %s %d fileiras do chao de teste no quadro; objetos postos %d", !Mundo_ObjetosPostos() || mundo.xadrez == 0 ? "OK" : "FAIL",
                mundo.xadrez, Mundo_ObjetosPostos());
#ifndef PS2_DESENHO_PS2GL
        /* LINHATEMPO (FR5, 21/11/2026): a linha do tempo de um quadro (o DMA, a VU1 e o GIF a cada 5 µs) em host:linha.csv */
        if (quadro == 140) Doutor_LinhaPedir();
        if (quadro == 142) {
            char lt[200];
            Doutor_LinhaResumo(lt, sizeof lt);
            int gravou = Doutor_LinhaGravar("host:linha.csv");
            Log(Doutor_LinhaAmostras() > 0 ? "PS2ENGINE:LINHATEMPO OK %s; %s" : "PS2ENGINE:LINHATEMPO FAIL %s; %s", lt,
                gravou ? "gravado em host:linha.csv" : "sem o host: do PC (o CSV nao foi gravado)");
        }
#endif
#ifdef PS2_MULTITAP
        /* MULTITAP (item 55, E3): as 4 entradas da porta 1 pelo libmtap */
        if (quadro == 120) Lut_MultitapAbrir();
        if (quadro == 300) {
            char mt[200];
            int mt_ok = Lut_TesteMultitap(mt, sizeof mt);
            Log(mt_ok > 0 ? "PS2ENGINE:MULTITAP OK %s" : "PS2ENGINE:MULTITAP FAIL %s", mt);
        }
#endif
        if (desenha && Lut_Quantos() > 0) Lut_ContarTela((const float *)mundo.vista, (const float *)mundo.view_screen); /* (item 55, E2) */
#if !defined(PS2_DESENHO_PS2GL) && !defined(PS2_TELA16)
        /* a mira no jogo: pede no quadro 100 e confere no 103 (lida ao fim dos quadros de verdade, no laço) */
        if (quadro == 100) Mundo_Mira(&mundo);
        if (quadro == 103) {
            float d = Mundo_Mira(&mundo);
            Log(d != 0.0f && d < 2000.0f ? "PS2ENGINE:MIRAJOGO OK o centro da tela no quadro 103: %s %.2f m" : "PS2ENGINE:MIRAJOGO FAIL %s %.2f",
                d < 0.0f ? "o fundo" : "a", (double)d);
        }
#endif
        TesteSaveIcone(quadro);
        if (quadro == 130) {
            /* o som 3D no jogo (item 29a): dois pontos, 2 m para cada lado do jogador, pela câmera do quadro; o lado do som
             * tem de ser o mesmo lado da tela onde o ponto aparece (a world_view vezes a projeção) */
            MATRIX ls, id;
            matrix_unit(id);
            create_local_screen(ls, id, mundo.vista, mundo.view_screen);
            int certos = 0, pans[2] = { 0, 0 };
            float sxs[2] = { 0, 0 };
            /* HE14 (22/11): os 2 m vão pelo eixo da direita da câmera (o x da vista: vista[0], vista[4], vista[8]), achatado
             * no chão, e não pelo X do mundo: no vagão do HL2 a câmera olha ao longo do X e os dois pontos ficavam na frente
             * e atrás dela (pan 0 e tela x 0 dos dois lados) */
            float dx = mundo.vista[0], dz = mundo.vista[8], dl = sqrtf(dx * dx + dz * dz);
            if (dl < 0.01f) dx = 1.0f, dz = 0.0f, dl = 1.0f;
            dx = dx / dl * 2.0f, dz = dz / dl * 2.0f;
            for (int k = 0; k < 2; k++) {
                float p3[3] = { mundo.jog.x + (k ? -dx : dx), mundo.jog.y + 1.0f, mundo.jog.z + (k ? -dz : dz) }, v[3];
                VECTOR h, pv = { p3[0], p3[1], p3[2], 1.0f };
                int vol;
                Som_NaVista((const float *)mundo.vista, p3, v);
                Som3d_Conta(v, SOM3D_ALCANCE, 100, &vol, &pans[k]);
                vector_apply(h, pv, ls);
                sxs[k] = h[3] != 0.0f ? h[0] / h[3] : 0.0f;
                certos += (pans[k] > 0) == (sxs[k] > 0.0f) && pans[k] != 0;
            }
            int canal = g_SonsCount > 0 ? Som_Tocar3d(0, 60, (const float[3]){ mundo.jog.x + dx, mundo.jog.y + 1.0f, mundo.jog.z + dz }, SOM3D_ALCANCE,
                                                      (const float *)mundo.vista)
                                        : -1;
            /* HE14 (22/11): o jogo cuja câmera, no quadro 130, está longe demais do jogador (mais que o alcance do som 3D)
             * ou ainda sem a vista (o vagão do HL2: pan 0 e tela x 0 dos dois lados) não tem o que conferir: SKIP com a
             * distância, em vez de FAIL */
            float jv[3];
            Som_NaVista((const float *)mundo.vista, (const float[3]){ mundo.jog.x, mundo.jog.y + 1.0f, mundo.jog.z }, jv);
            float dist = sqrtf(jv[0] * jv[0] + jv[1] * jv[1] + jv[2] * jv[2]);
            if (mundo.vista[15] == 0.0f || dist + 2.0f >= SOM3D_ALCANCE)
                Log("PS2ENGINE:SOM3DJOGO SKIP a camera do quadro 130 esta a %.1f m do jogador (o alcance do som 3D e %d m)%s: nao ha lado para conferir",
                    (double)dist, (int)SOM3D_ALCANCE, mundo.vista[15] == 0.0f ? " e sem a vista" : "");
            else
                Log(certos == 2 ? "PS2ENGINE:SOM3DJOGO OK o lado do som igual ao lado da tela: +2 m pan %d (tela x %.2f), -2 m pan %d (tela x %.2f); tocado no canal %d"
                                : "PS2ENGINE:SOM3DJOGO FAIL o lado do som igual ao lado da tela: +2 m pan %d (tela x %.2f), -2 m pan %d (tela x %.2f); tocado no canal %d",
                    pans[0], (double)sxs[0], pans[1], (double)sxs[1], canal);
        }
        if (quadro == 120) {
#if defined(PS2_DESENHO_PS2GL)
            Log("PS2ENGINE:VU1TEST OK %d triangulos pelo ps2gl (a VU1 com os microprogramas do ps2gl)", mundo.tri_vu1);
#elif defined(PS2_DESENHO_VU1)
            if (Vu1_Faltou()) Log("PS2ENGINE:VU1TEST FAIL o pacote da VIF1 nao coube (%d lotes)", Vu1_Lotes());
            else if (mundo.tri_vu1 == 0) Log("PS2ENGINE:VU1TEST FAIL nenhum triangulo foi para a VU1 (%d pelo EE)", mundo.tri_ee);
            else Log("PS2ENGINE:VU1TEST OK %d triangulos pela VU1 em %d lotes; %d pelo recorte do EE%s%s", mundo.tri_vu1, Vu1_Lotes(), mundo.tri_ee,
                     mundo.skin_vu ? "; o personagem com o skin pela VU1" : "",
#ifdef PS2_RECORTE_VU1
                     "; o recorte dos objetos na VU1 (RECORTE=vu1)"
#else
                     ""
#endif
            );
#else
            Log("PS2ENGINE:VU1TEST SKIP desenho pelo EE (ps2projeto.json \"desenho\": \"ee\"); %d triangulos", mundo.tri_ee);
#endif
            /* o jogador em pé no terreno (a gravidade levou os pés até a altura do chão em x, z) e os setores do quadro */
            if (Terreno_Existe()) {
                float chao = Terreno_Altura(mundo.jog.x, mundo.jog.z);
                int ok = mundo.jog.no_chao && fabsf(mundo.jog.y - chao) < 0.001f && mundo.terr_vu1 + mundo.terr_ee > 0;
                Log(ok ? "PS2ENGINE:TERRENOJOGO OK o jogador em pe no terreno (y %.3f, chao %.3f); setores: %d pela VU1, %d pelo EE, %d fora da tela"
                       : "PS2ENGINE:TERRENOJOGO FAIL o jogador em pe no terreno (y %.3f, chao %.3f); setores: %d pela VU1, %d pelo EE, %d fora da tela",
                    (double)mundo.jog.y, (double)chao, mundo.terr_vu1, mundo.terr_ee, mundo.terr_fora);
            }
#ifndef PS2_DESENHO_PS2GL
            {
                int ee, dma, vu, gs;
                Doutor_Tempos(&ee, &dma, &vu, &gs);
                Log("PS2ENGINE:DOUTORTEMPO OK quadro em microssegundos: EE %d, DMA %d, VU1 %d, GS %d; %d erro(s) do validador", ee, dma, vu, gs,
                    Doutor_ErrosTotal());
            }
#else
            Log("PS2ENGINE:DOUTORTEMPO SKIP ps2gl: o ps2gl manda o DMA dele");
#endif
            TesteTela(&frame); /* a tela ficou pronta (draw_wait_finish) e ainda não foi limpa */
            {
                /* LEITORGS (DT-104): o leitor próprio da VRAM igual ao ps2_screenshot nas linhas da tela */
#ifdef PS2_DESENHO_PS2GL
                Log("PS2ENGINE:LEITORGS SKIP ps2gl: o GS e a VIF1 sao da biblioteca");
#else
                char gm[160];
                int g_ok = GsLer_Teste(&frame, gm, sizeof gm);
                Log(g_ok ? "PS2ENGINE:LEITORGS OK %s" : "PS2ENGINE:LEITORGS FAIL %s", gm);
#endif
            }
            /* os botões apertados até aqui e onde o jogador está: a tela dos autotestes é a de quem não apertou nada (um
             * botão apertado no teclado do PC, com a janela do emulador em foco, muda a cena) */
            Log("PS2ENGINE:ENTRADA botoes 0x%04x ate o quadro 120; jogador em (%.2f, %.2f, %.2f)", (unsigned)botoes_vistos, (double)mundo.jog.x,
                (double)mundo.jog.y, (double)mundo.jog.z);
        }
#endif /* PS2_ENTREGA */
        {
            /* ps2.foto(nome) do Lua: a tela deste quadro em host:<nome>.ppm (só no PC; o jogo segue) */
            const char *foto = Script_FotoPedida();
            if (foto) GravarFoto(&frame, foto);
        }
#ifdef PS2_RELATORIO
        Rel_Quadro(cpu_ticks(), Sala_Atual(), quadro, botoes, &frame); /* o FPS por sala, as fotos e o registro a cada 30 s */
        {
            /* PRDS: onde o jogador está e o que aconteceu, para o PC (telemetria.h; o tools/prds/telemetria.py analisa) */
            TelemQuadro tq;
            memset(&tq, 0, sizeof tq);
            tq.ticks = cpu_ticks();
            tq.quadro = quadro;
            tq.sala = Sala_Atual();
            tq.x = mundo.jog.x;
            tq.y = mundo.jog.y;
            tq.z = mundo.jog.z;
            tq.cam = mundo.yaw;
            tq.no_chao = mundo.jog.no_chao;
            if (g_JogadorChao) {
                tq.tem_chao = 1;
                tq.chao_y = g_JogadorChao(mundo.jog.x, mundo.jog.z);
            }
            tq.quer_andar = (botoes & (PAD_UP | PAD_DOWN | PAD_LEFT | PAD_RIGHT)) != 0 || g_Controle.lx > 0.3f || g_Controle.lx < -0.3f ||
                            g_Controle.ly > 0.3f || g_Controle.ly < -0.3f;
            Telem_Quadro(&tq);
#ifdef PS2_REDE
            Telem_RedeQuadro();
#endif
        }
#endif
#if defined(PS2_MENU_TESTE) && defined(PS2_FPS) && !defined(PS2_DESENHO_PS2GL)
        if (quadro == 302) {
            /* DEPURARTELA (M13): o menu aberto pelo roteiro (o combo no 296) está na tela: na faixa do título (y 40 a 55, x 28
             * a 611), a caixa escura (8, 8, 16) e as letras claras do título */
            Tela_Ler(&frame, s_faixa, 0, 40, TELA_L, FAIXA);
            int escuro = 0, claro = 0, total = 0;
            for (int l = 0; l < FAIXA; l++)
                for (int x = 28; x < TELA_L - 28; x++) {
                    u32 px = s_faixa[l * TELA_L + x];
                    int r = (int)(px & 0xFF), g = (int)((px >> 8) & 0xFF), b = (int)((px >> 16) & 0xFF);
                    total++;
                    if (r <= 20 && g <= 20 && b <= 28) escuro++;
                    else if (r > 150 && g > 120) claro++;
                }
            int ok = Dep_Aberto() && escuro * 2 > total && claro > 40;
            Log(ok ? "PS2ENGINE:DEPURARTELA OK o menu aberto pelo combo (%d): na faixa do titulo %d de %d pixels da caixa escura e %d das letras"
                   : "PS2ENGINE:DEPURARTELA FAIL menu aberto %d: na faixa do titulo %d de %d pixels escuros (mais da metade) e %d claros (mais de 40)",
                Dep_Aberto(), escuro, total, claro);
        }
#endif
        {
            /* M13: a captura de um quadro (o menu de depuração, o ps2.capturar_quadro e o CAPTURATEST): a cadeia já foi
             * gravada no envio; agora a tela pronta, a conferência lendo o arquivo de volta e o registro */
            static int cap_teste = -1;
#ifdef PS2_FPS /* (a ISO final, FPS=nao, não grava 1,7 MB no PC a cada partida) */
            if (quadro == 140 && cap_teste < 0) {
#ifdef PS2_DESENHO_PS2GL
                Log("PS2ENGINE:CAPTURATEST SKIP no ps2gl a cadeia do quadro e da biblioteca");
                cap_teste = 0;
#else
                Captura_Pedir("quadro");
                cap_teste = quadro;
#endif
            }
#endif
            char ppm[40];
            if (Captura_Feita(ppm, sizeof ppm)) {
                const CapturaInfo *ci = Captura_Info();
                if (!ci->erro) GravarFoto(&frame, ppm);
                char cm[360];
                int c_ok = Captura_Conferir(cm, sizeof cm);
                if (cap_teste > 0) {
                    int pulou = ci->erro == 1;
                    Log(c_ok ? "PS2ENGINE:CAPTURATEST OK %s; a tela em %s" : (pulou ? "PS2ENGINE:CAPTURATEST SKIP %s (%s)" : "PS2ENGINE:CAPTURATEST FAIL %s; %s"), cm,
                        ppm);
                    cap_teste = 0;
                } else
                    Log("PS2ENGINE:CAPTURA %s %s; a tela em %s", c_ok ? "OK" : "FALHOU", cm, ppm);
            } else if (cap_teste > 0 && quadro > cap_teste + 30) {
                Log("PS2ENGINE:CAPTURATEST FAIL pedida no quadro %d e nenhum quadro foi mandado (ou o doutor recusou a cadeia)", cap_teste);
                cap_teste = 0;
            }
        }
#ifndef PS2_ENTREGA
        if (texto_ok && quadro == 84) Mundo_Texto(&mundo, MUNDO_TEXTO_TESTE, TEXTO_TESTE_X, TEXTO_TESTE_Y, g_TextoTeste, 128, 128, 0);
        if (texto_ok && quadro == 90) TesteTexto(&frame);
        if (quadro == 96) Mundo_Texto(&mundo, MUNDO_TEXTO_TESTE, 0, 0, 0, 0, 0, 0);
        if (quadro == 120 && musica) {
            int notas, vozes, nivel, blocos;
            Musica_Estado(&notas, &vozes, &nivel, &blocos);
            if (g_MusicaFaixasCount > 0 && g_MusicaFaixas[0].ogg) {
                /* a 1ª faixa em áudio (item 42a): o Vorbis tocado */
                Log(MusAudio_Tocadas() > 0 && nivel > 0 ? "PS2ENGINE:MUSICA OK a faixa em audio %s: %d amostras tocadas, pico %d em %d blocos"
                                                        : "PS2ENGINE:MUSICA FAIL a faixa em audio %s: %d amostras tocadas, pico %d em %d blocos",
                    g_MusicaFaixas[0].nome, MusAudio_Tocadas(), nivel, blocos);
            } else if (notas > 0 && nivel > 0)
                Log("PS2ENGINE:MUSICA OK %d eventos, %d zonas de instrumento; %d notas tocadas, ate %d vozes juntas, pico %d em %d blocos",
                    g_MusicaFaixasCount > 0 ? g_MusicaFaixas[0].ev_n : g_MusicaEventosCount, g_MusicaZonasCount, notas, vozes, nivel, blocos); /* os eventos da 1ª faixa (a que toca ao ligar) */
            else Log("PS2ENGINE:MUSICA FAIL %d notas tocadas, pico %d em %d blocos, ate %d vozes (%d zonas)", notas, nivel, blocos, vozes, g_MusicaZonasCount);
        }
        if (quadro == 60 && usb_ok == 1)
            Log("PS2ENGINE:USBTEST OK pilha USB pronta; teclado %s; %d mouse(s) conectado(s)", Usb_TecladoAberto() ? "aberto" : "nao abriu", Usb_Mouses());
        if (quadro == 60 && g_ScriptJogoTamanho > 0 && Script_Rodando())
            Log("PS2ENGINE:LUAJOGO OK scripts/jogo.lua rodou 60 quadros sem erro (%d bytes; o Lua usa %d KB)", g_ScriptJogoTamanho, Script_MemoriaKb());
#ifdef PS2_PORTA_TESTE
        if (quadro == 150) PortaPassaTeste(mundo.caixas, mundo.n_caixas);
#endif
        /* LUAQUADRO (item 48f): o quadro() do Lua em menos de 2 ms (o pior de 270 quadros) e o GC sem crescer: a memória
         * do Lua depois de uma coleta completa no quadro 30 e no 300 */
        if (quadro == 30 && Script_Rodando()) s_lua_gc0 = Script_ColetarBytes();
        if (quadro == 300) {
            int gc1 = Script_Rodando() ? Script_ColetarBytes() : -1;
            if (g_ScriptJogoTamanho <= 0) Log("PS2ENGINE:LUAQUADRO SKIP o projeto nao tem scripts/jogo.lua");
            else if (s_lua_n == 0 || s_lua_gc0 < 0 || gc1 < 0) Log("PS2ENGINE:LUAQUADRO SKIP o script nao rodou do quadro 30 ao 300 (o menu ou um erro)");
            else {
                int pior = (int)(s_lua_pior / TICKS_POR_US), media = (int)(s_lua_soma / (u32)s_lua_n / TICKS_POR_US), cresceu = gc1 - s_lua_gc0;
                int ok = pior < LUA_LIMITE_US && cresceu <= LUA_GC_FOLGA;
                Log(ok ? "PS2ENGINE:LUAQUADRO OK quadro() do Lua: media %d us, pior %d us em %d quadros (limite %d us); memoria depois do GC %d -> %d bytes (%+d, folga %d)"
                       : "PS2ENGINE:LUAQUADRO FAIL quadro() do Lua: media %d us, pior %d us em %d quadros (limite %d us); memoria depois do GC %d -> %d bytes (%+d, folga %d)",
                    media, pior, s_lua_n, LUA_LIMITE_US, s_lua_gc0, gc1, cresceu, LUA_GC_FOLGA);
            }
        }
        /* SPU2CHEIO (item 48f): as vozes juntas depois do SOMTEST: do quadro 240 ao 269 uma voz por quadro (o som de
         * teste dura ~1 s, todas seguem tocando), no 272 confere */
        if (quadro == 240) s_vozes_n = s_som_estado == 3 ? Som_TesteVozesComecar() : -2;
        if (quadro >= 240 && quadro < 270 && s_vozes_n == 0) Som_TesteVozesPasso();
        if (quadro == 272) {
            char vm[480]; /* VZ6: com o tom lido das vozes, a linha passa de 300 */
            if (s_vozes_n == -2) Log("PS2ENGINE:SPU2CHEIO SKIP o SOMTEST nao terminou (sem sons ou sem o audsrv)");
            else if (s_vozes_n < 0) Log("PS2ENGINE:SPU2CHEIO SKIP o projeto nao tem sons no SPU2");
            else {
                int v_ok = Som_TesteVozes(vm, sizeof vm);
                Log(v_ok == 1 ? "PS2ENGINE:SPU2CHEIO OK %s" : "PS2ENGINE:SPU2CHEIO FAIL %s", vm);
            }
        }
        if (quadro % 60 == 0 && quadro <= 600) Log("PS2ENGINE:FRAME %d", quadro);
        /* Streaming assincrono .vchk (IOP->EE) + telemetria + reverb por zonas */
        VchkStream_Passo(0);
        if (ReverbZona_Ativas() > 0) ReverbZona_Atualizar(mundo.jog.x, mundo.jog.y, mundo.jog.z, 1.0f / 60.0f, 0, 0);
        if (quadro % 300 == 0) {
            VchkStats vst;
            VchkStream_Stats(&vst);
            if (vst.ativos > 0 || vst.evicoes_lru > 0 || vst.acertos_cache > 0) {
                Log("PS2ENGINE:VCHKSTATS ativos=%d prontos=%d lendo=%d erros=%d evic=%u hit=%u crc_fail=%u",
                    vst.ativos, vst.prontos, vst.lendo, vst.erros,
                    (unsigned)vst.evicoes_lru, (unsigned)vst.acertos_cache, (unsigned)vst.crc_falhas);
            }
        }
        /* 07/11 (o STACKTEST do PS1): o fundo da pilha usado até aqui (pintada no autoteste da pilha) */
        if (quadro == 600) Log("PS2ENGINE:PILHA usado %d KB de %d KB", Pilha_Usada() / 1024, Pilha_Tamanho() / 1024);
        /* CINEJOGO (item 49h): uma cena de meio segundo no quadro 150 (a câmera 6 m atrás e 3 m acima do jogador, olhando
         * para ele); no 155, a vista do quadro tem de ser a da cena, e o jogador parado; no 190 ela já acabou e o jogo
         * voltou (a câmera do jogo, os botões) */
        if (quadro == 150 && no_jogo && Script_Rodando()) {
            CinMarca cm;
            memset(&cm, 0, sizeof cm);
            Cin_Nova("cinejogo");
            cm.tipo = CIN_CAMERA;
            cm.v[0] = mundo.jog.x;
            cm.v[1] = mundo.jog.y + 3.0f;
            cm.v[2] = mundo.jog.z - 6.0f;
            cm.v[3] = mundo.jog.x;
            cm.v[4] = mundo.jog.y + 1.0f;
            cm.v[5] = mundo.jog.z;
            Cin_Marca(&cm);
            cm.t = 0.5f;
            cm.tipo = CIN_FIM;
            Cin_Marca(&cm);
            s_cine_estado = Cin_Tocar() ? 1 : 0;
            s_cine_jog[0] = mundo.jog.x;
            s_cine_jog[1] = mundo.jog.y;
            s_cine_jog[2] = mundo.jog.z;
        }
        if (quadro == 155 && s_cine_estado == 1) {
            VECTOR cp = { 0, 0, 0, 1 }, cr = { 0, 0, 0, 1 };
            MATRIX esperada;
            int tem = Cin_Camera(cp, cr);
            create_world_view(esperada, cp, cr);
            float dif = 0.0f;
            for (int k = 0; k < 16; k++) dif += fabsf(esperada[k] - mundo.vista[k]);
            float andou = fabsf(mundo.jog.x - s_cine_jog[0]) + fabsf(mundo.jog.z - s_cine_jog[2]);
            if (!tem || dif > 0.01f || andou > 0.01f) {
                Log("PS2ENGINE:CINEJOGO FAIL a vista do quadro nao e a da cena (camera %d, diferenca %.3f) ou o jogador andou %.3f m", tem, (double)dif, (double)andou);
                s_cine_estado = 3;
            }
        }
        if (quadro == 190 && s_cine_estado != 3) {
            if (s_cine_estado == 0) Log("PS2ENGINE:CINEJOGO SKIP o jogo nao estava no mundo com o script no quadro 150");
            else
                Log(s_cine_estado == 2 && !Cin_Tocando() && !Ent_NoRoteiro() ? "PS2ENGINE:CINEJOGO OK a camera da cena no quadro, o jogador parado e o fim avisado (o jogo de volta)"
                                                                         : "PS2ENGINE:CINEJOGO FAIL a cena nao acabou no tempo (estado %d)",
                    s_cine_estado);
            s_cine_estado = 3;
        }
        /* AMBJOGO (item 49j): uma zona de ambiente com o 1º som em volta do jogador, posta do quadro 160 em diante no 1º
         * quadro no mundo sem o fade da troca de sala (a sala nova apagaria a zona); 16 quadros depois, o ambiente tem de
         * ter passado pelo fluxo de verdade (o pico somado pelo mixer da música); depois some */
        if (!s_amb_feito && s_amb_teste < 0 && quadro >= 160) {
            if (g_SonsCount == 0 || quadro >= 230) {
                Log("PS2ENGINE:AMBJOGO SKIP %s", g_SonsCount == 0 ? "o projeto nao tem sons (assets/sons ou a Producao IA)" : "o jogo nao ficou no mundo sem fade entre os quadros 160 e 230");
                s_amb_feito = 1;
            } else if (no_jogo && Sala_Escuro() == 0) {
                const float a0[3] = { mundo.jog.x - 3.0f, mundo.jog.y - 1.0f, mundo.jog.z - 3.0f }, a1[3] = { mundo.jog.x + 3.0f, mundo.jog.y + 3.0f, mundo.jog.z + 3.0f };
                s_amb_teste = Amb_Zona(0, a0, a1, 60, 2.0f, 0);
                s_amb_q0 = quadro;
                Amb_Pico();
                {
                    int nt, vm, nv;
                    Musica_Estado(&nt, &vm, &nv, &s_amb_blocos0);
                }
                if (s_amb_teste < 0) {
                    Log("PS2ENGINE:AMBJOGO SKIP sem vaga de ambiente");
                    s_amb_feito = 1;
                }
            }
        }
        if (s_amb_teste >= 0 && quadro == s_amb_q0 + 16) {
            float pico = Amb_Pico();
            int nt, vm, nv, blocos;
            Musica_Estado(&nt, &vm, &nv, &blocos);
            float ag, aa, an;
            int ab, am;
            Amb_Estado(s_amb_teste, &ag, &aa, &an, &ab, &am);
            Log(pico > 0.0f ? "PS2ENGINE:AMBJOGO OK o som de ambiente no fluxo da musica (pico %.2f na escala de 16 bits, posto no quadro %d; %d blocos do mixer; a zona %s; tocando %d; geral %.2f alvo %.2f ganho %.2f, %d blocos de ADPCM, amostra %d)"
                         : "PS2ENGINE:AMBJOGO FAIL o som de ambiente nao chegou ao fluxo (pico %.2f, posto no quadro %d; %d blocos do mixer; a zona %s; tocando %d; geral %.2f alvo %.2f ganho %.2f, %d blocos de ADPCM, amostra %d)",
                (double)pico, s_amb_q0, blocos - s_amb_blocos0, Amb_Existe(s_amb_teste) ? "existe" : "sumiu", Amb_Tocando(), (double)ag, (double)aa, (double)an, ab, am);
            Amb_Apagar(s_amb_teste);
            s_amb_teste = -1;
            s_amb_feito = 1;
        }
        /* ATORJOGO (item 49f): um NPC com o 1º ator 2,5 m na frente do jogador no quadro 200; no 203, ele tem de ter sido
         * desenhado (pela VU1 inteiro na tela, ou pelo EE); depois some */
        if (quadro == 200) {
            s_ator_teste = -1;
            for (int t = 0; t < g_AtoresIaCount && t < ATORES_MAX && s_ator_teste < 0; t++)
                if (Ator_Valido(t)) {
                    s_ator_teste = Ent_Criar(ENT_NPC, mundo.jog.x, mundo.jog.y, mundo.jog.z + 2.5f, -1);
                    if (s_ator_teste >= 0) {
                        Ent_Ator(s_ator_teste, t);
                        if (Mundo_PaletasAtor(t) >= 2) Ent_Paleta(s_ator_teste, 1);
                    }
                }
            if (s_ator_teste < 0) Log("PS2ENGINE:ATORJOGO SKIP %s", g_AtoresIaCount > 0 ? "sem vaga de entidade" : "o projeto nao tem atores (atores.json)");
        }
        if (quadro == 203 && s_ator_teste >= 0) {
            int avu = 0, aee = 0;
            Mundo_AtoresDesenhados(&avu, &aee);
            const Entidade *en = Ent_Pegar(s_ator_teste);
            int ok = en && en->ator >= 0 && avu + aee >= 1;
            Log(ok ? "PS2ENGINE:ATORJOGO OK o ator %s desenhado no quadro (%d pela VU1 com o skin, %d pelo EE)" : "PS2ENGINE:ATORJOGO FAIL o ator %s nao foi desenhado (%d pela VU1, %d pelo EE)",
                en && en->ator >= 0 ? g_AtoresIa[en->ator].nome : "?", avu, aee);
            /* PALETAJOGO (item 53f): o ator com a paleta 1 foi desenhado com a CLUT da variação */
            if (en && en->ator >= 0 && Mundo_PaletasAtor(en->ator) >= 2)
                Log(ok && Mundo_AtoresComPaleta() >= 1 ? "PS2ENGINE:PALETAJOGO OK o ator %s desenhado com a paleta %d de %d (so a CLUT trocada)"
                                                       : "PS2ENGINE:PALETAJOGO FAIL o ator %s nao foi desenhado com a paleta %d de %d",
                    g_AtoresIa[en->ator].nome, en->paleta, Mundo_PaletasAtor(en->ator));
            else Log("PS2ENGINE:PALETAJOGO SKIP o ator de teste nao tem paletas por faixa (o editor de personagem, item 53f)");
            Ent_Apagar(s_ator_teste);
            s_ator_teste = -1;
        }
        if (quadro == 330) {
            MallocContaNovos(quadro);
            MallocContaDepois();
            Log("PS2ENGINE:MALLOCQUADRO MEDIDO %d chamadas em %d quadros do laco (%d lugares); depois do quadro 2 (sem a montagem da sala): %d",
                MallocConta_Total(), quadro, MallocConta_Lugares(0, 0, 0), MallocConta_Total() - s_malloc_base);
            Resumo(&mundo, !s_log_host);
        }
#endif /* PS2_ENTREGA */
#ifdef PS2_DESENHO_PS2GL
        Gl_Trocar();
#endif
    }
    return 0;
}
