/*
 * P08 (21/11/2026): os autotestes do PS1 (os PS1ENGINE:...TEST que os gates leem) e as funções que só eles usam,
 * tirados do main.c sem mudar nenhuma linha (a ordem e os #if de cada trecho são os do main.c de antes).
 *
 * Não compile este arquivo sozinho: o main.c o inclui no fim, para os autotestes continuarem vendo as variáveis e as
 * funções static do jogo (o mesmo arquivo compilado, o mesmo código gerado). Os protótipos dos que o laço chama estão
 * em main_autotestes.h. Ele não entra no ENGINE_C dos Makefiles.
 */
#ifndef MAIN_C_INCLUI_AUTOTESTES
#error "main_autotestes.c é incluído pelo main.c (no fim); não o compile sozinho nem o ponha no ENGINE_C"
#endif

/* Inicialização Unificada de Hardware e Subsistemas de Silício */
/*
 * Autoteste de leitura de CD (tarefa T9.1): procura \SYSTEM.CNF;1 no disco, lê o primeiro setor
 * com CdControl(Setloc) + CdRead + CdReadSync e confere se começa com "BOOT". Imprime o resultado
 * no TTY (PS1ENGINE:CDTEST OK|FAIL), lido pela esteira (tools/verify/verify.py emulator).
 */
static uint32_t s_cdtest_buf[512] __attribute__((aligned(4)));

static void Ps1_CdSelfTest(void) {
    CdlFILE file;
    if (!CdSearchFile(&file, "\\SYSTEM.CNF;1")) {
        printf("PS1ENGINE:CDTEST FAIL search\n");
        return;
    }
    CdControl(CdlSetloc, (const uint8_t *)&file.pos, NULL);
    CdRead(1, s_cdtest_buf, CdlModeSpeed);
    int r = CdReadSync(0, NULL);
    const uint8_t *b = (const uint8_t *)s_cdtest_buf;
    if (r >= 0 && b[0] == 'B' && b[1] == 'O' && b[2] == 'O' && b[3] == 'T') {
        printf("PS1ENGINE:CDTEST OK lba=%d size=%d\n", CdPosToInt(&file.pos), (int)file.size);
    } else {
        printf("PS1ENGINE:CDTEST FAIL read r=%d bytes=%02x%02x%02x%02x\n", r, b[0], b[1], b[2], b[3]);
    }
}

/*
 * CDINDEXTEST (DT-418, 23/10): o índice do disco (CDINDEX.BIN) foi lido no começo e dá a mesma posição e o mesmo
 * tamanho que o CdSearchFile para o SYSTEM.CNF e para o modelo de cada sala; e o tempo das duas formas de achar o modelo
 * da última sala (em linhas de varredura: o índice não lê o disco).
 */
static void Ps1_CdIndexSelfTest(void) {
    uint32_t n = CdIndex_Count();
    if (n == 0) {
        printf("PS1ENGINE:CDINDEXTEST FAIL o disco nao tem o CDINDEX.BIN (ou nao deu para ler)\n");
        return;
    }
    uint32_t certos = 0, conferidos = 0;
    const char *ultimo = NULL;
    for (uint32_t i = 0; i <= g_WorldRoomCount; i++) {
        const char *p = i == 0 ? "\\SYSTEM.CNF;1" : g_WorldRooms[i - 1].tmd_asset_name;
        if (!p || !p[0]) continue;
        CdlFILE f;
        uint32_t lba = 0, size = 0;
        if (!CdSearchFile(&f, p)) continue;
        conferidos++;
        if (CdIndex_Find(p, &lba, &size) && (int)lba == CdPosToInt(&f.pos) && (int)size == f.size) certos++;
        if (i > 0) ultimo = p;
    }
    uint32_t t_nome = 0, t_indice = 0;
    if (ultimo) {
        CdlFILE f;
        uint32_t lba, size;
        CdIndex_Clear();
        CdIndex_Load(); /* o CdSearchFile de cima deixou o diretório no cache: o tempo de busca é o de um diretório */
        uint16_t h0 = Profiler_Mark();
        CdSearchFile(&f, ultimo);
        t_nome = Profiler_GetRasterScanlines(h0);
        uint16_t h1 = Profiler_Mark();
        CdIndex_Find(ultimo, &lba, &size);
        t_indice = Profiler_GetRasterScanlines(h1);
    }
    bool ok = conferidos > 0 && certos == conferidos;
    printf(ok ? "PS1ENGINE:CDINDEXTEST OK %u arquivos no indice, %u de %u conferidos com o CdSearchFile; achar a sala: %u linhas pelo nome, %u pelo indice\n"
              : "PS1ENGINE:CDINDEXTEST FAIL %u arquivos no indice, %u de %u conferidos com o CdSearchFile; achar a sala: %u linhas pelo nome, %u pelo indice\n",
           (unsigned)n, (unsigned)certos, (unsigned)conferidos, (unsigned)t_nome, (unsigned)t_indice);
}

/*
 * Autoteste da Sound RAM (DT-45): grava 256 bytes conhecidos na SPU por DMA, lê de volta e compara.
 * Antes, o ps1_libspu.c substituía SpuInit/SpuWrite do SDK por versões que copiavam as amostras para um
 * vetor na RAM principal: nenhum som chegava ao chip. Roda antes de carregar sons (endereço 0x1000).
 */
static uint32_t s_spu_test_out[64] __attribute__((aligned(4)));
static uint32_t s_spu_test_in[64] __attribute__((aligned(4)));

static void Ps1_SpuSelfTest(void) {
    for (int i = 0; i < 64; i++) {
        s_spu_test_out[i] = 0x9E3779B9u * (uint32_t)(i + 1);
        s_spu_test_in[i] = 0;
    }
    SpuSetTransferStartAddr(0x1000);
    SpuWrite(s_spu_test_out, sizeof(s_spu_test_out));
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
    SpuSetTransferStartAddr(0x1000);
    SpuRead(s_spu_test_in, sizeof(s_spu_test_in));
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
    int bad = 0;
    for (int i = 0; i < 64; i++) {
        if (s_spu_test_in[i] != s_spu_test_out[i]) bad++;
    }
    if (bad == 0) {
        printf("PS1ENGINE:SPUTEST OK bytes=%d\n", (int)sizeof(s_spu_test_out));
    } else {
        printf("PS1ENGINE:SPUTEST FAIL diferentes=%d primeiro=%08x\n", bad, (unsigned)s_spu_test_in[0]);
    }
}

/*
 * Autoteste do reverb (DT-14): suja o topo da Sound RAM, liga o modo Hall e confere, lendo do hardware,
 * os 32 registradores do preset, o endereço da área (1F801DA2h) e se a área foi zerada antes de ligar.
 * Desliga no fim (a sala inicial liga o modo dela depois).
 */
static void Ps1_ReverbSelfTest(void) {
    const uint32_t start = SPU_GetReverbWorkAreaStart(SPU_REVERB_HALL);
    for (int i = 0; i < 64; i++) s_spu_test_out[i] = 0xDEADBEEFu ^ (uint32_t)i;
    SpuSetTransferStartAddr(start);
    SpuWrite(s_spu_test_out, sizeof(s_spu_test_out));
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);

    bool set = SPU_SetReverb(SPU_REVERB_HALL, 0x3FFF);
    const uint16_t *preset = SPU_GetReverbPreset(SPU_REVERB_HALL);
    int bad_regs = 0;
    for (int i = 0; i < 32; i++) {
        if (_MMIO16(IOBASE | (0x1dc0 + 2 * i)) != preset[i]) bad_regs++;
    }
    uint16_t addr_reg = SPU_REVERB_ADDR;

    for (int i = 0; i < 64; i++) s_spu_test_in[i] = 0xFFFFFFFFu;
    SpuSetTransferStartAddr(start);
    SpuRead(s_spu_test_in, sizeof(s_spu_test_in));
    SpuIsTransferCompleted(SPU_TRANSFER_WAIT);
    int dirty = 0;
    for (int i = 0; i < 64; i++) {
        if (s_spu_test_in[i] != 0) dirty++;
    }
    bool on = (SPU_CTRL & 0x0080) != 0;
    SPU_SetReverb(SPU_REVERB_OFF, 0);

    if (set && on && bad_regs == 0 && addr_reg == (uint16_t)(start / 8) && dirty == 0) {
        printf("PS1ENGINE:REVERBTEST OK mode=5 start=0x%05x\n", (unsigned)start);
    } else {
        printf("PS1ENGINE:REVERBTEST FAIL set=%d on=%d regs=%d addr=%04x/%04x sujos=%d\n",
               (int)set, (int)on, bad_regs, (unsigned)addr_reg, (unsigned)(start / 8), dirty);
    }
}

/*
 * Autoteste dos efeitos sonoros (DT-58/DT-59): o som da porta foi carregado do CD (SFXLOAD); toca em velocidade
 * natural e confere no registrador de pitch da voz (1F801C04h + 16*voz) que a taxa do VAG (22050 Hz) virou 2048.
 */
static void Ps1_SfxSelfTest(void) {
    int voice = SPU_PlaySound(SOUND_ID_DOOR_OPEN, 0, 0, SPU_DEFAULT_PITCH); /* volume 0: teste silencioso */
    if (voice < 0) {
        printf("PS1ENGINE:SFXTEST FAIL som não carregado\n");
        return;
    }
    uint16_t pitch = SPU_CH_FREQ(voice);
    uint16_t expected = SPU_PitchFromRate(g_SpuSoundTable[SOUND_ID_DOOR_OPEN].sample_rate, SPU_DEFAULT_PITCH);
    SPU_StopSound(voice);
    if (pitch == expected && expected == 2048) {
        printf("PS1ENGINE:SFXTEST OK voz=%d pitch=%u\n", voice, (unsigned)pitch);
    } else {
        printf("PS1ENGINE:SFXTEST FAIL pitch=%u esperado=%u\n", (unsigned)pitch, (unsigned)expected);
    }
}

/*
 * Autoteste do teto do banco (H1): o banco cabe no teto que o build calculou pelo eco das salas, a área de sala começa
 * depois dele, o eco de cada sala começa acima da área de sala (o eco limpa a área dele ao ligar: não pode apagar
 * som) e um modo de eco maior do que cabe é recusado pela SPU_SetReverb.
 */
static void Ps1_SoundRoofSelfTest(void) {
    uint32_t fim = SoundBank_End(), zona = SPU_GetRoomZoneStart(), eco_min = SPU_RAM_TOTAL_SIZE;
    int ruins = 0, primeira = -1;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        uint32_t s = SPU_GetReverbWorkAreaStart((SpuReverbType)g_WorldRooms[i].reverb_mode);
        if (s < eco_min) eco_min = s;
        if (s < zona) {
            ruins++;
            if (primeira < 0) primeira = (int)g_WorldRooms[i].id;
        }
    }
    int recusa = 1; /* o maior modo que não cabe tem de ser recusado (e nada muda) */
    for (int m = 1; m < SPU_REVERB_MODE_COUNT; m++) {
        if (SPU_GetReverbWorkAreaStart((SpuReverbType)m) >= zona) continue;
        recusa = SPU_SetReverb((SpuReverbType)m, 0x3FFF) ? 0 : 1;
        break;
    }
    SPU_SetReverb(SPU_REVERB_OFF, 0);
    if (fim <= g_SoundBankSpuEnd && zona >= fim && ruins == 0 && recusa) {
        printf("PS1ENGINE:SOUNDROOFTEST OK fim=0x%05x teto=0x%05x zona=0x%05x eco_min=0x%05x salas=%u\n", (unsigned)fim,
               (unsigned)g_SoundBankSpuEnd, (unsigned)zona, (unsigned)eco_min, (unsigned)g_WorldRoomCount);
    } else {
        printf("PS1ENGINE:SOUNDROOFTEST FAIL fim=0x%05x teto=0x%05x zona=0x%05x salas_com_eco_sobre_os_sons=%d (sala %d) recusa=%d\n",
               (unsigned)fim, (unsigned)g_SoundBankSpuEnd, (unsigned)zona, ruins, primeira, recusa);
    }
}

/*
 * Autoteste dos sons do jogo (banco da biblioteca local): todos os VAG do banco foram carregados e conferidos na
 * Sound RAM (SoundBank_Init); toca todos ao mesmo tempo em volume 0, confere o pitch pela taxa de cada um e o
 * registrador ENDX (SPU_CHAN_STATUS, psx-spx: marca quando a voz chega ao fim da amostra e é zerado ao ligar a voz):
 * logo depois de ligar está zerado; depois da duração do som mais longo, todas marcaram o fim. Prova que cada som
 * tocou inteiro no hardware, do endereço certo, e parou (flag de fim do VAG).
 */
static void Ps1_SoundSelfTest(void) {
    if (g_SoundBankCount == 0) {
        printf("PS1ENGINE:SOUNDTEST SKIP banco vazio (sem sons convertidos neste projeto)\n");
        return;
    }
    uint32_t loaded = SoundBank_Loaded();
    int voices[16];
    uint32_t n = g_SoundBankCount, longest = 0, played = 0, endx_start = 0;
    bool pitch_ok = true;
    /* em lotes de 16 (a SPU tem 24 vozes); o tom pode variar de propósito (passos): confere a faixa permitida */
    for (uint32_t first = 0; first < n; first += 16u) {
        uint32_t count = n - first < 16u ? n - first : 16u, mask = 0, batch_longest = 0, curtos = 0;
        for (uint32_t k = 0; k < count; k++) {
            uint32_t i = first + k;
            voices[k] = Sound_PlayInGroup(g_SoundBank[i].id, SPU_GROUP_ANY, 0); /* o banco inteiro, em qualquer voz */
            if (voices[k] < 0) continue;
            mask |= 1u << voices[k];
            uint32_t rate = g_SoundBank[i].rate, var = g_SoundBank[i].variation;
            uint32_t lo = SPU_PitchFromRate(rate - rate * var / 1731u - 1u, SPU_DEFAULT_PITCH);
            uint32_t hi = SPU_PitchFromRate(rate + rate * var / 1731u + 1u, SPU_DEFAULT_PITCH);
            uint32_t got = SPU_CH_FREQ(voices[k]);
            if (got < lo || got > hi) pitch_ok = false;
            uint32_t d = SoundBank_DurationVblanks((int)i, 60) * (var ? 2u : 1u); /* tom mais grave dura mais */
            /* 29/10: o banco de fonemas (FONEMA, Bloco 3) não é um som só: a voz toca o 1º pedaço (o "A", 84 amostras em
             * laço, 7,6 ms), que chega ao fim do laço já no primeiro quadro; fica fora da conferência do início (o fim continua
             * conferido) */
            if (strcmp(g_SoundBank[i].id, "FONEMA") == 0) curtos |= 1u << voices[k];
            if (d > batch_longest) batch_longest = d;
        }
        VSync(0);
        endx_start |= ((uint32_t)SPU_CHAN_STATUS1 | ((uint32_t)SPU_CHAN_STATUS2 << 16)) & mask & ~curtos;
        for (uint32_t f = 0; f < batch_longest + 10u; f++) VSync(0);
        uint32_t endx_end = ((uint32_t)SPU_CHAN_STATUS1 | ((uint32_t)SPU_CHAN_STATUS2 << 16)) & mask;
        for (uint32_t k = 0; k < count; k++) {
            if (voices[k] < 0) continue;
            if (endx_end & (1u << voices[k])) played++;
            SPU_StopSound(voices[k]);
        }
        if (batch_longest > longest) longest = batch_longest;
    }
    bool ok = loaded == g_SoundBankCount && played == n && endx_start == 0 && pitch_ok;
    printf(ok ? "PS1ENGINE:SOUNDTEST OK sons=%u carregados=%u tocaram ate o fim=%u em %u quadros\n"
              : "PS1ENGINE:SOUNDTEST FAIL sons=%u carregados=%u tocaram=%u quadros=%u endx_inicio=%x pitch=%d\n",
           (unsigned)g_SoundBankCount, (unsigned)loaded, (unsigned)played, (unsigned)longest, (unsigned)endx_start, (int)pitch_ok);
}

/*
 * SPUROUBOTEST (P33, 13/11/2026): o grupo do jogador (6 vozes) cheio e mais um som no mesmo quadro: a voz roubada recebe o
 * KEY_OFF e o som novo espera (nada de KEY_ON no mesmo quadro, o que estalava); no quadro seguinte ele liga. Em volume 0.
 * A medida do estalo no áudio gravado (o WAV do DuckStation) não entra no gate: aqui se prova a ordem do KEY_OFF e do KEY_ON.
 */
static void Ps1_SpuRouboSelfTest(void) {
    if (g_SoundBankCount == 0) {
        printf("PS1ENGINE:SPUROUBOTEST SKIP banco vazio (sem sons convertidos neste projeto)\n");
        return;
    }
    SPU_StopAllSounds();
    VSync(0);
    const char *id = g_SoundBank[0].id;
    int cheias = 0;
    for (int k = 0; k < 6; k++) cheias += Sound_PlayInGroup(id, SPU_GROUP_JOGADOR, 0) >= 0;
    uint32_t antes = SPU_AdiadosTotal();
    int v = Sound_PlayInGroup(id, SPU_GROUP_JOGADOR, 0); /* o grupo está cheio: rouba */
    int esperando = SPU_AdiadosPendentes();
    SPU_ComecarAdiados(); /* no mesmo quadro: ainda não */
    int mesmo_quadro = SPU_AdiadosPendentes();
    VSync(0);
    SPU_ComecarAdiados(); /* no quadro seguinte: liga */
    int depois = SPU_AdiadosPendentes();
    uint32_t roubos = SPU_AdiadosTotal() - antes;
    SPU_StopAllSounds();
    bool ok = cheias == 6 && v >= 2 && v <= 7 && roubos == 1u && esperando == 1 && mesmo_quadro == 1 && depois == 0;
    printf(ok ? "PS1ENGINE:SPUROUBOTEST OK grupo cheio (6): a voz %d roubada sai pelo release e o som novo liga no quadro seguinte\n"
              : "PS1ENGINE:SPUROUBOTEST FAIL cheias=%d voz=%d roubos=%u esperando=%d mesmo_quadro=%d depois=%d\n",
           ok ? v : cheias, v, (unsigned)roubos, esperando, mesmo_quadro, depois);
}

/*
 * PITCHVARTEST (G4, 11/11/2026): o passo tocado 50 vezes (em volume 0) muda de tom a cada vez: o registrador de pitch da
 * voz (1F801C04h + 16*voz, SPU_CH_FREQ) lido em cada uma fica dentro da faixa da variação do som, nunca igual ao anterior,
 * e passa por pelo menos 10 tons diferentes. Sem variação no som (o sounds.json do jogo desligou), SKIP.
 */
static void Ps1_PitchVariationSelfTest(void) {
    int i = SoundBank_Find("PASSO");
    if (i < 0 || g_SoundBank[i].variation == 0) {
        printf("PS1ENGINE:PITCHVARTEST SKIP o passo nao esta no banco ou nao varia o tom\n");
        return;
    }
    uint32_t rate = g_SoundBank[i].rate, var = g_SoundBank[i].variation;
    uint32_t lo = SPU_PitchFromRate(rate - rate * var / 1731u - 1u, SPU_DEFAULT_PITCH);
    uint32_t hi = SPU_PitchFromRate(rate + rate * var / 1731u + 1u, SPU_DEFAULT_PITCH);
    uint32_t ant = 0, repetidos = 0, fora = 0, distintos = 0, min = 0xFFFFu, max = 0;
    static uint16_t vistos[50];
    for (int k = 0; k < 50; k++) {
        int v = Sound_PlayInGroup("PASSO", SPU_GROUP_ANY, 0);
        if (v < 0) {
            fora++;
            continue;
        }
        uint32_t f = SPU_CH_FREQ(v);
        SPU_StopSound(v);
        if (f < lo || f > hi) fora++;
        if (k > 0 && f == ant) repetidos++;
        ant = f;
        if (f < min) min = f;
        if (f > max) max = f;
        int novo = 1;
        for (uint32_t j = 0; j < distintos; j++) novo &= vistos[j] != f;
        if (novo) vistos[distintos++] = (uint16_t)f;
    }
    bool ok = fora == 0 && repetidos == 0 && distintos >= 10;
    printf(ok ? "PS1ENGINE:PITCHVARTEST OK 50 passos: %u tons diferentes, pitch %u..%u (faixa %u..%u), nenhum igual ao anterior\n"
              : "PS1ENGINE:PITCHVARTEST FAIL 50 passos: %u tons diferentes, pitch %u..%u (faixa %u..%u), repetidos=%u fora=%u\n",
           (unsigned)distintos, (unsigned)min, (unsigned)max, (unsigned)lo, (unsigned)hi, (unsigned)repetidos, (unsigned)fora);
}

/*
 * DOORSOUNDTEST (H2, 11/11/2026): o som da sala ao lado. Quem ouve na origem olhando para +z; a porta a 4 m à frente e o
 * som 2 m além dela. Aberta: o volume da voz (lido no registrador da SPU) é o de um som a 6 m em linha reta, e o endereço
 * é o do som. Fechada: 1/4 do volume (-12 dB) e, se o som tem a cópia abafada, o endereço dela. A 30 m de caminho, nem toca.
 */
static void Ps1_DoorSoundSelfTest(void) {
    int i = SoundBank_Find("IDANO");
    if (i < 0) {
        printf("PS1ENGINE:DOORSOUNDTEST SKIP sem o som IDANO no banco\n");
        return;
    }
    SPU_StopAllSounds();
    Sound_SetListener(0, 0, 0, 4096);
    /* a porta a 2 m e o som logo atrás: o volume cheio (até 2 m não cai) */
    int c = Sound_PlayThroughDoor("IDANO", 0, 2 * 1024, 0, 0);
    uint16_t el = c >= 0 ? SPU_CH_VOL_L(c) : 0;
    SPU_StopAllSounds();
    /* a porta a 4 m e o som 9 m além: 13 m de caminho, a metade (de 2 a 24 m cai em linha reta) */
    int a = Sound_PlayThroughDoor("IDANO", 0, 4 * 1024, 9 * 1024, 0);
    uint16_t al = a >= 0 ? SPU_CH_VOL_L(a) : 0, ar = a >= 0 ? SPU_CH_VOL_R(a) : 0, aa = a >= 0 ? SPU_CH_ADDR(a) : 0;
    SPU_StopAllSounds();
    int f = Sound_PlayThroughDoor("IDANO", 0, 4 * 1024, 9 * 1024, 1);
    uint16_t fl = f >= 0 ? SPU_CH_VOL_L(f) : 0, fr = f >= 0 ? SPU_CH_VOL_R(f) : 0, fa = f >= 0 ? SPU_CH_ADDR(f) : 0;
    SPU_StopAllSounds();
    int longe = Sound_PlayThroughDoor("IDANO", 0, 10 * 1024, 20 * 1024, 0);
    SPU_StopAllSounds();
    int m = SoundBank_Muffled(i);
    uint16_t addr_som = (uint16_t)(SoundBank_Address(i) >> 3), addr_abaf = (uint16_t)(m >= 0 ? SoundBank_Address(m) >> 3 : SoundBank_Address(i) >> 3);
    int dl = (int)al * 2 - (int)el, dq = (int)fl * 4 - (int)al;
    bool ok = c >= 0 && el > 0 && a >= 0 && f >= 0 && longe < 0 && al == ar && dl >= -8 && dl <= 8 && fl == fr && dq >= -4 && dq <= 4 &&
              aa == addr_som && fa == addr_abaf;
    printf(ok ? "PS1ENGINE:DOORSOUNDTEST OK porta a 4 m e o som 9 m alem: aberta volume %u (a metade do cheio, %u), fechada %u (1/4)%s; com 30 m nao toca\n"
              : "PS1ENGINE:DOORSOUNDTEST FAIL aberta %u/%u (esperado %u) end %u (som %u), fechada %u/%u end %u (abafado %u), longe=%d\n",
           (unsigned)al, (unsigned)(ok ? el : ar), (unsigned)(ok ? fl : el), ok ? (m >= 0 ? " com a copia abafada" : " (sem copia abafada no banco)") : "",
           (unsigned)aa, (unsigned)addr_som, (unsigned)fl, (unsigned)fr, (unsigned)fa, (unsigned)addr_abaf, longe);
}

/*
 * PTITEST (H3, 11/11/2026): o índice de tensão com estados conhecidos (os pesos padrão 25/30/30/15, cheio em 300 s):
 * calmo (claro, vida cheia, ninguém, na sala segura) = 0; tudo no máximo = 100; escuro, metade da vida, 1 alerta e 150 s
 * longe = (25 x 100 + 30 x 50 + 30 x 33 + 15 x 50) / 100 = 57; sem pesos = 0. A inclinação: nada até 70, 46 em 71, 80 em
 * 100; e a matriz da câmera com a inclinação de 80 é a de antes girada (as linhas 0 e 1 por cos e sen de 80).
 */
static void Ps1_PtiSelfTest(void) {
    static const uint8_t pesos[4] = { 25, 30, 30, 15 }, zero[4] = { 0, 0, 0, 0 };
    uint32_t calmo = Pti_Index(pesos, 300, 0, 100, 0, 0), maximo = Pti_Index(pesos, 300, 100, 0, 5, 600000u);
    uint32_t meio = Pti_Index(pesos, 300, 100, 50, 1, 150000u), nada = Pti_Index(zero, 300, 100, 0, 3, 600000u);
    int32_t t70 = Pti_Tilt(70), t71 = Pti_Tilt(71), t100 = Pti_Tilt(100);
    RoomRender_SetTilt(0);
    MATRIX antes = *RoomRender_View();
    RoomRender_SetTilt(80);
    MATRIX depois = *RoomRender_View();
    RoomRender_SetTilt(0);
    int32_t c = icos(80), s = isin(80), erros = 0;
    for (int j = 0; j < 3; j++) {
        if (depois.m[0][j] != (int16_t)((c * antes.m[0][j] - s * antes.m[1][j]) >> 12)) erros++;
        if (depois.m[1][j] != (int16_t)((s * antes.m[0][j] + c * antes.m[1][j]) >> 12)) erros++;
        if (depois.m[2][j] != antes.m[2][j]) erros++;
    }
    bool volta = RoomRender_View()->m[0][0] == antes.m[0][0];
    bool ok = calmo == 0 && maximo == 100 && meio == 57 && nada == 0 && t70 == 0 && t71 == 46 && t100 == 80 && erros == 0 && volta;
    printf(ok ? "PS1ENGINE:PTITEST OK calmo %u, maximo %u, meio %u, sem pesos %u; inclinacao 0/46/80 em 70/71/100 e a vista girada certa\n"
              : "PS1ENGINE:PTITEST FAIL calmo %u, maximo %u, meio %u (57), sem pesos %u; inclinacao %d/%d/%d; erros na matriz %d, volta %d\n",
           (unsigned)calmo, (unsigned)maximo, (unsigned)meio, (unsigned)nada, (int)t70, (int)t71, (int)t100, (int)erros, (int)volta);
}

/*
 * SPUGROUPTEST: grupos de vozes, prioridade pela distância e pan, no hardware.
 *  1. 10 sons de inimigo perto ao mesmo tempo: só 8 tocam, todos nas vozes do grupo (8..15); nenhuma outra voz liga;
 *  2. o menu continua com voz (grupo interface, vozes 0..1) com os inimigos ocupando tudo;
 *  3. um inimigo a 20 m não rouba a voz dos que estão perto (prioridade = volume com a distância); a 30 m nem toca;
 *  4. pan: um som 6 m à direita do ouvinte sai mais forte no canal direito (registradores de volume da voz), e à
 *     esquerda o contrário; a 13 m o volume é a metade (de 2 m a 24 m cai em linha reta);
 *  5. a voz volta a ficar livre quando o som acaba (ENDX da SPU): o grupo do menu esvazia sozinho.
 */
static void Ps1_SpuGroupSelfTest(void) {
    if (g_SoundBankCount == 0 || SoundBank_Find("IDANO") < 0 || SoundBank_Find("MENUMV") < 0) {
        printf("PS1ENGINE:SPUGROUPTEST SKIP sem os sons IDANO e MENUMV no banco\n");
        return;
    }
    SPU_StopAllSounds();
    Sound_SetListener(0, 0, 0, 4096); /* na origem, olhando para +Z */
    /* 1 */
    bool all_in = true;
    for (int k = 0; k < 10; k++) {
        int v = Sound_PlayAt("IDANO", 0, 1024);
        if (v < 8 || v > 15) all_in = false;
    }
    int in_group = 0, outside = 0;
    for (int v = 0; v < SPU_MAX_VOICES; v++) {
        if (!SPU_GetVoiceState(v)->active) continue;
        if (v >= 8 && v < 16) in_group++;
        else outside++;
    }
    bool t1 = all_in && in_group == 8 && outside == 0;
    /* 2 */
    int menu = Sound_Play("MENUMV");
    bool t2 = menu == 0 || menu == 1;
    /* 3 */
    bool t3 = Sound_PlayAt("IDANO", 0, 20 * 1024) < 0 && Sound_PlayAt("IDANO", 0, 30 * 1024) < 0;
    /* 4 */
    SPU_StopAllSounds();
    int right = Sound_PlayAt("IDANO", 6 * 1024, 0);
    uint16_t rl = right >= 0 ? SPU_CH_VOL_L(right) : 0, rr = right >= 0 ? SPU_CH_VOL_R(right) : 0;
    int left = Sound_PlayAt("IDANO", -6 * 1024, 0);
    uint16_t ll = left >= 0 ? SPU_CH_VOL_L(left) : 0, lr = left >= 0 ? SPU_CH_VOL_R(left) : 0;
    uint16_t hl, hr;
    Sound_SpatialGains(0, 13 * 1024, 4000, &hl, &hr);
    bool t4 = right >= 0 && left >= 0 && rr > rl && rl > 0 && ll > lr && lr > 0 && hl == hr && hl >= 1990 && hl <= 2010;
    /* 5 */
    SPU_StopAllSounds();
    Sound_Play("MENUMV");
    Sound_Play("MENUMV");
    uint32_t busy = SPU_GroupActive(SPU_GROUP_INTERFACE);
    uint32_t wait = SoundBank_DurationVblanks(SoundBank_Find("MENUMV"), 60) * 2u + 20u;
    for (uint32_t f = 0; f < wait; f++) VSync(0);
    uint32_t after = SPU_GroupActive(SPU_GROUP_INTERFACE);
    bool t5 = busy == 2 && after == 0;
    SPU_StopAllSounds();
    bool ok = t1 && t2 && t3 && t4 && t5;
    printf(ok ? "PS1ENGINE:SPUGROUPTEST OK inimigos %d/8 no grupo, menu na voz %d, pan dir L%u R%u esq L%u R%u, 13 m = %u, livres apos o fim\n"
              : "PS1ENGINE:SPUGROUPTEST FAIL grupo=%d menu=%d pan dir L%u R%u esq L%u R%u 13m=%u t1=%d t2=%d t3=%d t4=%d t5=%d (ocupadas %u->%u)\n",
           in_group, menu, (unsigned)rl, (unsigned)rr, (unsigned)ll, (unsigned)lr, (unsigned)hl,
           (int)t1, (int)t2, (int)t3, (int)t4, (int)t5, (unsigned)busy, (unsigned)after);
}

/*
 * OCLUSAOTEST (item 52b): numa sala de teste com uma parede de 4 x 3 m a 4 m do ouvinte (na origem, olhando para +Z):
 *  1. o som a 8 m atrás da parede sai com 40% do volume do mesmo som a 8 m à vista (do outro lado, sem parede);
 *  2. o limite de SOUND_RAYS_PER_FRAME raios por quadro: no mesmo quadro, o 5º e o 6º som ficam sem raio;
 *  3. o custo: 200 raios contra a sala do jogo com mais caixas, em linhas de varredura (Timer 1);
 *  4. com o banco de sons: o mesmo som tocado atrás da parede e à vista, os registradores de volume da voz (1F801C00h).
 */
static void Ps1_OcclusionSelfTest(void) {
    static const RoomCollider wall = { -2048, 4096 - 102, 2048, 4096 + 102, -3072, 0, 0, 0 };
    static RoomDefinition test_room;
    test_room.collider_count = 1;
    test_room.colliders = &wall;
    s_occ_room = &test_room;
    int32_t ear = s_sound_ear_y;
    s_sound_ear_y = -1331;
    Sound_SetListener(0, 0, 0, 4096);
    uint32_t r0, b0, k0;
    Sound_RayStats(&r0, &b0, &k0);
    uint16_t bl, br, vl, vr;
    int behind = Sound_PlaceGains(0, 8 * 1024, 4000, &bl, &br);
    int seen = Sound_PlaceGains(0, -8 * 1024, 4000, &vl, &vr);
    uint16_t expect = (uint16_t)((uint32_t)vl * SOUND_OCCLUDED_Q12 >> 12);
    bool t1 = behind == 1 && seen == 0 && vl > 0 && vl == vr && bl == br && bl == expect && bl < vl;
    /* 2: já foram 2 raios neste quadro; mais 4 sons: 2 com raio e 2 sem */
    uint16_t xl, xr;
    for (int k = 0; k < 4; k++) Sound_PlaceGains(0, 8 * 1024, 4000, &xl, &xr);
    uint32_t r1, b1, k1;
    Sound_RayStats(&r1, &b1, &k1);
    bool t2 = r1 - r0 == SOUND_RAYS_PER_FRAME && k1 - k0 == 2 && b1 - b0 == 3 && xl == vl; /* o último, sem raio, sai cheio */
    /* 3: o custo pela sala do jogo com mais caixas */
    const RoomDefinition *big = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        if (!big || g_WorldRooms[i].collider_count > big->collider_count) big = &g_WorldRooms[i];
    }
    uint32_t boxes = big ? big->collider_count : 0u;
    if (big) s_occ_room = big;
    int32_t bx = boxes ? (big->colliders[0].x0 + big->colliders[0].x1) / 2 : 0, bz = boxes ? (big->colliders[0].z0 + big->colliders[0].z1) / 2 : 0;
    uint16_t mark = Profiler_Mark();
    volatile int sink = 0;
    for (int k = 0; k < 200; k++) sink += SoundOccluder(bx, bz, bx + (k & 15) * 512 - 4096, bz + 4096);
    uint16_t lines = Profiler_GetRasterScanlines(mark);
    (void)sink;
    s_occ_room = &test_room;
    /* 4: no hardware, com um som do banco */
    char hw[96] = "sem banco de sons: so a conta";
    bool t4 = true;
    if (SoundBank_Loaded() > 0) {
        const char *id = NULL;
        for (uint32_t i = 0; i < g_SoundBankCount && !id; i++) {
            if (SoundBank_Find(g_SoundBank[i].id) >= 0) id = g_SoundBank[i].id;
        }
        SPU_StopAllSounds();
        Sound_SetListener(0, 0, 0, 4096);
        int va = Sound_PlayAt(id, 0, 8 * 1024), vb = Sound_PlayAt(id, 0, -8 * 1024);
        uint16_t ha = va >= 0 ? SPU_CH_VOL_L(va) : 0, hb = vb >= 0 ? SPU_CH_VOL_L(vb) : 0;
        SPU_StopAllSounds();
        t4 = va >= 0 && vb >= 0 && hb > 0 && ha < hb;
        snprintf(hw, sizeof(hw), "%s na voz: atras da parede %u, a vista %u", id, (unsigned)ha, (unsigned)hb);
    }
    s_occ_room = NULL;
    s_sound_ear_y = ear;
    bool ok = t1 && t2 && t4;
    if (ok)
        printf("PS1ENGINE:OCLUSAOTEST OK atras da parede %u e a vista %u (40%%); %d raios por quadro (o 5o e o 6o sem raio); 200 raios em %u linhas na sala de %u caixas; %s\n",
               (unsigned)bl, (unsigned)vl, SOUND_RAYS_PER_FRAME, (unsigned)lines, (unsigned)boxes, hw);
    else
        printf("PS1ENGINE:OCLUSAOTEST FAIL atras %u (%d) vista %u (%d) esperado %u; raios %u sem %u abafados %u; %u linhas %u caixas; %s\n",
               (unsigned)bl, behind, (unsigned)vl, seen, (unsigned)expect, (unsigned)(r1 - r0), (unsigned)(k1 - k0), (unsigned)(b1 - b0),
               (unsigned)lines, (unsigned)boxes, hw);
}

/*
 * SOMLONGOTEST (DT-182) e ABAFADOTEST (DT-181), na sala de teste do OCLUSAOTEST (a parede de 4 x 3 m a 4 m, em +Z):
 *  1. o som mais longo do banco (pelo menos SOUND_PLACED_MIN_VBL quadros) tocado à vista a 8 m entra na lista; movido
 *     para trás da parede, em 16 quadros de Sound_PlacedUpdate o raio acha a parede e o registrador de volume da voz
 *     cai para perto dos 40%; de volta à vista, sobe ao volume de antes; o ouvinte longe (11 m), baixa;
 *  2. o som com a cópia abafada ("<ID>~", feita no PC com o passa-baixa): atrás da parede a voz toca a cópia (o
 *     endereço dela na Sound RAM); à vista, o som de sempre.
 */
/*
 * DOPPLERTEST (P28): a conta (parado = 1,0; chegando a 34,3 m/s = 1,1; indo embora = 0,9; os limites); e o som mais
 * longo do banco a 16 m vindo a 15 m/s na direção de quem ouve: desligado, o pitch da voz não muda; ligado, o
 * registrador de pitch da voz sobe; indo embora, desce abaixo do de começo.
 */
static void Ps1_DopplerSelfTest(void) {
    uint32_t f0 = Sound_DopplerQ12(0), fc = Sound_DopplerQ12(35123), fi = Sound_DopplerQ12(-35123), fm = Sound_DopplerQ12(10000000),
             fn = Sound_DopplerQ12(-10000000);
    bool conta = f0 == 4096u && fc >= 4504u && fc <= 4506u && fi >= 3686u && fi <= 3688u && fm == SOUND_DOPPLER_MAX_Q12 && fn == SOUND_DOPPLER_MIN_Q12;
    int longest = -1;
    uint32_t best = 0;
    for (uint32_t i = 0; SoundBank_Loaded() && i < g_SoundBankCount; i++) {
        const char *id = g_SoundBank[i].id;
        size_t n = strlen(id);
        if (SoundBank_Find(id) < 0 || (n > 0 && id[n - 1] == '~')) continue;
        uint32_t d = SoundBank_DurationVblanks((int)i, 60);
        if (d > best) {
            best = d;
            longest = (int)i;
        }
    }
    if (longest < 0 || best < SOUND_PLACED_MIN_VBL + 40u) {
        printf("PS1ENGINE:DOPPLERTEST %s a conta %s; sem som longo para tocar (o maior tem %u quadros)\n", conta ? "OK" : "FAIL",
               conta ? "certa" : "ERRADA", (unsigned)best);
        return;
    }
    const char *id = g_SoundBank[longest].id;
    const RoomDefinition *occ = s_occ_room;
    s_occ_room = NULL; /* a sala ativa (a parede só mexe no volume, não no pitch) */
    uint16_t base = 0, agora = 0, desligado = 0, chegando = 0, indo = 0, reg = 0;
    int voltas[2] = { 0, 0 };
    for (int liga = 0; liga < 2; liga++) {
        SPU_StopAllSounds();
        Sound_SetDoppler(liga);
        Sound_SetListener(0, 0, 0, 4096);
        int32_t z = -16 * 1024;
        int v = Sound_PlayAt(id, 0, z);
        if (v < 0 || !Sound_PlacedPitch(v, &base, &agora)) continue;
        for (int f = 0; f < 20; f++) { /* 15 m/s = 256 unidades por quadro */
            z += 256;
            Sound_PlacedMove(v, 0, z);
            Sound_SetListener(0, 0, 0, 4096);
            Sound_PlacedUpdate(1);
        }
        Sound_PlacedPitch(v, &base, &agora);
        if (!liga) desligado = agora;
        else {
            chegando = agora;
            reg = SPU_CH_FREQ(v);
            for (int f = 0; f < 20; f++) {
                z -= 256;
                Sound_PlacedMove(v, 0, z);
                Sound_SetListener(0, 0, 0, 4096);
                Sound_PlacedUpdate(1);
            }
            Sound_PlacedPitch(v, &base, &agora);
            indo = agora;
        }
        voltas[liga] = 1;
    }
    SPU_StopAllSounds();
    Sound_SetDoppler(0);
    s_occ_room = occ;
    bool ok = conta && voltas[0] && voltas[1] && desligado == base && chegando > base && reg == chegando && indo < base;
    printf("PS1ENGINE:DOPPLERTEST %s a conta %s (chegando a 34,3 m/s %u/4096, indo %u); o som '%s' a 15 m/s: pitch %u, desligado %u, "
           "chegando %u (registrador %u), indo embora %u\n",
           ok ? "OK" : "FAIL", conta ? "certa" : "ERRADA", (unsigned)fc, (unsigned)fi, id, (unsigned)base, (unsigned)desligado,
           (unsigned)chegando, (unsigned)reg, (unsigned)indo);
}

static void Ps1_PlacedSoundSelfTest(void) {
    static const RoomCollider wall = { -2048, 4096 - 102, 2048, 4096 + 102, -3072, 0, 0, 0 };
    static RoomDefinition test_room;
    if (SoundBank_Loaded() == 0) {
        printf("PS1ENGINE:SOMLONGOTEST SKIP sem banco de sons\n");
        printf("PS1ENGINE:ABAFADOTEST SKIP sem banco de sons\n");
        return;
    }
    test_room.collider_count = 1;
    test_room.colliders = &wall;
    s_occ_room = &test_room;
    int32_t ear = s_sound_ear_y;
    s_sound_ear_y = -1331;
    /* 1: o som longo com lugar */
    int longest = -1;
    uint32_t best = 0;
    for (uint32_t i = 0; i < g_SoundBankCount; i++) {
        const char *id = g_SoundBank[i].id;
        size_t n = strlen(id);
        if (SoundBank_Find(id) < 0 || (n > 0 && id[n - 1] == '~')) continue;
        uint32_t d = SoundBank_DurationVblanks((int)i, 60);
        if (d > best) {
            best = d;
            longest = (int)i;
        }
    }
    if (longest < 0 || best < SOUND_PLACED_MIN_VBL) {
        printf("PS1ENGINE:SOMLONGOTEST SKIP nenhum som com %u quadros ou mais (o maior tem %u)\n", (unsigned)SOUND_PLACED_MIN_VBL, (unsigned)best);
    } else {
        const char *id = g_SoundBank[longest].id;
        SPU_StopAllSounds();
        Sound_SetListener(0, 0, 0, 4096);
        int v = Sound_PlayAt(id, 0, -8 * 1024);
        bool listed = v >= 0 && Sound_PlacedBlocked(v) == 0 && Sound_PlacedCount() >= 1;
        uint16_t seen = v >= 0 ? SPU_CH_VOL_L(v) : 0, behind = 0, back = 0, far = 0;
        int bl = -1;
        if (listed) {
            Sound_PlacedMove(v, 0, 8 * 1024);
            for (int f = 0; f < 16; f++) {
                Sound_SetListener(0, 0, 0, 4096);
                Sound_PlacedUpdate(1);
            }
            behind = SPU_CH_VOL_L(v);
            bl = Sound_PlacedBlocked(v);
            Sound_PlacedMove(v, 0, -8 * 1024);
            for (int f = 0; f < 16; f++) {
                Sound_SetListener(0, 0, 0, 4096);
                Sound_PlacedUpdate(1);
            }
            back = SPU_CH_VOL_L(v);
            for (int f = 0; f < 16; f++) {
                Sound_SetListener(8 * 1024, 0, 0, 4096);
                Sound_PlacedUpdate(1);
            }
            far = SPU_CH_VOL_L(v);
        }
        SPU_StopAllSounds();
        uint32_t lo = (uint32_t)seen * (SOUND_OCCLUDED_Q12 - 160) >> 12, hi = ((uint32_t)seen * (SOUND_OCCLUDED_Q12 + 160) >> 12) + 8u;
        bool ok = listed && seen > 0 && bl == 1 && behind >= lo && behind <= hi && back + 8u >= seen && back <= seen + 8u && far < back && far > 0;
        printf(ok ? "PS1ENGINE:SOMLONGOTEST OK %s (%u quadros): a vista %u, atras da parede %u, de volta %u, o ouvinte longe %u\n"
                  : "PS1ENGINE:SOMLONGOTEST FAIL %s (%u quadros): lista=%d vista %u atras %u (raio %d, faixa %u-%u) volta %u longe %u\n",
               id, (unsigned)best, ok ? (unsigned)seen : (unsigned)listed, ok ? (unsigned)behind : (unsigned)seen,
               ok ? (unsigned)back : (unsigned)behind, ok ? (unsigned)far : (unsigned)bl, (unsigned)lo, (unsigned)hi, (unsigned)back, (unsigned)far);
    }
    /* 2: a cópia abafada */
    int base = -1, muf = -1;
    for (uint32_t i = 0; i < g_SoundBankCount && base < 0; i++) {
        if (SoundBank_Find(g_SoundBank[i].id) != (int)i) continue;
        int m = SoundBank_Muffled((int)i);
        if (m >= 0) {
            base = (int)i;
            muf = m;
        }
    }
    if (base < 0) {
        printf("PS1ENGINE:ABAFADOTEST SKIP nenhum som com a copia abafada (abafar no sounds.json)\n");
    } else {
        SPU_StopAllSounds();
        Sound_SetListener(0, 0, 0, 4096);
        uint32_t m0 = Sound_MuffledPlayed();
        int va = Sound_PlayAt(g_SoundBank[base].id, 0, 8 * 1024);
        uint32_t aa = va >= 0 ? SPU_GetVoiceState(va)->spu_addr : 0u;
        int vb = Sound_PlayAt(g_SoundBank[base].id, 0, -8 * 1024);
        uint32_t ab = vb >= 0 ? SPU_GetVoiceState(vb)->spu_addr : 0u;
        uint32_t played = Sound_MuffledPlayed() - m0;
        SPU_StopAllSounds();
        bool ok = va >= 0 && vb >= 0 && aa == SoundBank_Address(muf) && ab == SoundBank_Address(base) && aa != ab && played == 1u;
        printf(ok ? "PS1ENGINE:ABAFADOTEST OK %s: atras da parede a copia abafada (Sound RAM %05X), a vista o som (%05X)\n"
                  : "PS1ENGINE:ABAFADOTEST FAIL %s: atras %05X (copia %05X) vista %05X (som %05X) tocou a copia %u\n",
               g_SoundBank[base].id, (unsigned)aa, ok ? (unsigned)ab : (unsigned)SoundBank_Address(muf), ok ? 0u : (unsigned)ab,
               (unsigned)SoundBank_Address(base), (unsigned)played);
    }
    s_occ_room = NULL;
    s_sound_ear_y = ear;
}

/*
 * LIPSYNCTEST (item 52b): a boca no quadro certo.
 *  1. o passo da tabela pelos quadros de vídeo: 15 por segundo (60 Hz: 4 quadros por passo; 50 Hz: 3,33);
 *  2. de verdade, pelo VSync: a fala começa e, no meio de cada passo (4k + 2 quadros depois), LipSync_Current é o byte
 *     k da tabela; no fim da tabela, a boca fecha;
 *  3. o giro da mandíbula: a abertura 63 = 204 (18 graus em Q12, a mesma conta do LipSync.GiroQ12 do Studio) e a pose
 *     girada em volta do X (o queixo desce e vai para trás, o tamanho igual);
 *  4. a voz da SPU chegou ao fim antes do fim da tabela (o som da porta, curto; o bit ENDX da voz): a boca fecha junto.
 */
static void Ps1_LipSyncSelfTest(void) {
    static const uint8_t tab[8] = { 0x00, 0x7F, 0x9F, 0xC8, 0x00, 0x5A, 0x41, 0x00 };
    static const LipSyncEntry e = { "TESTE", NULL, 8, tab };
    /* 1 */
    bool t1 = LipSync_StepAt(0, 60) == 0 && LipSync_StepAt(3, 60) == 0 && LipSync_StepAt(4, 60) == 1 && LipSync_StepAt(59, 60) == 14 &&
              LipSync_StepAt(60, 60) == 15 && LipSync_StepAt(10, 50) == 3 && LipSync_StepAt(50, 50) == 15;
    /* 2 */
    uint32_t hz = VideoHz(), per = 60u / LIPSYNC_HZ;
    uint32_t t0 = (uint32_t)VSync(-1);
    LipSync_Start(&e, -1);
    int certos = 0, primeiro_errado = -1;
    for (uint32_t k = 0; k < 8; k++) {
        uint32_t alvo = k * hz / LIPSYNC_HZ + (hz == 60u ? per / 2u : 1u);
        while ((uint32_t)VSync(-1) - t0 < alvo) VSync(0);
        uint8_t got = LipSync_Current();
        if (got == tab[k]) certos++;
        else if (primeiro_errado < 0) primeiro_errado = (int)k;
    }
    while ((uint32_t)VSync(-1) - t0 < 8u * hz / LIPSYNC_HZ + 1u) VSync(0);
    bool fechou = LipSync_Current() == 0 && LipSync_Active() == NULL;
    bool t2 = certos == 8 && fechou;
    /* 3 */
    int32_t g63 = LipSync_JawQ12(0x7F), g31 = LipSync_JawQ12(0x9F);
    MATRIX m = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 10, 20, 30 } };
    LipSync_ApplyJaw(&m, g63);
    int32_t cy = (m.m[1][1] * 100 + m.m[1][2] * 160) >> 12, cz = (m.m[2][1] * 100 + m.m[2][2] * 160) >> 12;
    int32_t len2 = cy * cy + cz * cz, len0 = 100 * 100 + 160 * 160;
    bool t3 = g63 == 204 && g31 == 100 && cy > 100 && cz < 160 && len2 > len0 - 400 && len2 < len0 + 400 && m.t[1] == 20 &&
              m.m[0][0] == 4096 && m.m[1][1] == icos(-204) && m.m[2][1] == isin(-204);
    /* 4 */
    char vz[64] = "sem o som da porta (pulado)";
    bool t4 = true;
    static uint8_t longa[255];
    memset(longa, 0x7F, sizeof(longa));
    static const LipSyncEntry el = { "TESTE2", NULL, 255, longa }; /* 17 s de boca aberta */
    int voice = SPU_PlaySound(SOUND_ID_DOOR_OPEN, 0, 0, SPU_DEFAULT_PITCH);
    if (voice >= 0) {
        LipSync_Start(&el, voice);
        uint32_t f = 0;
        for (; f < 300u && LipSync_Active(); f++) {
            VSync(0);
            SPU_Update();
            LipSync_Current();
        }
        t4 = !LipSync_Active() && f < 300u && f > 2u;
        snprintf(vz, sizeof(vz), "a voz %d parou e a boca fechou em %u quadros", voice, (unsigned)f);
        SPU_StopSound(voice);
    }
    LipSync_Stop();
    /* quem do jogo tem a mandíbula */
    const char *quem = "nenhum personagem do jogo tem a peca Mandibula";
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        if (LipSync_JawPart(&g_Characters[i]) >= 0) {
            quem = g_Characters[i].name;
            break;
        }
    }
    bool ok = t1 && t2 && t3 && t4;
    if (ok)
        printf("PS1ENGINE:LIPSYNCTEST OK 15 passos por segundo; %d/8 passos no quadro certo e a boca fechou no fim; giro 63=%d 31=%d, queixo (100,160)->(%d,%d); %s; %u falas no banco; mandibula: %s\n",
               certos, (int)g63, (int)g31, (int)cy, (int)cz, vz, (unsigned)g_LipSyncCount, quem);
    else
        printf("PS1ENGINE:LIPSYNCTEST FAIL passos %d/8 (1o errado %d) fechou=%d t1=%d giro 63=%d 31=%d queixo (%d,%d) t3=%d; %s t4=%d\n",
               certos, primeiro_errado, (int)fechou, (int)t1, (int)g63, (int)g31, (int)cy, (int)cz, (int)t3, vz, (int)t4);
}

/*
 * PMODTEST: modulação de tom (PMON) no hardware. Um susto com o tom modulado pelo trovão: o par de vozes fica no grupo
 * ambiente (moduladora na voz de antes, muda), o bit da voz do som acende no registrador PMON (1F801D90h) e o da
 * moduladora não; a voz 0 não aceita; desligar apaga o bit.
 */
static void Ps1_PitchModSelfTest(void) {
    /* o último som do grupo de ambiente (o susto): as falas da Produção IA vão no fim do banco, noutro grupo (52b) */
    const char *snd = NULL;
    for (uint32_t k = g_SoundBankCount; k > 0 && !snd; k--)
        if (g_SoundBank[k - 1].group == SPU_GROUP_AMBIENTE) snd = g_SoundBank[k - 1].id;
    if (!snd || SoundBank_Find("IDANO") < 0) {
        printf("PS1ENGINE:PMODTEST SKIP banco sem sons\n");
        return;
    }
    SPU_StopAllSounds();
    int carrier = Sound_PlayModulated(snd, "IDANO");
    uint32_t mask = SPU_PitchModulationMask();
    bool pair_ok = carrier >= 17 && carrier <= 21 && SPU_GetVoiceState(carrier)->active && SPU_GetVoiceState(carrier - 1)->active &&
                   SPU_CH_VOL_L(carrier - 1) == 0;
    bool bit_ok = carrier > 0 && (mask & (1u << carrier)) && !(mask & (1u << (carrier - 1)));
    SPU_SetPitchModulation(0, true);
    bool zero_ok = !(SPU_PitchModulationMask() & 1u);
    SPU_SetPitchModulation(carrier, false);
    bool off_ok = carrier > 0 && !(SPU_PitchModulationMask() & (1u << carrier));
    SPU_StopAllSounds();
    bool ok = pair_ok && bit_ok && zero_ok && off_ok;
    printf(ok ? "PS1ENGINE:PMODTEST OK som %s na voz %d modulado pela voz %d (PMON=%x)\n"
              : "PS1ENGINE:PMODTEST FAIL som %s voz %d pmon=%x par=%d bit=%d zero=%d off=%d\n",
           snd, carrier, carrier - 1, (unsigned)mask, (int)pair_ok, (int)bit_ok, (int)zero_ok, (int)off_ok);
    (void)ok;
}

/*
 * Autoteste de CD-DA (DT-54/DT-55). Só roda se o disco tem a faixa de tom (a esteira grava dois tons de teste
 * DEPOIS das músicas do jogo: a faixa 2 + g_MusicTrackCount; sem ela imprime SKIP, que a esteira trata como falha
 * quando exige o marcador).
 *  1. toca a faixa 2 por CdlGetTD + CdlSetloc + CdlPlay sem parâmetro e confere no subcanal Q (CdlGetlocP)
 *     que o leitor está na faixa 2, índice 1, e que a posição avança;
 *  2. pula para ~1 s antes do fim da faixa e espera o CdlDataEnd do modo AP recomeçar a faixa.
 *     "fim" = INDEX 01 da faixa 3 menos o pregap dela (150 a 224 setores no cdrom_master; a esteira grava
 *     duas faixas, então o fim da 2 é uma troca de faixa, o caso normal de música de sala).
 */
static void Ps1_CddaSelfTest(void) {
    int start, end, rel0 = -1, rel1 = -1;
    uint8_t trk = 0, idx = 0;
    const uint8_t tone = (uint8_t)(2u + (g_MusicXa ? 0u : g_MusicTrackCount)); /* XA: as músicas não são faixas de áudio */
    const uint8_t tone_bcd = (uint8_t)(((tone / 10u) << 4) | (tone % 10u));
    if (!CDAudio_GetTrackRange(tone, &start, &end)) {
        printf("PS1ENGINE:CDDATEST SKIP disco sem a faixa de tom %u\n", (unsigned)tone);
        return;
    }
    CDAudio_SetVolume(0, 0); /* teste silencioso */
    if (!CDAudio_PlayTrack(tone)) {
        printf("PS1ENGINE:CDDATEST FAIL play\n");
        return;
    }
    for (int i = 0; i < 30; i++) VSync(0);
    CDAudio_GetPosition(&trk, &idx, &rel0, NULL);
    for (int i = 0; i < 30; i++) VSync(0);
    CDAudio_GetPosition(&trk, &idx, &rel1, NULL);
    if (trk != tone_bcd || idx != 0x01 || rel1 <= rel0) {
        printf("PS1ENGINE:CDDATEST FAIL pos faixa=%02x idx=%02x rel=%d->%d\n", trk, idx, rel0, rel1);
        CDAudio_Stop();
        return;
    }
    /* repetição: 75 setores (1 s) antes do fim; até 4 s para o INT4 chegar e a faixa recomeçar */
    uint16_t before = CDAudio_GetContext()->repeat_count;
    CDAudio_PlayFromLba(end - 224 - 75); /* pregap da faixa seguinte: 150 a 224 setores (alinhado a 1 s, DT-73) */
    int frames = 0;
    while (CDAudio_GetContext()->repeat_count == before && frames < 240) {
        VSync(0);
        CDAudio_Update();
        frames++;
    }
    for (int i = 0; i < 20; i++) VSync(0);
    int rel2 = -1;
    CDAudio_GetPosition(&trk, &idx, &rel2, NULL);
    /* DT-417: o fade pedido em 30 quadros dura 30 quadros (um passo por quadro, a mesma chamada do laço do jogo) */
    CDAudio_FadeOut(30);
    int fade_q = 0;
    while (CDAudio_GetContext()->fade.active && fade_q < 120) {
        VSync(0);
        CDAudio_UpdateFade();
        fade_q++;
    }
    printf(fade_q >= 29 && fade_q <= 31 ? "PS1ENGINE:CDDAFADE OK pedido=30 durou=%d quadros\n"
                                           : "PS1ENGINE:CDDAFADE FAIL pedido=30 durou=%d quadros\n", fade_q);
    CDAudio_Stop();
    CDAudio_SetVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    if (CDAudio_GetContext()->repeat_count != before && trk == tone_bcd && rel2 >= 0 && rel2 < 150) {
        printf("PS1ENGINE:CDDATEST OK faixa=%u lba=%d..%d avancou=%d repetiu_em=%d quadros\n", (unsigned)tone, start, end,
               rel1 - rel0, frames);
    } else {
        printf("PS1ENGINE:CDDATEST FAIL repeticao rep=%u faixa=%02x rel=%d\n",
               (unsigned)(CDAudio_GetContext()->repeat_count - before), trk, rel2);
    }
}

static void Ps1_MusicSelfTest(void) {
    if (g_MusicTrackCount == 0) {
        printf("PS1ENGINE:MUSICTEST SKIP o jogo nao tem musicas (music.json)\n");
        printf("PS1ENGINE:MUSICRESUME SKIP o jogo nao tem musicas (music.json)\n");
        return;
    }
    if (g_MusicXa) {
        Ps1_MusicXaSelfTest();
        Ps1_MusicResumeSelfTest();
        return;
    }
    int bad = 0;
    for (uint32_t i = 0; i < g_MusicTrackCount; i++) {
        const MusicTrack *t = &g_MusicTracks[i];
        int start = 0, end = 0;
        int len = CDAudio_GetTrackRange(t->cd_track, &start, &end) ? end - start : -1;
        if (len < (int)t->sectors || len > (int)t->sectors + 225) {
            printf("PS1ENGINE:MUSICTEST faixa %u (%s) tem %d setores, o Studio calculou %u\n", (unsigned)t->cd_track, t->id, len, (unsigned)t->sectors);
            bad++;
        }
    }
    for (int u = 0; u < MUSIC_USE_COUNT; u++) {
        if (g_MusicUse[u] && !Music_Find(g_MusicUse[u])) bad++;
    }
    for (uint32_t i = 0; i < g_RoomMusicCount; i++) {
        if (g_RoomMusic[i].cd_track && !Music_Find(g_RoomMusic[i].cd_track)) bad++;
    }
    const MusicTrack *first = &g_MusicTracks[0];
    uint8_t trk = 0, idx = 0;
    int rel0 = -1, rel1 = -1;
    uint8_t want = (uint8_t)(((first->cd_track / 10u) << 4) | (first->cd_track % 10u));
    CDAudio_SetVolume(0, 0);
    if (CDAudio_PlayTrack(first->cd_track)) {
        /* o leitor pode vir do fim do disco (a faixa de tom do CDDATEST): espera até 3 s ele chegar na faixa */
        for (int i = 0; i < 180 && (trk != want || idx != 0x01); i++) {
            VSync(0);
            if (i % 10 == 9) CDAudio_GetPosition(&trk, &idx, &rel0, NULL);
        }
        CDAudio_GetPosition(&trk, &idx, &rel0, NULL);
        for (int i = 0; i < 30; i++) VSync(0);
        CDAudio_GetPosition(&trk, &idx, &rel1, NULL);
    }
    CDAudio_Stop();
    CDAudio_SetVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    if (trk != want || rel1 <= rel0) bad++;
    printf(bad == 0 ? "PS1ENGINE:MUSICTEST OK %u faixas, %u salas, faixa %u tocou (%d->%d)\n"
                    : "PS1ENGINE:MUSICTEST FAIL %u faixas, %u salas, faixa %u tocou (%d->%d)\n",
           (unsigned)g_MusicTrackCount, (unsigned)g_RoomMusicCount, (unsigned)first->cd_track, rel0, rel1);
    Ps1_MusicResumeSelfTest();
}

/*
 * MUSICTEST no formato XA: cada arquivo XA no disco com os setores que o Studio calculou (CdSearchFile dá o tamanho
 * em 2048 por setor); a 1ª música toca em silêncio e o leitor está dentro do arquivo lendo setores de áudio XA
 * (CdlGetlocL: arquivo 1, submodo com o bit de áudio), avançando; a troca para outra música do mesmo arquivo é só o
 * filtro: a posição continua andando (não volta ao começo do arquivo).
 */
static int Ps1_MusicXaSelfTest(void) {
    int bad = 0;
    const char *checked = NULL;
    for (uint32_t i = 0; i < g_MusicTrackCount; i++) {
        const MusicTrack *t = &g_MusicTracks[i];
        if (!t->xa_file) {
            bad++;
            continue;
        }
        if (t->xa_file == checked) continue;
        checked = t->xa_file;
        CdlFILE f;
        if (!CdSearchFile(&f, t->xa_file) || (uint32_t)f.size != t->sectors * 2048u) {
            printf("PS1ENGINE:MUSICTEST %s com %u bytes, o Studio calculou %u setores\n", t->xa_file, (unsigned)f.size, (unsigned)t->sectors);
            bad++;
        }
    }
    const MusicTrack *first = &g_MusicTracks[0];
    const MusicTrack *other = NULL;
    for (uint32_t i = 1; i < g_MusicTrackCount && !other; i++) {
        if (g_MusicTracks[i].xa_file == first->xa_file && g_MusicTracks[i].xa_channel != first->xa_channel) other = &g_MusicTracks[i];
    }
    CdlFILE ff;
    int lba = CdSearchFile(&ff, first->xa_file) ? CdPosToInt(&ff.pos) : -1;
    CDAudio_SetVolume(0, 0);
    Music_PlayTrack(first->cd_track);
    CdlLOCINFOL info;
    bool audio = false;
    for (int i = 0; i < 180 && !audio; i++) {
        VSync(0);
        if (i % 10 == 9 && CdControlB(CdlGetlocL, 0, (uint8_t *)&info) == 1) audio = info.file == 1 && (info.submode & 0x04);
    }
    int p0 = Music_DrivePosition();
    for (int i = 0; i < 30; i++) VSync(0);
    int p1 = Music_DrivePosition();
    int p2 = p1;
    if (other) {
        Music_PlayTrack(other->cd_track); /* mesmo arquivo: só o filtro */
        for (int i = 0; i < 30; i++) VSync(0);
        p2 = Music_DrivePosition();
    }
    Music_PlayTrack(0);
    CDAudio_SetVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    bool inside = lba >= 0 && p0 >= lba && p2 < lba + (int)first->sectors;
    if (!audio || !inside || p1 <= p0 || p2 <= p1) bad++;
    if (bad == 0) {
        printf("PS1ENGINE:MUSICTEST OK XA %u musicas, %u salas, leitor no arquivo (%d->%d), troca de canal sem voltar (%d)\n",
               (unsigned)g_MusicTrackCount, (unsigned)g_RoomMusicCount, p0, p1, p2);
    } else {
        printf("PS1ENGINE:MUSICTEST FAIL XA %u musicas, %u salas, audio=%d leitor (%d->%d) troca (%d) arquivo em %d\n",
               (unsigned)g_MusicTrackCount, (unsigned)g_RoomMusicCount, (int)audio, p0, p1, p2, lba);
    }
    return bad;
}

/*
 * MUSICRESUME: a música toca; uma leitura de arquivo (como a troca de sala) para o leitor; o Music_Tick retoma sozinho
 * e a posição depois tem de ser a de uma música que continuou andando: o avanço entre antes e depois igual ao tempo
 * que passou (150 setores/s no XA, 75 no CD-DA) com até 1 s de folga, não o começo de novo.
 */
/*
 * SOUNDROOMTEST: a sala de som toca cada música da lista (a mesma função do botão X), uma depois da outra, e o leitor
 * tem de estar tocando aquela: no CD-DA, a faixa dela pelo subcanal Q, andando; no XA, o leitor dentro do arquivo dela,
 * lendo setores de áudio, andando.
 */
static void Ps1_SoundRoomSelfTest(void) {
    uint32_t n = g_MusicTrackCount < 5u ? g_MusicTrackCount : 5u, ok = 0;
    CDAudio_SetVolume(0, 0);
    for (uint32_t i = 0; i < n; i++) {
        const MusicTrack *t = &g_MusicTracks[i];
        /* o arquivo é localizado ANTES de tocar: o CdSearchFile pode ler o diretório do CD, e ler para a música */
        int lba = -1;
        if (g_MusicXa) {
            CdlFILE ff;
            lba = CdSearchFile(&ff, t->xa_file) ? CdPosToInt(&ff.pos) : -1;
        }
        SoundTest_Play((int32_t)i);
        bool playing = false;
        int p0 = -1, p1 = -1;
        for (int f = 0; f < 240 && !playing; f++) {
            VSync(0);
            Music_Tick();
            if (f % 10 != 9) continue;
            if (g_MusicXa) {
                CdlLOCINFOL info;
                int pos = Music_DrivePosition();
                bool audio = CdControlB(CdlGetlocL, 0, (uint8_t *)&info) == 1 && info.file == 1 && (info.submode & 0x04);
                playing = audio && lba >= 0 && pos >= lba && pos < lba + (int)t->sectors;
            } else {
                uint8_t trk = 0, idx = 0;
                int rel = 0;
                CDAudio_GetPosition(&trk, &idx, &rel, NULL);
                playing = trk == (uint8_t)(((t->cd_track / 10u) << 4) | (t->cd_track % 10u)) && idx == 1;
            }
        }
        if (playing) {
            p0 = Music_DrivePosition();
            for (int f = 0; f < 30; f++) VSync(0);
            p1 = Music_DrivePosition();
        }
        bool good = playing && p1 > p0;
        if (good) ok++;
        else printf("PS1ENGINE:SOUNDROOMTEST musica %u (faixa %u) nao tocou (%d->%d)\n", (unsigned)i, (unsigned)t->cd_track, p0, p1);
    }
    Music_PlayTrack(0);
    CDAudio_SetVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    printf(ok == n ? "PS1ENGINE:SOUNDROOMTEST OK %s: %u de %u musicas tocaram pela sala de som\n"
                   : "PS1ENGINE:SOUNDROOMTEST FAIL %s: %u de %u musicas tocaram pela sala de som\n",
           g_MusicXa ? "XA" : "CD-DA", (unsigned)ok, (unsigned)n);
}

static void Ps1_MusicResumeSelfTest(void) {
    const MusicTrack *t = &g_MusicTracks[0];
    const int rate = g_MusicXa ? 150 : 75;
    CDAudio_SetVolume(0, 0);
    Music_PlayTrack(t->cd_track);
    for (int i = 0; i < 120; i++) VSync(0);
    int before = Music_DrivePosition();
    uint32_t v0 = (uint32_t)VSync(-1);
    int n = Assets_ReadCdFile("\\SYSTEM.CNF;1", SceneManager_ArenaBuffer(ARENA_A), 2048);
    bool stopped = Music_Interrupted();
    int frames = 0;
    while (Music_Interrupted() && frames < 300) {
        VSync(0);
        Music_Tick();
        frames++;
    }
    for (int i = 0; i < 60; i++) VSync(0);
    int after = Music_DrivePosition();
    uint32_t dt = (uint32_t)VSync(-1) - v0;
    int expected = (int)(dt * (uint32_t)rate / (GetVideoMode() == MODE_PAL ? 50u : 60u));
    int diff = (after - before) - expected;
    if (diff < 0) diff = -diff;
    Music_PlayTrack(0);
    CDAudio_SetVolume(CD_AUDIO_DEFAULT_VOLUME, CD_AUDIO_DEFAULT_VOLUME);
    bool ok = n > 0 && stopped && !Music_Interrupted() && after > before && diff <= rate;
    Ps1_SoundRoomSelfTest();
    printf(ok ? "PS1ENGINE:MUSICRESUME OK %s: leitura parou, retomou em %d quadros, avancou %d setores (esperado %d)\n"
              : "PS1ENGINE:MUSICRESUME FAIL %s: leitura=%d parou=%d retomou em %d quadros, %d -> %d (esperado +%d)\n",
           g_MusicXa ? "XA" : "CD-DA", ok ? frames : n, ok ? after - before : (int)stopped, ok ? expected : frames, before, after, expected);
}

/*
 * SCARETEST: os sustos sorteiam como o Studio (ScareSim). Mesmo roteiro (semente 777, 120 s por sala em passos de
 * 100 ms, o jogador entrando e saindo da 1ª área da sala a cada 10 s e apertando Interagir a cada 2 s lá dentro), sem
 * tocar: as contagens têm de ser iguais a g_ScareCheck.
 */
static void Ps1_ScareSelfTest(void) {
    if (g_ScareCount == 0) {
        printf("PS1ENGINE:SCARETEST SKIP o jogo nao tem sustos (music.json)\n");
        return;
    }
    static RoomDefinition fake;
    static uint16_t rooms[32];
    uint32_t nrooms = 0;
    for (uint32_t i = 0; i < g_ScareCount && nrooms < 32; i++) {
        uint16_t r = g_Scares[i].room ? g_Scares[i].room : 1;
        bool seen = false;
        for (uint32_t k = 0; k < nrooms; k++) seen = seen || rooms[k] == r;
        if (!seen) rooms[nrooms++] = r;
    }
    Scare_SetDryRun(true);
    Scare_Reset(777);
    for (uint32_t k = 0; k < nrooms; k++) {
        fake.id = rooms[k];
        Scare_EnterRoom(&fake);
        const MusicScare *area = NULL;
        for (uint32_t i = 0; i < g_ScareCount && !area; i++) {
            if ((g_Scares[i].kind == SCARE_AREA || g_Scares[i].kind == SCARE_EXAMINE) && g_Scares[i].room == rooms[k]) area = &g_Scares[i];
        }
        for (int step = 0; step < 1200; step++) {
            bool in = area && (step / 100) % 2 == 0;
            int32_t x = in ? (area->min[0] + area->max[0]) / 2 : 30000;
            int32_t y = in ? (area->min[1] + area->max[1]) / 2 : 0;
            int32_t z = in ? (area->min[2] + area->max[2]) / 2 : 30000;
            Scare_Update(&fake, x, y, z, 100, in && step % 20 == 0);
        }
    }
    int bad = 0;
    uint32_t total = 0;
    for (uint32_t i = 0; i < g_ScareCount; i++) {
        total += Scare_Played(i);
        if (Scare_Played(i) != g_ScareCheck[i]) {
            printf("PS1ENGINE:SCARETEST susto %s tocou %u vezes, o Studio calculou %u\n", g_Scares[i].sound, (unsigned)Scare_Played(i), (unsigned)g_ScareCheck[i]);
            bad++;
        }
        if (SoundBank_Find(g_Scares[i].sound) < 0) {
            printf("PS1ENGINE:SCARETEST som %s nao esta no banco\n", g_Scares[i].sound);
            bad++;
        }
    }
    Scare_SetDryRun(false);
    Scare_Reset((uint32_t)VSync(-1));
    printf(bad == 0 ? "PS1ENGINE:SCARETEST OK %u sustos, %u salas, %u toques iguais ao Studio\n"
                    : "PS1ENGINE:SCARETEST FAIL %u sustos, %u salas, %u toques\n",
           (unsigned)g_ScareCount, (unsigned)nrooms, (unsigned)total);
}

/*
 * Autoteste da atmosfera (neblina da GTE): aplica o preset de Silent Hill, relê H, DQA, DQB e a cor
 * distante da GTE (cfc2) e mede o DPCS de verdade: um vértice em Z = near deve manter a cor; em Z = far deve
 * virar a cor da neblina. Volta para o preset limpo no fim. A esteira confere DQA/DQB com o SetFogNearFar.
 */
static int32_t gte_read_ctrl(int reg) {
    int32_t v = 0;
    switch (reg) {
    case 21: __asm__ volatile ("cfc2 %0, $21; nop;" : "=r"(v)); break;
    case 22: __asm__ volatile ("cfc2 %0, $22; nop;" : "=r"(v)); break;
    case 23: __asm__ volatile ("cfc2 %0, $23; nop;" : "=r"(v)); break;
    case 26: __asm__ volatile ("cfc2 %0, $26; nop;" : "=r"(v)); break;
    case 27: __asm__ volatile ("cfc2 %0, $27; nop;" : "=r"(v)); break;
    case 28: __asm__ volatile ("cfc2 %0, $28; nop;" : "=r"(v)); break;
    default: break;
    }
    return v;
}

static void atmo_project_and_fog(int32_t z, const CVECTOR *in, CVECTOR *out, int32_t *ir0) {
    static MATRIX m;
    static SVECTOR v0 = { 0, 0, 0, 0 };
    long sxy = 0, p = 0, flag = 0;
    m.m[0][0] = m.m[1][1] = m.m[2][2] = 4096;
    m.m[0][1] = m.m[0][2] = m.m[1][0] = m.m[1][2] = m.m[2][0] = m.m[2][1] = 0;
    m.t[0] = 0;
    m.t[1] = 0;
    m.t[2] = z;
    SetRotMatrix(&m);
    SetTransMatrix(&m);
    RotTransPers(&v0, &sxy, &p, &flag);
    __asm__ volatile ("mfc2 %0, $8; nop;" : "=r"(*ir0));
    Atmosphere_FogColor(in, out);
}

/*
 * K3 (10/11/2026): a fresta da subdivisão (T-junction). O triângulo dividido em 4 pelos pontos médios em 3D (o mesmo
 * mid do room_render.c) ao lado do vizinho inteiro: o ponto do meio da aresta comum vai para um pixel inteiro e pode
 * sair até meio pixel da linha que o vizinho desenha. Desenha fora da tela (VRAM 736,320, 32 x 32), em 24 quadriláteros
 * inclinados (sorteados com semente fixa), a referência (os dois triângulos inteiros) e o teste (o segundo dividido), e
 * conta os pixels acesos na referência e apagados no teste (a fresta), e um 3o desenho com o original inteiro por baixo
 * dos pedaços (a correção clássica: a fresta cai do lado dele). Medido em 10/11: 191 pixels de fresta em 23 de 24 sem o
 * fundo, 0 com ele. A engine ainda não desenha o fundo: no room_render ele deixou o modo da textura lisa ao longe ~8 linhas
 * mais caro (o TEXFARTEST reprovou); a variante mais barata é o K3 da fila. Reprova se o fundo deixar fresta.
 */
static void tj_proj(const SVECTOR *v, POLY_F3 *p, int k) {
    long sxy = 0, pz = 0, flag = 0;
    RotTransPers((SVECTOR *)v, &sxy, &pz, &flag);
    int16_t x = (int16_t)(sxy & 0xFFFF), y = (int16_t)(sxy >> 16);
    if (k == 0) { p->x0 = x; p->y0 = y; }
    else if (k == 1) { p->x1 = x; p->y1 = y; }
    else { p->x2 = x; p->y2 = y; }
}

static void tj_mid(const SVECTOR *a, const SVECTOR *b, SVECTOR *out) {
    out->vx = (int16_t)(((int32_t)a->vx + b->vx) >> 1);
    out->vy = (int16_t)(((int32_t)a->vy + b->vy) >> 1);
    out->vz = (int16_t)(((int32_t)a->vz + b->vz) >> 1);
    out->pad = 0;
}

/* cada triângulo direto para a GPU (DrawPrim), sem tabela de ordem: com a OT pequena deste teste o GCC acusa o addPrim */
static void tj_tri(POLY_F3 *p, const SVECTOR *a, const SVECTOR *b, const SVECTOR *c) {
    setPolyF3(p);
    setRGB0(p, 255, 255, 255);
    tj_proj(a, p, 0);
    tj_proj(b, p, 1);
    tj_proj(c, p, 2);
    DrawPrim(p);
    DrawSync(0);
}

static uint32_t tj_desenha(const SVECTOR *v, int dividir, uint32_t *rb) {
    static POLY_F3 pr[6];
    DRAWENV env;
    SetDefDrawEnv(&env, 736, 320, 32, 32);
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    env.dtd = 0;
    PutDrawEnv(&env); /* limpa a área (isbg) e desenha nela */
    DrawSync(0);
    tj_tri(&pr[0], &v[0], &v[1], &v[2]); /* o vizinho inteiro */
    if (!dividir) {
        tj_tri(&pr[1], &v[2], &v[1], &v[3]);
    } else {
        /* o segundo em 4, como o split_tri: a aresta comum v2-v1 ganha o ponto do meio; com dividir = 2, o original
         * inteiro por baixo dos pedaços (a correção: a fresta cai do lado dele e fica coberta) */
        if (dividir == 2) tj_tri(&pr[5], &v[2], &v[1], &v[3]);
        SVECTOR m21, m13, m32;
        tj_mid(&v[2], &v[1], &m21);
        tj_mid(&v[1], &v[3], &m13);
        tj_mid(&v[3], &v[2], &m32);
        tj_tri(&pr[1], &v[2], &m21, &m32);
        tj_tri(&pr[2], &m21, &v[1], &m13);
        tj_tri(&pr[3], &m32, &m13, &v[3]);
        tj_tri(&pr[4], &m21, &m13, &m32);
    }
    RECT rr = { 736, 320, 32, 32 };
    StoreImage(&rr, rb);
    DrawSync(0);
    uint32_t acesos = 0;
    const uint16_t *px = (const uint16_t *)rb;
    for (int i = 0; i < 32 * 32; i++) acesos += (px[i] & 0x7FFF) != 0;
    return acesos;
}

/*
 * AFFINETEST (G1, 11/11/2026): a textura firme perto da parede. Uma parede de 2 x 1 m a 15 graus da direção da câmera, o
 * ponto mais perto a 30 cm (o pedido do usuário), em 2 triângulos divididos pela mesma regra do room_render (o erro afim
 * estimado: tamanho na tela x (zmax - zmin) > limite x (zmax + zmin), até RoomRender_AffineSplits níveis). Em cada pedaço
 * final, o erro que sobra na textura: a distância (pixels) entre o meio de cada aresta projetado de verdade (o ponto 3D do
 * meio pela GTE) e o meio da aresta reta na tela (onde a GPU, sem perspectiva, põe aquele texel). Informativo: mostra o
 * erro maior com o limite de cada nível do roteiro (16 e 8 px) e quantos pedaços ainda passam dele no último nível.
 */
static uint32_t af_proj(const SVECTOR *v, int32_t *x, int32_t *y) {
    long sxy = 0, pz = 0, flag = 0;
    RotTransPers((SVECTOR *)v, &sxy, &pz, &flag);
    *x = (int16_t)(sxy & 0xFFFF);
    *y = (int16_t)(sxy >> 16);
    long sz;
    __asm__ volatile("mfc2 %0, $19; nop" : "=r"(sz)); /* SZ3 */
    return (uint32_t)sz;
}

static int32_t af_span3(int32_t a, int32_t b, int32_t c) {
    int32_t lo = a < b ? a : b, hi = a < b ? b : a;
    if (c < lo) lo = c;
    if (c > hi) hi = c;
    return hi - lo;
}

static uint32_t af_raiz(uint32_t v) {
    uint32_t r = 0, b = 1u << 30;
    while (b > v) b >>= 2;
    while (b) {
        if (v >= r + b) {
            v -= r + b;
            r = (r >> 1) + b;
        } else {
            r >>= 1;
        }
        b >>= 2;
    }
    return r;
}

static void af_tri(AfConta *a, const SVECTOR *v0, const SVECTOR *v1, const SVECTOR *v2, int nivel) {
    int32_t x[3], y[3];
    int32_t z[3];
    const SVECTOR *v[3] = { v0, v1, v2 };
    for (int i = 0; i < 3; i++) z[i] = (int32_t)af_proj(v[i], &x[i], &y[i]);
    int32_t zmin = z[0], zmax = z[0];
    for (int i = 1; i < 3; i++) {
        if (z[i] < zmin) zmin = z[i];
        if (z[i] > zmax) zmax = z[i];
    }
    int32_t sx = af_span3(x[0], x[1], x[2]), sy = af_span3(y[0], y[1], y[2]);
    int32_t span = sx > sy ? sx : sy;
    int over = zmin > 0 && span * (zmax - zmin) > a->limite * (zmax + zmin);
    if (over && nivel < a->niveis && nivel < AF_NIVEIS_MAX) {
        SVECTOR m01, m12, m20;
        tj_mid(v0, v1, &m01);
        tj_mid(v1, v2, &m12);
        tj_mid(v2, v0, &m20);
        af_tri(a, v0, &m01, &m20, nivel + 1);
        af_tri(a, &m01, v1, &m12, nivel + 1);
        af_tri(a, &m20, &m12, v2, nivel + 1);
        af_tri(a, &m01, &m12, &m20, nivel + 1);
        return;
    }
    a->folhas++;
    a->acima += over;
    for (int i = 0; i < 3; i++) {
        int j = (i + 1) % 3;
        SVECTOR m;
        tj_mid(v[i], v[j], &m);
        int32_t mx, my;
        af_proj(&m, &mx, &my);
        /* o meio reto em dobro (sem perder o meio pixel) contra o meio verdadeiro em dobro */
        int32_t dx = 2 * mx - (x[i] + x[j]), dy = 2 * my - (y[i] + y[j]);
        uint32_t d10 = af_raiz((uint32_t)(dx * dx + dy * dy) * 25u); /* (dobro x 5) = décimos de pixel */
        if (d10 > a->pior) a->pior = d10;
    }
}

static void af_parede(AfConta *a) {
    /* a parede: ao longo de U = (sen 15, 0, cos 15) por 2 m e para cima 1 m; o canto perto a 30 cm à esquerda da câmera */
    SVECTOR c[4];
    const int32_t s15 = 1060, c15 = 3956; /* Q12 */
    for (int k = 0; k < 4; k++) {
        int32_t s = (k & 1) ? 2048 : 0, t = (k & 2) ? 512 : -512;
        c[k].vx = (int16_t)(-307 + ((s * s15) >> 12));
        c[k].vy = (int16_t)t;
        c[k].vz = (int16_t)(307 + ((s * c15) >> 12));
        c[k].pad = 0;
    }
    af_tri(a, &c[0], &c[1], &c[2], 0);
    af_tri(a, &c[2], &c[1], &c[3], 0);
}

static void Ps1_AffineSelfTest(void) {
    static MATRIX m;
    m.m[0][0] = m.m[1][1] = m.m[2][2] = 4096;
    m.m[0][1] = m.m[0][2] = m.m[1][0] = m.m[1][2] = m.m[2][0] = m.m[2][1] = 0;
    m.t[0] = m.t[1] = m.t[2] = 0;
    SetRotMatrix(&m);
    SetTransMatrix(&m);
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
    SetGeomScreen(ATMO_DEFAULT_H);
    AfConta c16 = { 16, RoomRender_AffineSplits(), 0, 0, 0 }, c8 = { 8, RoomRender_AffineSplits(), 0, 0, 0 };
    AfConta s0 = { 1000, 0, 0, 0, 0 }; /* sem divisão (0 níveis): o erro da parede inteira; 1000 não estoura a conta */
    af_parede(&s0);
    af_parede(&c16);
    af_parede(&c8);
    printf("PS1ENGINE:AFFINETEST INFO parede a 30 cm e 15 graus, %d niveis: sem divisao erro %u.%u px; limite 16 px: %u pedacos, erro %u.%u px, %u acima; limite 8 px: %u pedacos, erro %u.%u px, %u acima\n",
           c8.niveis, (unsigned)(s0.pior / 10u), (unsigned)(s0.pior % 10u), (unsigned)c16.folhas, (unsigned)(c16.pior / 10u),
           (unsigned)(c16.pior % 10u), (unsigned)c16.acima, (unsigned)c8.folhas, (unsigned)(c8.pior / 10u), (unsigned)(c8.pior % 10u),
           (unsigned)c8.acima);
}

static void Ps1_TJunctionSelfTest(void) {
    /* 04/12/2026: o ref reaproveita o buffer do CDTEST (o mesmo tamanho; a leitura já acabou): no build de teste do
     * editor de personagem a sonda de 8 KB do STACKTEST ficava sem pilha */
    uint32_t *ref = s_cdtest_buf;
    /* 08/12/2026 (F62): o tst no retorno comum da VRAM (selftest_area.h; o tj_desenha não usa a área): mais 2 KB de pilha */
    uint32_t *tst = g_SelfTestReadback;
    _Static_assert(32 * 32 / 2 * sizeof(uint32_t) <= sizeof(g_SelfTestReadback), "o tst nao cabe no retorno comum");
    static MATRIX m;
    m.m[0][0] = m.m[1][1] = m.m[2][2] = 4096;
    m.m[0][1] = m.m[0][2] = m.m[1][0] = m.m[1][2] = m.m[2][0] = m.m[2][1] = 0;
    m.t[0] = 0;
    m.t[1] = 0;
    m.t[2] = 1024;
    SetRotMatrix(&m);
    SetTransMatrix(&m);
    SetGeomOffset(16, 16);
    SetGeomScreen(ATMO_DEFAULT_H);
    uint32_t semente = 12345u, frestas = 0, cobertos = 0, casos = 0, com_fundo = 0;
    for (int k = 0; k < 24; k++) {
        SVECTOR v[4];
        static const int16_t base[4][2] = { { -40, -40 }, { 40, -40 }, { -40, 40 }, { 40, 40 } };
        for (int i = 0; i < 4; i++) {
            semente = semente * 1103515245u + 12345u;
            int32_t dx = (int32_t)((semente >> 16) % 25u) - 12;
            semente = semente * 1103515245u + 12345u;
            int32_t dy = (int32_t)((semente >> 16) % 25u) - 12;
            semente = semente * 1103515245u + 12345u;
            int32_t dz = (int32_t)((semente >> 16) % 601u) - 300;
            v[i].vx = (int16_t)(base[i][0] + dx);
            v[i].vy = (int16_t)(base[i][1] + dy);
            v[i].vz = (int16_t)dz;
            v[i].pad = 0;
        }
        cobertos += tj_desenha(v, 0, ref);
        tj_desenha(v, 1, tst);
        const uint16_t *a = (const uint16_t *)ref, *b = (const uint16_t *)tst;
        uint32_t f = 0;
        for (int i = 0; i < 32 * 32; i++) f += (a[i] & 0x7FFF) != 0 && (b[i] & 0x7FFF) == 0;
        frestas += f;
        casos += f > 0;
        tj_desenha(v, 2, tst); /* com o original por baixo */
        for (int i = 0; i < 32 * 32; i++) com_fundo += (a[i] & 0x7FFF) != 0 && (b[i] & 0x7FFF) == 0;
    }
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
    Screen_PutDrawEnv(&s_draw_env[0]); /* o ambiente de desenho do jogo de volta */
    printf(com_fundo == 0 ? "PS1ENGINE:TJUNCTEST OK 24 quadrilateros, %u pixels cobertos; dividido sem fundo %u pixels de fresta em %u deles, com o original por baixo 0\n"
                          : "PS1ENGINE:TJUNCTEST FAIL 24 quadrilateros, %u pixels cobertos; dividido sem fundo %u pixels de fresta em %u deles, com o original por baixo %u\n",
           (unsigned)cobertos, (unsigned)frestas, (unsigned)casos, (unsigned)com_fundo);
}

/*
 * Autoteste do profiler de raster: 10 quadros (VSync) devem somar 10 x 263 linhas em NTSC (314 em PAL) no
 * Timer 1. Prova que o contador está mesmo em Hblank e que a conta de 16 bits funciona.
 */
static void Ps1_RasterSelfTest(void) {
    VSync(0);
    uint16_t mark = Profiler_Mark();
    for (int i = 0; i < 10; i++) VSync(0);
    unsigned lines = Profiler_GetRasterScanlines(mark);
    unsigned per = (lines + 5) / 10;
    if ((lines >= 10 * 262 && lines <= 10 * 264) || (lines >= 10 * 312 && lines <= 10 * 315)) {
        printf("PS1ENGINE:RASTERTEST OK 10 quadros = %u linhas (%u por quadro)\n", lines, per);
    } else {
        printf("PS1ENGINE:RASTERTEST FAIL 10 quadros = %u linhas\n", lines);
    }
}

/* Autoteste das leituras/escritas desalinhadas (LWL/LWR, SWL/SWR) contra a montagem byte a byte. */
static void __attribute__((noinline)) Ps1_UnalignedSelfTest(void) {
    static uint8_t buf[16] __attribute__((aligned(4)));
    int bad = 0;
    for (int i = 0; i < 16; i++) buf[i] = (uint8_t)(0x11 * (i + 1));
    for (int off = 0; off < 4; off++) {
        volatile uint8_t *b = buf + off;
        uint32_t expect = (uint32_t)b[0] | ((uint32_t)b[1] << 8) | ((uint32_t)b[2] << 16) | ((uint32_t)b[3] << 24);
        if (Ps1_LoadU32Unaligned((const void *)b) != expect) bad++;
    }
    for (int off = 1; off < 4; off++) {
        for (int i = 0; i < 16; i++) buf[i] = 0;
        Ps1_StoreU32Unaligned(buf + 4 + off, 0xA1B2C3D4u);
        if (buf[4 + off] != 0xD4 || buf[5 + off] != 0xC3 || buf[6 + off] != 0xB2 || buf[7 + off] != 0xA1 ||
            buf[3 + off] != 0 || buf[8 + off] != 0) bad++;
    }
    if (bad == 0) {
        printf("PS1ENGINE:UNALIGNTEST OK leituras=4 escritas=3\n");
    } else {
        printf("PS1ENGINE:UNALIGNTEST FAIL erros=%d\n", bad);
    }
}

/*
 * Autoteste da camada de neblina em bitmap e das regras de pixel da GPU (psx-spx, "GPU"), desenhando FORA da
 * tela (VRAM 704,256) e lendo de volta. Textura 8x8 de 15 bits em (640,256), cada linha = [A B C D] x 2:
 *   A = vermelho 5 com STP, B = vermelho 5 sem STP, C = 0000h (transparente), D = 8000h (preto com STP).
 * Fundo = vermelho 10. Cinco linhas: ABR 0..3 semitransparentes e uma opaca. Esperado (vermelho, 5 bits):
 *   ABR0 B/2+F/2: A=7  B=5 C=10 D=5  | ABR1 B+F: A=15 B=5 C=10 D=10 | ABR2 B-F: A=5 B=5 C=10 D=10
 *   ABR3 B+F/4:   A=11 B=5 C=10 D=10 | opaca:    A=5  B=5 C=10 D=0
 * Isso confere a tabela dos prompts (preto+STP só é "preto opaco" quando a primitiva NÃO é semitransparente).
 */
static void Ps1_FogLayerSelfTest(void) {
    static uint16_t tex[64] __attribute__((aligned(4)));
    static uint32_t readback[20] __attribute__((aligned(4))); /* 8 x 5 pixels de 16 bits */
    static uint32_t ot[1];
    static uint8_t prims[5 * (2 * sizeof(DR_TWIN) + sizeof(POLY_FT4))] __attribute__((aligned(4)));
    static const uint8_t expect[5][4] = { { 7, 5, 10, 5 }, { 15, 5, 10, 10 }, { 5, 5, 10, 10 }, { 11, 5, 10, 10 },
                                          { 5, 5, 10, 0 } };
    static const uint16_t texel[4] = { 0x8005, 0x0005, 0x0000, 0x8000 };
    for (int i = 0; i < 64; i++) tex[i] = texel[i & 3];
    RECT tr = { 640, 256, 8, 8 };
    LoadImage(&tr, (const uint32_t *)tex);
    DrawSync(0);

    DRAWENV env;
    SetDefDrawEnv(&env, 704, 256, 8, 5);
    env.isbg = 1;
    setRGB0(&env, 80, 0, 0); /* 80 >> 3 = 10 em 5 bits */
    env.dtd = 0;             /* sem dithering: a conta tem que sair exata */
    ClearOTagR(ot, 1);
    uint8_t *p = prims;
    for (int row = 0; row < 5; row++) {
        FogLayer f = { 0 };
        f.active = true;
        f.semi_transparent = row < 4;
        f.raw_texture = true;
        f.blend = (FogBlendMode)(row < 4 ? row : 0);
        f.tex_mode = 2;
        f.tex_x = 640;
        f.tex_y = 256;
        f.tex_w = 8;
        f.tex_h = 8;
        f.x = 0;
        f.y = (int16_t)row;
        f.w = 8;
        f.h = 1;
        p = FogLayer_Render(&f, ot, p, prims + sizeof(prims));
        if (!p) {
            printf("PS1ENGINE:FOGTEST FAIL buffer de primitivas\n");
            return;
        }
    }
    DrawOTagEnv(ot, &env);
    DrawSync(0);
    RECT rr = { 704, 256, 8, 5 };
    StoreImage(&rr, readback);
    DrawSync(0);
    const uint16_t *px = (const uint16_t *)readback;
    int bad = 0;
    for (int row = 0; row < 5; row++) {
        for (int c = 0; c < 8; c++) {
            if ((px[row * 8 + c] & 31) != expect[row][c & 3]) bad++;
        }
    }
    /* UV scroll: 1,5 texel por quadro em Q12, textura de 8 -> volta ao início a cada 16 quadros */
    FogLayer s = { 0 };
    s.active = true;
    s.tex_w = 8;
    s.tex_h = 8;
    s.speed_u_q12 = 6144;
    for (int i = 0; i < 16; i++) FogLayer_Update(&s);
    if (bad == 0 && s.u_q12 == 0) {
        printf("PS1ENGINE:FOGTEST OK abr0=%u abr1=%u abr2=%u abr3=%u opaca=%u,%u,%u,%u\n", px[0] & 31, px[8] & 31,
               px[16] & 31, px[24] & 31, px[32] & 31, px[33] & 31, px[34] & 31, px[35] & 31);
    } else {
        printf("PS1ENGINE:FOGTEST FAIL erros=%d u=%d linhas:", bad, (int)s.u_q12);
        for (int row = 0; row < 5; row++) {
            printf(" %u,%u,%u,%u", px[row * 8] & 31, px[row * 8 + 1] & 31, px[row * 8 + 2] & 31, px[row * 8 + 3] & 31);
        }
        printf("\n");
    }
}

static uint16_t s_perf_blend;    /* linhas da mistura no último desenho do jogador (BLENDTEST) */

#ifdef PS1_SELFTEST_GAMEPLAY
/* CDRETRYTEST (30/10, a tampa do CD): a leitura que falha 2 vezes lê na 3ª e traz os mesmos bytes da leitura normal;
 * com 8 falhas seguidas, desiste e avisa (sem seguir com o buffer quebrado) */
static void Ps1_CdRetrySelfTest(void) {
    int cap = 0;
    uint8_t *buf = (uint8_t *)Assets_FileBuffer(&cap);
    const char *arq = "\\SYSTEM.CNF;1";
    int n1 = Assets_ReadCdFile(arq, buf, cap);
    uint32_t h1 = 2166136261u;
    for (int i = 0; i < n1; i++) h1 = (h1 ^ buf[i]) * 16777619u;
    memset(buf, 0, (size_t)(n1 > 0 ? n1 : 0));
    Assets_CdFalhasDeTeste(2);
    int n2 = Assets_ReadCdFile(arq, buf, cap);
    int tent = 0, tampa = 0;
    Assets_CdUltimaLeitura(&tent, &tampa);
    uint32_t h2 = 2166136261u;
    for (int i = 0; i < n2; i++) h2 = (h2 ^ buf[i]) * 16777619u;
    Assets_CdFalhasDeTeste(ASSETS_CD_TENTATIVAS);
    int n3 = Assets_ReadCdFile(arq, buf, cap);
    int tent3 = 0;
    Assets_CdUltimaLeitura(&tent3, &tampa);
    Assets_CdFalhasDeTeste(0);
    bool ok = n1 > 0 && n2 == n1 && h2 == h1 && tent == 3 && n3 < 0 && tent3 == ASSETS_CD_TENTATIVAS;
    printf(ok ? "PS1ENGINE:CDRETRYTEST OK 2 falhas: lido na tentativa %d, os %d bytes iguais; %d falhas: desistiu (%d)\n"
              : "PS1ENGINE:CDRETRYTEST FAIL tentativa=%d bytes=%d falhas=%d resultado=%d (n1=%d hash %08x/%08x)\n",
           tent, n2, ASSETS_CD_TENTATIVAS, n3, n1, (unsigned)h1, (unsigned)h2);
}

/* CDSTREAMTEST (P33, 13/11/2026): a leitura em segundo plano (CdStream) com as retentativas e a tampa. Devolve o estado
 * final, as tentativas, as esperas da tampa, se a tampa apareceu aberta e o hash do que foi lido. */
static CdStreamState CdStreamTeste(uint8_t *buf, int cap, int falhas, int tampa, int *tent, int *tampas, bool *viu_tampa, uint32_t *h) {
    memset(buf, 0, (size_t)cap);
    CdStream_FalhasDeTeste(falhas, tampa);
    *viu_tampa = false;
    if (!CdStream_StartRead("\\SYSTEM.CNF;1", buf, (size_t)cap)) return CD_STREAM_ERROR;
    for (int q = 0; q < 1200 && CdStream_IsBusy(); q++) { /* até 20 s: cada tentativa leva poucos quadros */
        CdStream_Update();
        *viu_tampa |= CdStream_TampaAberta();
        VSync(0);
    }
    CdStream_FalhasDeTeste(0, 0);
    CdStream_UltimaLeitura(tent, tampas);
    uint32_t n = CdStream_GetBytesRead();
    *h = 2166136261u;
    for (uint32_t i = 0; i < n && i < (uint32_t)cap; i++) *h = (*h ^ buf[i]) * 16777619u;
    return CdStream_GetState();
}

static void Ps1_CdStreamSelfTest(void) {
    int cap = 0;
    uint8_t *buf = (uint8_t *)Assets_FileBuffer(&cap);
    int t0, p0, t1, p1, t2, p2, t3, p3;
    bool v0, v1, v2, v3;
    uint32_t h0, h1, h2, h3;
    CdStreamState e0 = CdStreamTeste(buf, cap, 0, 0, &t0, &p0, &v0, &h0);                    /* a leitura normal */
    CdStreamState e1 = CdStreamTeste(buf, cap, 2, 0, &t1, &p1, &v1, &h1);                    /* 2 falhas: lê na 3ª */
    CdStreamState e2 = CdStreamTeste(buf, cap, 1, 3, &t2, &p2, &v2, &h2);                    /* a tampa abre e fecha */
    CdStreamState e3 = CdStreamTeste(buf, cap, CD_STREAM_TENTATIVAS, 0, &t3, &p3, &v3, &h3); /* desiste */
    bool ok = e0 == CD_STREAM_COMPLETED && t0 == 1 && e1 == CD_STREAM_COMPLETED && t1 == 3 && h1 == h0 && e2 == CD_STREAM_COMPLETED && v2 &&
              p2 == 1 && t2 == 2 && h2 == h0 && e3 == CD_STREAM_ERROR && t3 == CD_STREAM_TENTATIVAS && !v0 && !v1;
    printf(ok ? "PS1ENGINE:CDSTREAMTEST OK em segundo plano: 2 falhas leu na tentativa %d (bytes iguais); a tampa abriu e a leitura voltou "
                "na tentativa %d; %d falhas: desistiu\n"
              : "PS1ENGINE:CDSTREAMTEST FAIL normal %d/%d, 2 falhas %d/%d h%d, tampa %d/%d/%d viu %d h%d, desiste %d/%d\n",
           ok ? t1 : (int)e0, ok ? t2 : t0, ok ? CD_STREAM_TENTATIVAS : (int)e1, t1, (int)(h1 == h0), (int)e2, t2, p2, (int)v2, (int)(h2 == h0),
           (int)e3, t3);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
/* PADSOLTOTEST: ligado -> 29 quadros sem ele não pausa -> o 30º pausa -> volta e despausa; sem nunca ter ligado, não pausa */
static void Ps1_PadSoltoSelfTest(void) {
    bool v = s_pad_visto, s = s_pad_solto;
    uint32_t q = s_pad_sem;
    s_pad_visto = s_pad_solto = false;
    s_pad_sem = 0;
    bool nunca = false;
    for (int i = 0; i < 60; i++) nunca |= PadSolto_Atualiza(false, 1);
    PadSolto_Atualiza(true, 1);
    bool cedo = false;
    for (uint32_t i = 0; i < PAD_SOLTO_QUADROS - 1u; i++) cedo |= PadSolto_Atualiza(false, 1);
    bool pausou = PadSolto_Atualiza(false, 1);
    bool volta = !PadSolto_Atualiza(true, 1);
    bool dois = PadSolto_Atualiza(false, 2u * PAD_SOLTO_QUADROS); /* um passo longo (2 vblanks por quadro) também conta */
    s_pad_visto = v;
    s_pad_solto = s;
    s_pad_sem = q;
    bool ok = !nunca && !cedo && pausou && volta && dois;
    printf(ok ? "PS1ENGINE:PADSOLTOTEST OK o controle solto por %u quadros pausa o jogo e o aviso aparece; volta e segue\n"
              : "PS1ENGINE:PADSOLTOTEST FAIL nunca=%u cedo=%d pausou=%d volta=%d dois=%d\n",
           ok ? (unsigned)PAD_SOLTO_QUADROS : (unsigned)nunca, (int)cedo, (int)pausou, (int)volta, (int)dois);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * Autoteste de vida, zonas de perigo e inimigos (DT-75), sem tela: as contas que o jogo faz a cada quadro.
 *   LIFETEST: golpe tira vida e liga a reação; outro golpe dentro de 1 s é ignorado; vida a zero = morte e,
 *             2,5 s depois, "Fim de jogo"; carregar um save devolve a vida.
 *   HAZARDTEST: 1 s dentro de uma zona de 20/s tira exatamente 20; fora dela, nada.
 *   ENEMYTEST: um inimigo a 6 m vê o jogador, chega perto e ataca (a vida cai); 4 tiros o matam.
 */
/*
 * SPAWNTEST (item 48d): as regras de spawn numa sala de teste com 2 entradas do mesmo inimigo:
 *   A: 2 ao mesmo tempo, 3 no total, ao entrar, espera de 1 s, "uma vez só" (bit 5);
 *   B: 1 ao mesmo tempo, sem fim, quando o jogador chega a 3 m.
 * Ao entrar nascem os 2 de A; matando um, o 3º só nasce depois de 1 s; mortos os 3, A acaba e o bit 5 liga; B só nasce
 * com o jogador perto; entrando de novo, A não volta (o bit) e, com os bits zerados (jogo novo), volta.
 */
static void Ps1_SpawnSelfTest(const CharModel *enemy) {
    static RoomEnemy ents[2];
    memset(ents, 0, sizeof(ents));
    ents[0].character = enemy->name;
    ents[0].position.vz = 8 * 1024;
    ents[0].facing_z = 4096;
    ents[0].max_alive = 2;
    ents[0].total = 3;
    ents[0].once_bit = 5;
    ents[0].cooldown_ms = 1000;
    ents[1].character = enemy->name;
    ents[1].position.vx = 20 * 1024;
    ents[1].facing_z = 4096;
    ents[1].max_alive = 1;
    ents[1].total = 0;
    ents[1].near = 1;
    ents[1].near_dm = 30;
    ents[1].once_bit = 0xFF;
    RoomDefinition room;
    memset(&room, 0, sizeof(room));
    room.enemy_count = 2;
    room.enemies = ents;
    Combat_Init(100);
    Combat_SetSpawnBits(NULL);
    Combat_EnterRoom(&room);
    uint32_t s, k, a, sb, kb, ab;
    Combat_SpawnCounts(0, &s, &k, &a);
    Combat_SpawnCounts(1, &sb, &kb, &ab);
    bool entrou = s == 2 && a == 2 && sb == 0;
    /* o jogador longe (z = -30 m): mata um de A; antes de 1 s não nasce outro, depois nasce o 3º */
    Combat_DebugKillEnemy(0);
    Combat_Update(&room, 0, 0, -30 * 1024, 0, 4096, false, 1, 60);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool espera = s == 2 && k == 1 && a == 1;
    for (int f = 0; f < 70; f++) Combat_Update(&room, 0, 0, -30 * 1024, 0, 4096, false, 1, 60);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool terceiro = s == 3 && a == 2;
    /* mata os vivos de A: acaba e liga o bit 5 */
    for (uint32_t i = 0; i < Combat_EnemyCount(); i++) {
        const Enemy *e = Combat_GetEnemy(i);
        if (e && e->state != ENEMY_DEAD && e->x < 10 * 1024) Combat_DebugKillEnemy(i);
    }
    Combat_Update(&room, 0, 0, -30 * 1024, 0, 4096, false, 1, 60);
    uint32_t bits[COMBAT_SPAWN_WORDS];
    Combat_SpawnBits(bits);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool acabou = k == 3 && a == 0 && (bits[0] & (1u << 5)) != 0;
    /* B: longe não nasce; a 2 m dele nasce */
    Combat_SpawnCounts(1, &sb, &kb, &ab);
    bool longe = sb == 0;
    Combat_Update(&room, 18 * 1024, 0, 0, 0, 4096, false, 1, 60);
    Combat_SpawnCounts(1, &sb, &kb, &ab);
    bool perto = sb == 1 && ab == 1;
    /* entrando de novo: A não volta; com os bits zerados, volta */
    Combat_EnterRoom(&room);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool nao_volta = s == 0 && a == 0;
    Combat_SetSpawnBits(NULL);
    Combat_EnterRoom(&room);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool volta = s == 2 && a == 2;
    /* a flag dos scripts: com a 7 desligada, A não nasce ao entrar; ligada, nasce no quadro seguinte; e o "só sem a
     * flag" (0x80 | 7) com ela ligada não nasce */
    uint32_t flags_antes = Script_Flags();
    Script_SetFlags(0);
    ents[0].flag = 7;
    Combat_SetSpawnBits(NULL);
    Combat_EnterRoom(&room);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool sem_flag = s == 0;
    Script_SetFlags(1u << 6);
    Combat_Update(&room, 0, 0, -30 * 1024, 0, 4096, false, 1, 60);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool com_flag = s == 1 && a == 1;
    ents[0].flag = 0x80u | 7u;
    Combat_EnterRoom(&room);
    Combat_SpawnCounts(0, &s, &k, &a);
    bool negada = s == 0;
    ents[0].flag = 0;
    Script_SetFlags(flags_antes);
    bool ok = entrou && espera && terceiro && acabou && longe && perto && nao_volta && volta && sem_flag && com_flag && negada;
    printf(ok ? "PS1ENGINE:SPAWNTEST OK 2 ao entrar, o 3o depois da espera, o bit do 'uma vez so' ligado e lembrado, a proximidade de 3 m, a flag dos scripts (sem ela nao nasce, ligada nasce, a negada nao)\n"
              : "PS1ENGINE:SPAWNTEST FAIL entrou=%d espera=%d terceiro=%d acabou=%d longe=%d perto=%d nao_volta=%d volta=%d sem_flag=%d com_flag=%d negada=%d\n",
           (int)entrou, (int)espera, (int)terceiro, (int)acabou, (int)longe, (int)perto, (int)nao_volta, (int)volta, (int)sem_flag, (int)com_flag, (int)negada);
    Combat_SetSpawnBits(NULL);
    Combat_Init(100); /* (a sala de teste sai no Combat_EnterRoom da sala de verdade) */
}

static void Ps1_WeaponSelfTest(void) {
    uint32_t keep = Interaction_Items();
    static uint16_t inv[INVENTORY_ITEMS];
    Inventory_Get(inv);
    Interaction_SetItems(0);
    Inventory_Clear();
    bool sem = !Weapon_ReadyFor(15u) && Weapon_ReadyFor(0u);
    Interaction_SetItems(1u << 14);
    bool com = Weapon_ReadyFor(15u);
    Inventory_Add(16u, 2u);
    Interaction_SetItems(Interaction_Items() | (1u << 15));
    bool t1 = Weapon_SpendFrom(16u), t2 = Weapon_SpendFrom(16u), t3 = !Weapon_SpendFrom(16u);
    bool acabou = !Interaction_Has(16u) && Inventory_Count(16u) == 0u;
    bool sem_fim = Weapon_SpendFrom(0u);
    Interaction_SetItems(keep);
    Inventory_Set(inv);
    bool ok = sem && com && t1 && t2 && t3 && acabou && sem_fim;
    printf(ok ? "PS1ENGINE:WEAPONTEST OK sem o item nao mira, com ele sim; 2 balas = 2 tiros e o 3o nao sai; acabou, o item some\n"
              : "PS1ENGINE:WEAPONTEST FAIL sem=%d com=%d t1=%d t2=%d t3=%d acabou=%d sem_fim=%d\n",
           (int)sem, (int)com, (int)t1, (int)t2, (int)t3, (int)acabou, (int)sem_fim);
}

static void Ps1_CombatSelfTest(void) {
    Combat_Init(100);
    bool ok = Combat_DamagePlayer(30, true) && Combat_PlayerHealth() == 70 && Combat_PlayerReacting();
    ok = ok && !Combat_DamagePlayer(30, true) && Combat_PlayerHealth() == 70; /* invulnerável por 1 s */
    Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 60, 60);                      /* passa 1 s */
    ok = ok && !Combat_PlayerReacting() && Combat_DamagePlayer(80, true) && Combat_PlayerDead() && Combat_PlayerHealth() == 0;
    ok = ok && !Combat_GameOver();
    Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 60, 60);
    Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 60, 60);
    Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 60, 60);
    ok = ok && Combat_GameOver();
    Combat_SetPlayerHealth(55);
    ok = ok && !Combat_PlayerDead() && Combat_PlayerHealth() == 55;
    printf(ok ? "PS1ENGINE:LIFETEST OK\n" : "PS1ENGINE:LIFETEST FAIL vida=%d\n", (int)Combat_PlayerHealth());

    static const RoomHazard fire = { { { -512, -1024, -512, 0 }, { 512, 0, 512, 0 } }, 20, HAZARD_FOGO, 0 };
    RoomDefinition room;
    memset(&room, 0, sizeof(room));
    room.hazard_count = 1;
    room.hazards = &fire;
    Combat_Init(100);
    int32_t taken = 0;
    for (int i = 0; i < 60; i++) taken += Combat_ApplyHazards(&room, 0, 0, 0, 1, 60); /* 1 s, quadro a quadro */
    int32_t outside = Combat_ApplyHazards(&room, 2048, 0, 0, 60, 60);
    bool hz_ok = taken == 20 && Combat_PlayerHealth() == 80 && outside == 0;
    printf(hz_ok ? "PS1ENGINE:HAZARDTEST OK tirou=%d em 1 s\n" : "PS1ENGINE:HAZARDTEST FAIL tirou=%d fora=%d\n", (int)taken, (int)outside);

    {
        /* TALKTEST: a regra da conversa. Para frente + pular seguros: travado com a mensagem aberta e depois de fechar,
         * até soltar; soltos, o próximo aperto anda. O analógico (só o lado) também segura a trava. */
        GameInput segura, solto, analogico;
        memset(&segura, 0, sizeof(segura));
        memset(&solto, 0, sizeof(solto));
        memset(&analogico, 0, sizeof(analogico));
        segura.forward = 4096;
        segura.move = 1;
        segura.held = 1u << ACT_PULAR;
        analogico.side = -2000;
        bool lock_antes = s_talk_lock;
        s_talk_lock = false;
        bool aberta = TalkFrozen(true, &segura);
        bool fechada_segurando = TalkFrozen(false, &segura);
        bool soltou = !TalkFrozen(false, &solto);
        bool anda_depois = !TalkFrozen(false, &segura);
        bool sem_conversa = !TalkFrozen(false, &segura);
        TalkFrozen(true, &solto);
        bool analogico_trava = TalkFrozen(false, &analogico);
        bool analogico_solta = !TalkFrozen(false, &solto);
        s_talk_lock = lock_antes;
        bool talk_ok = aberta && fechada_segurando && soltou && anda_depois && sem_conversa && analogico_trava && analogico_solta;
        printf(talk_ok ? "PS1ENGINE:TALKTEST OK parado na mensagem e travado depois dela ate soltar (direcional, pulo e analogico)\n"
                       : "PS1ENGINE:TALKTEST FAIL aberta=%d fechada_segurando=%d soltou=%d anda_depois=%d sem_conversa=%d analogico=%d/%d\n",
               aberta, fechada_segurando, soltou, anda_depois, sem_conversa, analogico_trava, analogico_solta);
    }

    const CharModel *enemy = NULL;
    for (uint32_t i = 0; i < g_CharacterCount && !enemy; i++) {
        if (g_Characters[i].profile.role == CHAR_ROLE_INIMIGO) enemy = &g_Characters[i];
    }
    if (!enemy) {
        printf("PS1ENGINE:ENEMYTEST SKIP nenhum inimigo em characters_data.c\n");
        printf("PS1ENGINE:SPAWNTEST SKIP nenhum inimigo em characters_data.c\n");
        Combat_Init(100);
        return;
    }
    Combat_Init(100);
    /* a lanterna acesa no teste (o jogo começa com ela pelo roteiro; a IA pode depender dela, D1/E1: o Otis no escuro
     * só percebe a 4 m) */
    Combat_SetFlashlight(1);
    /* inimigo 6 m à frente do jogador, olhando para o outro lado */
    int idx = Combat_SpawnEnemy(enemy, 0, 0, 6 * 1024, 0, 4096);
    uint32_t vbl = 0;
    while (Combat_PlayerHealth() == 100 && vbl < 600) {
        Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
        vbl++;
    }
    const Enemy *e = Combat_GetEnemy((uint32_t)idx);
    int32_t hp_after = Combat_PlayerHealth();
    bool attacked = idx >= 0 && hp_after < 100;
    Combat_Init(100);
    idx = Combat_SpawnEnemy(enemy, 0, 0, 5 * 1024, 0, -4096);
    int shots = 0;
    int32_t total = 0, before_last = 0; /* Bloco 1: o dano de cada tiro é o da zona que ele pegou */
    e = Combat_GetEnemy((uint32_t)idx);
    while (e && e->state != ENEMY_DEAD && shots < 20) {
        Combat_Shoot(0, 0, 0, 0, 4096);
        shots++;
        before_last = total;
        total += Combat_ZoneDamage(Combat_LastHitZone(), COMBAT_SHOT_DAMAGE);
        for (int i = 0; i < 30; i++) Combat_Update(NULL, 0, 0, -20 * 1024, 0, 4096, false, 1, 60); /* jogador longe */
    }
    int32_t hp = enemy->profile.health;
    /* morreu no tiro em que o dano somado passou da vida (nem antes, nem depois) */
    bool killed = e && e->state == ENEMY_DEAD && before_last < hp && total >= hp;
    /* o inimigo que não morre a tiro (o Otis do Hollow Creek, 25/10): os 20 tiros tiram o dano somado e ele fica de pé */
    if (total < hp && shots == 20) killed = e && e->state != ENEMY_DEAD && e->health == hp - total;
    printf(attacked && killed ? "PS1ENGINE:ENEMYTEST OK inimigo=%s ataque em %u quadros vida=%d tiros=%d\n"
                              : "PS1ENGINE:ENEMYTEST FAIL inimigo=%s quadros=%u vida=%d tiros=%d\n",
           enemy->name, (unsigned)vbl, (int)hp_after, shots);
    /* Q5 (28/11/2026): o corpo que some: o morto do teste fica o tempo do game_flow, escurece em 1 s e sai; a vaga dele é
     * a do próximo spawn (antes só voltava com todas cheias) */
    if (!g_GameFlow.corpo_some_s) {
        printf("PS1ENGINE:CORPOTEST SKIP o jogo deixa o corpo (corpoSomeSegundos 0)\n");
    } else if (!e || e->state != ENEMY_DEAD) {
        printf("PS1ENGINE:CORPOTEST SKIP o inimigo do teste nao morre a tiro\n");
    } else {
        uint32_t ate = (uint32_t)g_GameFlow.corpo_some_s * 60u, q = 0;
        bool antes = false, escurecendo = false;
        for (; q < ate + 90u && !e->sumiu; q++) {
            Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60); /* o jogador perto: longe (P28), o tempo do corpo para */
            if (q + 30u < ate) antes = antes || e->burn != 0;          /* no tempo dele, o corpo fica como está */
            if (e->burn > 0 && e->burn < 255) escurecendo = true;     /* e escurece aos poucos */
        }
        uint32_t n0 = Combat_EnemyCount();
        bool sumiu = e->sumiu != 0; /* antes do spawn, que zera a vaga */
        int novo = Combat_SpawnEnemy(enemy, 0, 0, 5 * 1024, 0, -4096);
        bool ok = sumiu && !antes && escurecendo && novo == idx && Combat_EnemyCount() == n0;
        printf("PS1ENGINE:CORPOTEST %s o corpo sumiu em %u quadros (%u s + 1 s de escurecer; escuro antes=%d, aos poucos=%d); a vaga %d voltou no spawn (%d)\n",
               ok ? "OK" : "FAIL", (unsigned)q, (unsigned)g_GameFlow.corpo_some_s, (int)antes, (int)escurecendo, idx, novo);
    }
    Combat_Init(100);
    Ps1_SpawnSelfTest(enemy);
    Combat_SetFlashlight(0); /* como no boot: o Novo jogo põe a do roteiro */
}

/*
 * AIVMTEST: cada programa de IA (ia/<nome>.ps1ia) roda no PS1 com as mesmas sensações que o Studio usou
 * (AiCompiler.CheckSenses: o jogador chega de 20 m a 0,5 m e volta, dá a volta, some da vista, a vida cai) e cada
 * quadro tem de decidir igual ao AiCompiler.Tick: estado, movimento, correr, olhar, atacar, girar, clipe, som e sinal.
 * O esperado do programa i começa em g_AiCheckExpect[i * g_AiCheckCount] (DT-405: antes só o primeiro era conferido).
 * AISCRIPTTEST: o personagem de cada programa na sala de verdade (navegação, colisão): ataca o jogador e, com a vida
 * baixa (se o script tiver um estado "fugir"), entra nele e se afasta. Um programa que no Studio nunca ataca (um
 * bicho que só foge, por exemplo) diz SKIP: não há ataque para conferir.
 */
static bool Ps1_AiVmCheck(uint32_t pi) {
    const AiProgram *p = &g_AiPrograms[pi];
    const AiCheckStep *esperado = &g_AiCheckExpect[pi * g_AiCheckCount];
    AiMem m;
    Ai_Reset(p, &m);
    uint32_t st_ms = 0, states_seen = 0, ops = 0;
    int bad = -1;
    for (uint32_t i = 0; i < g_AiCheckCount; i++) {
        AiSense s = g_AiCheckSense[i];
        s.state_ms = (int32_t)st_ms;
        AiIntent it;
        ops += Ai_Tick(p, &m, &s, &it);
        st_ms = m.changed ? 0u : st_ms + 100u;
        states_seen |= 1u << m.state;
        const AiCheckStep *x = &esperado[i];
        if (m.state != (uint32_t)x->state || it.move != x->move || it.run != x->run || it.look != x->look ||
            it.attack != x->attack || it.turn != x->turn || it.anim != x->anim || it.sound != x->sound || it.signal != x->signal ||
            it.alert != x->alert || it.stalk != x->stalk || it.vagas != x->vagas) {
            bad = (int)i;
            printf("PS1ENGINE:AIVMTEST %s quadro %d: PS1 estado=%u mov=%d corre=%d ataca=%d gira=%d x Studio estado=%d mov=%d corre=%d ataca=%d gira=%d\n",
                   p->character, (int)i, (unsigned)m.state, (int)it.move, (int)it.run, (int)it.attack, (int)it.turn, (int)x->state,
                   (int)x->move, (int)x->run, (int)x->attack, (int)x->turn);
            break;
        }
    }
    uint32_t visited = 0;
    for (uint32_t b = 0; b < 16; b++) visited += (states_seen >> b) & 1u;
    printf(bad < 0 ? "PS1ENGINE:AIVMTEST OK %s: %u quadros iguais ao Studio, %u de %u estados visitados, %u instrucoes\n"
                   : "PS1ENGINE:AIVMTEST FAIL %s: diferente no quadro %d\n",
           p->character, bad < 0 ? (unsigned)g_AiCheckCount : (unsigned)bad, (unsigned)visited, (unsigned)p->state_count, (unsigned)ops);
    return bad < 0;
}

static void Ps1_AiScriptCheck(uint32_t pi) {
    const AiProgram *p = &g_AiPrograms[pi];
    const AiCheckStep *esperado = &g_AiCheckExpect[pi * g_AiCheckCount];
    bool ataca = false;
    for (uint32_t i = 0; i < g_AiCheckCount; i++) ataca |= esperado[i].attack != 0;
    if (!ataca) {
        printf("PS1ENGINE:AISCRIPTTEST SKIP %s: o script nunca ataca no roteiro do Studio\n", p->character);
        return;
    }
    const CharModel *model = Character_Find(p->character);
    if (!model) {
        printf("PS1ENGINE:AISCRIPTTEST FAIL o personagem '%s' do script nao existe em characters_data.c\n", p->character);
        return;
    }
    int flee_state = -1;
    for (int k = 0; k < p->state_count; k++) {
        if (strcmp(p->state_names[k], "fugir") == 0) flee_state = k;
    }
    Combat_Init(100);
    /* a 4 m, olhando o jogador parado: a 6 m (antes) um script que só ataca "perto" (o corvo do Farol: "ve e distancia
     * < 6m") circulava sem nunca chegar a ver o jogador mais perto que isso (DT-405) */
    int idx = Combat_SpawnEnemy(model, 0, 0, 4 * 1024, 0, -4096);
    const Enemy *e = Combat_GetEnemy((uint32_t)idx);
    uint32_t vbl = 0;
    while (e && Combat_PlayerHealth() == 100 && vbl < 900) {
        Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
        vbl++;
    }
    bool attacked = e && Combat_PlayerHealth() < 100 && e->ai == p;
    bool fled = true;
    int32_t d0 = 0, d1 = 0;
    if (attacked && flee_state >= 0) {
        Combat_SetPlayerHealth(100);
        while (e->state == ENEMY_ATTACK || e->state == ENEMY_HIT) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
        Combat_DebugSetEnemyHealth((uint32_t)idx, 1);
        d0 = (int32_t)Combat_Isqrt((uint32_t)(e->x * e->x + e->z * e->z));
        for (int f = 0; f < 60; f++) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
        d1 = (int32_t)Combat_Isqrt((uint32_t)(e->x * e->x + e->z * e->z));
        fled = e->ai_mem.state == (uint8_t)flee_state && d1 > d0 + 1024;
    }
    if (attacked && fled) {
        printf("PS1ENGINE:AISCRIPTTEST OK %s pelo script: atacou em %u quadros%s (de %d para %d unidades)\n", p->character,
               (unsigned)vbl, flee_state >= 0 ? ", ferido fugiu" : "", (int)d0, (int)d1);
    } else {
        printf("PS1ENGINE:AISCRIPTTEST FAIL %s: atacou=%d em %u quadros, fugiu=%d (de %d para %d unidades)\n", p->character,
               (int)attacked, (unsigned)vbl, (int)fled, (int)d0, (int)d1);
    }
    Combat_Init(100);
}

static void Ps1_AiSelfTest(void) {
    if (g_AiProgramCount == 0 || g_AiCheckCount == 0) {
        printf("PS1ENGINE:AIVMTEST SKIP o projeto nao tem IA por script (ia/)\n");
        printf("PS1ENGINE:AISCRIPTTEST SKIP o projeto nao tem IA por script (ia/)\n");
        return;
    }
    for (uint32_t pi = 0; pi < g_AiProgramCount; pi++) {
        if (Ps1_AiVmCheck(pi)) Ps1_AiScriptCheck(pi);
        else printf("PS1ENGINE:AISCRIPTTEST FAIL %s: a VM ja diverge do Studio\n", g_AiPrograms[pi].character);
    }
}

#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)
/* 28/10 e 29/10: uma área só para os autotestes que não rodam ao mesmo tempo (o DIARIOTEST lê o diário de volta nela,
 * 6,8 KB; o HUDTEST usa 8 KB como pool; o IMPACTTEST, os 16 KB como a tabela de ordem): a pilha do build de teste é justa */
/* 04/12: a área comum (selftest_area.h, no character.c), a mesma do retorno da VRAM e da OT dos outros autotestes */
#define s_teste_area g_SelfTestArea
_Static_assert(sizeof(g_SelfTestArea) == OT_LENGTH * sizeof(uint32_t), "a area comum tem o tamanho da OT");
#endif /* #if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC) */

#if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC)
/*
 * SKYTEST (N1, 11/11/2026): o céu da sala. Uma sala de teste com o céu ligado (o alto 4,6,12; 64 estrelas) e a câmera
 * reta: o horizonte fica no meio da tela (a 1 pixel), saem as 2 faixas do degradê, o pé da faixa de baixo é a cor de
 * fundo (a da neblina) e as estrelas aparecem só acima do horizonte, as mesmas a cada desenho. A câmera olhando 20 graus
 * para baixo sobe o horizonte; 20 graus para cima, desce. Com chuva na sala, o degradê fica e as estrelas não. A sala sem
 * céu não desenha nada.
 */
static void __attribute__((noinline, optimize("Os"))) Ps1_SkySelfTest(void) {
    /* a sala de teste, a tabela e as primitivas na área dos autotestes (o build de teste tem a pilha justa) */
    _Static_assert(sizeof(RoomDefinition) + 16 + 96 * sizeof(TILE) + 4 * sizeof(POLY_G4) <= sizeof(s_teste_area), "o SKYTEST cabe na area dos autotestes");
    RoomDefinition *salap = (RoomDefinition *)s_teste_area;
    uint32_t *ot = (uint32_t *)((uint8_t *)s_teste_area + ((sizeof(RoomDefinition) + 3u) & ~3u));
    uint8_t *pool = (uint8_t *)(ot + 4);
    const uint32_t pool_size = 96 * sizeof(TILE) + 4 * sizeof(POLY_G4);
#define sala (*salap)
    memset(&sala, 0, sizeof(sala));
    sala.sky_top = 0x01040610u;
    sala.sky_stars = 64;
    sala.sky_bright = 200;
    sala.sky_seed = 7;
    MATRIX reta = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 0, 0, 0 } };
    int32_t c = icos(228), s = isin(228); /* 20 graus */
    MATRIX baixo = { { { 4096, 0, 0 }, { 0, (int16_t)c, (int16_t)-s }, { 0, (int16_t)s, (int16_t)c } }, { 0, 0, 0 } };
    MATRIX cima = { { { 4096, 0, 0 }, { 0, (int16_t)c, (int16_t)s }, { 0, (int16_t)-s, (int16_t)c } }, { 0, 0, 0 } };
    uint32_t off = 0;
    ClearOTagR(ot, 4);
    uint32_t n1 = RoomRender_DrawSky(&sala, &reta, ot, 4, pool, &off, pool_size);
    uint32_t faixas = RoomRender_SkyDrawn(), estrelas = RoomRender_SkyStarsDrawn();
    int32_t hz = RoomRender_SkyHorizon();
    /* a faixa de baixo é a última posta (o degradê vai por cima das estrelas na lista): o pé dela na cor de fundo */
    const POLY_G4 *pe = (const POLY_G4 *)(pool + off - 2 * sizeof(POLY_G4));
    uint8_t fr, fg, fb;
    Atmosphere_GetClearColor(&fr, &fg, &fb);
    bool pe_ok = pe->r2 == fr && pe->g2 == fg && pe->b2 == fb;
    /* todas as estrelas acima do horizonte */
    uint32_t acima = 0;
    for (uint32_t i = 0; i < estrelas; i++) {
        const TILE *t = (const TILE *)(pool + i * sizeof(TILE));
        if (t->y0 < hz - 1) acima++;
    }
    off = 0;
    ClearOTagR(ot, 4);
    uint32_t n2 = RoomRender_DrawSky(&sala, &reta, ot, 4, pool, &off, pool_size);
    off = 0;
    ClearOTagR(ot, 4);
    RoomRender_DrawSky(&sala, &baixo, ot, 4, pool, &off, pool_size);
    int32_t hz_baixo = RoomRender_SkyHorizon();
    off = 0;
    ClearOTagR(ot, 4);
    RoomRender_DrawSky(&sala, &cima, ot, 4, pool, &off, pool_size);
    int32_t hz_cima = RoomRender_SkyHorizon();
    sala.weather_kind = 1;
    off = 0;
    ClearOTagR(ot, 4);
    RoomRender_DrawSky(&sala, &reta, ot, 4, pool, &off, pool_size);
    uint32_t chuva_faixas = RoomRender_SkyDrawn(), chuva_estrelas = RoomRender_SkyStarsDrawn();
    sala.weather_kind = 0;
    sala.sky_top = 0;
    off = 0;
    ClearOTagR(ot, 4);
    uint32_t sem = RoomRender_DrawSky(&sala, &reta, ot, 4, pool, &off, pool_size);
    int32_t meio = SCREEN_H / 2;
    bool ok = hz >= meio - 1 && hz <= meio + 1 && faixas == 2 && pe_ok && estrelas > 0 && acima == estrelas && n1 == n2 &&
              hz_baixo < meio - 20 && hz_cima > meio + 20 && chuva_faixas == 2 && chuva_estrelas == 0 && sem == 0 && off == 0;
    printf(ok ? "PS1ENGINE:SKYTEST OK horizonte em y=%d (reta), %d (20 graus para baixo), %d (para cima); 2 faixas, o pe na cor da neblina; %u estrelas acima do horizonte, com chuva 0; sem ceu nada\n"
              : "PS1ENGINE:SKYTEST FAIL horizonte %d/%d/%d faixas=%u pe=%d estrelas=%u acima=%u repete=%u/%u chuva=%u/%u sem=%u\n",
           (int)hz, (int)hz_baixo, (int)hz_cima, ok ? (unsigned)estrelas : (unsigned)faixas, ok ? 0 : (int)pe_ok, (unsigned)estrelas,
           (unsigned)acima, (unsigned)n1, (unsigned)n2, (unsigned)chuva_faixas, (unsigned)chuva_estrelas, (unsigned)sem);
#undef sala
}
#endif /* #if defined(PS1_SELFTEST_GAMEPLAY) || defined(PS1_SELFTEST_MC) */

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * INPUTTEST: o mapa de controles do projeto (controls_data.c) no PS1 dá o mesmo resultado que o Studio calculou
 * (GameControls.Resolve) para cada caso: ações apertadas, frente/lado/giro, correr/mirar/atirar/andar e a animação.
 */
static void Ps1_InputSelfTest(void) {
    uint32_t bad = 0, first_bad = 0;
    for (uint32_t i = 0; i < g_InputTestCaseCount; i++) {
        const InputTestCase *t = &g_InputTestCases[i];
        PADTYPE pad;
        memset(&pad, 0, sizeof(pad));
        pad.stat = 0;
        pad.type = t->type;
        pad.btn = t->btn;
        pad.rs_x = t->rs_x;
        pad.rs_y = t->rs_y;
        pad.ls_x = t->ls_x;
        pad.ls_y = t->ls_y;
        GameInput in;
        memset(&in, 0, sizeof(in));
        Input_Update(&in, &pad);
        uint8_t flags = (uint8_t)((in.run ? 1 : 0) | (in.aim ? 2 : 0) | (in.fire ? 4 : 0) | (in.move ? 8 : 0));
        int clip = WantedClip(in.move, in.run, in.aim, in.fire);
        bool ok = in.held == t->held && in.forward == t->forward && in.side == t->side && in.turn == t->turn &&
                  flags == t->flags && clip == t->clip && in.pressed == in.held;
        if (!ok && bad++ == 0) first_bad = i;
    }
    /* sem controle (stat != 0): nada apertado */
    PADTYPE none;
    memset(&none, 0, sizeof(none));
    none.stat = 0xFF;
    none.btn = 0;
    GameInput in;
    memset(&in, 0, sizeof(in));
    Input_Update(&in, &none);
    if (in.held != 0 || in.connected) bad++;
    if (bad == 0) {
        printf("PS1ENGINE:INPUTTEST OK casos=%u analogico=%s\n", (unsigned)g_InputTestCaseCount,
               g_Controls.analog_enabled ? "ligado" : "desligado");
    } else {
        printf("PS1ENGINE:INPUTTEST FAIL errados=%u primeiro=%u\n", (unsigned)bad, (unsigned)first_bad);
    }
}

/*
 * POISONTEST: veneno de 6 s com vida 50 tira exatamente 12 (2 por segundo) e acaba; com vida 5 para em 1 (o veneno
 * não mata); pisar no ácido envenena por 4 s; o golpe da aranha (perfil com veneno) envenena.
 */
static void Ps1_PoisonSelfTest(void) {
    Combat_Init(100);
    Combat_SetPlayerHealth(50);
    Combat_PoisonPlayer(6000);
    bool started = Combat_PlayerPoisoned();
    int32_t lost = 0;
    for (int i = 0; i < 6; i++) lost += Combat_UpdatePoison(1000);
    bool ok = started && lost == 12 && Combat_PlayerHealth() == 38 && !Combat_PlayerPoisoned();
    Combat_SetPlayerHealth(5);
    Combat_PoisonPlayer(6000);
    for (int i = 0; i < 6; i++) Combat_UpdatePoison(1000);
    bool floor_ok = Combat_PlayerHealth() == 1 && !Combat_PlayerDead();

    static const RoomHazard acid = { { { -512, -1024, -512, 0 }, { 512, 0, 512, 0 } }, 10, HAZARD_ACIDO, 0 };
    RoomDefinition room;
    memset(&room, 0, sizeof(room));
    room.hazard_count = 1;
    room.hazards = &acid;
    Combat_Init(100);
    Combat_ApplyHazards(&room, 0, 0, 0, 1, 60);
    bool acid_ok = Combat_PlayerPoisoned() && Combat_PoisonMs() == COMBAT_ACID_POISON_MS;

    /* o golpe de um inimigo com veneno no perfil envenena */
    const CharModel *venom = NULL;
    for (uint32_t i = 0; i < g_CharacterCount && !venom; i++) {
        if (g_Characters[i].profile.role == CHAR_ROLE_INIMIGO && g_Characters[i].profile.poison_ms > 0) venom = &g_Characters[i];
    }
    bool bite_ok = false;
    uint32_t vbl = 0;
    if (venom) {
        Combat_Init(100);
        Combat_SpawnEnemy(venom, 0, 0, 3 * 1024, 0, 4096);
        while (!Combat_PlayerPoisoned() && vbl < 900) {
            Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
            vbl++;
        }
        bite_ok = Combat_PlayerPoisoned() && Combat_PlayerHealth() < 100;
    }
    if (ok && floor_ok && acid_ok && !venom) {
        /* o jogo não tem inimigo venenoso: a mordida não tem o que testar (o resto do veneno, sim) */
        printf("PS1ENGINE:POISONTEST OK 6s tirou=%d piso=1 acido=%ums mordida=SKIP (nenhum inimigo com veneno neste jogo)\n", (int)lost,
               (unsigned)COMBAT_ACID_POISON_MS);
    } else if (ok && floor_ok && acid_ok && bite_ok) {
        printf("PS1ENGINE:POISONTEST OK 6s tirou=%d piso=1 acido=%ums mordida=%s em %u quadros\n", (int)lost,
               (unsigned)COMBAT_ACID_POISON_MS, venom->name, (unsigned)vbl);
    } else {
        printf("PS1ENGINE:POISONTEST FAIL tirou=%d piso=%d acido=%d mordida=%d (%s)\n", (int)lost, (int)floor_ok, (int)acid_ok,
               (int)bite_ok, venom ? venom->name : "nenhum inimigo com veneno");
    }
    Combat_Init(100);
}

/*
 * HUDTEST: as contas da barra de vida (estado pela vida, blocos acesos, quadro do retrato, corte do orbe, ritmo do
 * ECG), o rastro do dano (parado 350 ms, drena metade da vida cheia por segundo) e cada estilo desenhando num buffer
 * de teste sem passar do espaço (num buffer pequeno demais, nada entra e o espaço volta como estava).
 */
/* a área dos autotestes (s_teste_area, antes do bloco do PS1_SELFTEST_GAMEPLAY): o HUDTEST usa 8 KB dela como pool */
#define s_hud_test_pool ((uint8_t *)s_teste_area)
#define HUD_TEST_POOL_BYTES 8192u

static void Ps1_HudSelfTest(void) {
    int bad = 0;
#define CHECK(c) do { if (!(c)) { bad++; printf("PS1ENGINE:HUDTEST errado: %s\n", #c); } } while (0)
    CHECK(HUD_StateOf(100, 100, 0) == HUD_STATE_FINE && HUD_StateOf(60, 100, 0) == HUD_STATE_FINE);
    CHECK(HUD_StateOf(59, 100, 0) == HUD_STATE_CAUTION && HUD_StateOf(30, 100, 0) == HUD_STATE_CAUTION);
    CHECK(HUD_StateOf(29, 100, 0) == HUD_STATE_DANGER && HUD_StateOf(50, 100, 1) == HUD_STATE_POISON && HUD_StateOf(0, 100, 1) == HUD_STATE_DEAD);
    CHECK(HUD_SegmentsLit(0, 100) == 0 && HUD_SegmentsLit(1, 100) == 1 && HUD_SegmentsLit(50, 100) == 6 && HUD_SegmentsLit(99, 100) == 12);
    CHECK(HUD_FaceFrame(100, 100) == 0 && HUD_FaceFrame(75, 100) == 0 && HUD_FaceFrame(74, 100) == 1 && HUD_FaceFrame(40, 100) == 1);
    CHECK(HUD_FaceFrame(39, 100) == 2 && HUD_FaceFrame(1, 100) == 2 && HUD_FaceFrame(0, 100) == 3);
    CHECK(HUD_OrbFillTop(100, 100, 178, 222) == 178 && HUD_OrbFillTop(50, 100, 178, 222) == 200 && HUD_OrbFillTop(0, 100, 178, 222) == 222);
    CHECK(HUD_OrbFillTop(33, 100, 178, 222) == 208);
    CHECK(HUD_EcgPeriod(HUD_STATE_FINE) == 32 && HUD_EcgPeriod(HUD_STATE_DANGER) < 32 && HUD_EcgPeriod(HUD_STATE_POISON) > 32);

    PlayerStatus st;
    memset(&st, 0, sizeof(st));
    HUD_UpdateStatus(&st, 100, 100, 0, 0);
    HUD_UpdateStatus(&st, 70, 100, 0, 10); /* golpe */
    CHECK(st.hp_ghost_q8 == 100 * 256 && st.damage_flash_ms > 0);
    for (int i = 0; i < 30; i++) HUD_UpdateStatus(&st, 70, 100, 0, 10); /* 300 ms: o rastro ainda está parado */
    CHECK(st.hp_ghost_q8 == 100 * 256);
    for (int i = 0; i < 70; i++) HUD_UpdateStatus(&st, 70, 100, 0, 10); /* 1 s: já drenou até a vida */
    CHECK(st.hp_ghost_q8 == 70 * 256 && st.damage_flash_ms == 0);

    uint32_t prims[HUD_STYLE_COUNT];
    uint32_t ot[1];
    HUD_UpdateStatus(&st, 45, 100, 1, 16);
    for (int s = 0; s < HUD_STYLE_COUNT; s++) {
        ClearOTagR(ot, 1);
        uint32_t off = 0;
        prims[s] = HUD_DrawWith((HealthHudStyle)s, &st, ot, s_hud_test_pool, &off, HUD_TEST_POOL_BYTES);
        CHECK(prims[s] > 0 && off <= HUD_TEST_POOL_BYTES);
        uint32_t small = 0;
        CHECK(HUD_DrawWith((HealthHudStyle)s, &st, ot, s_hud_test_pool, &small, 64) == 0 && small == 0);
    }
#undef CHECK
    if (bad == 0) {
        printf("PS1ENGINE:HUDTEST OK estilos=%d primitivas ECG=%u BARRA=%u ROSTO=%u ORBE=%u inicial=%s\n", HUD_STYLE_COUNT,
               (unsigned)prims[0], (unsigned)prims[1], (unsigned)prims[2], (unsigned)prims[3], HUD_StyleName(HUD_GetStyle()));
    } else {
        printf("PS1ENGINE:HUDTEST FAIL errados=%d\n", bad);
    }
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * Autoteste dos personagens: o jogador existe, cada clipe tem poses e o tempo anda certo (um clipe em laço volta ao
 * quadro 0 depois de frame_count quadros; um sem laço para no último quadro).
 */
static void Ps1_CharacterSelfTest(void) {
    if (g_CharacterCount == 0) {
        printf("PS1ENGINE:CHARTEST SKIP nenhum personagem em characters/\n");
        return;
    }
    const CharModel *m = Character_Find("Jogador");
    if (!m) m = &g_Characters[0];
    CharInstance c;
    for (int k = 0; k < m->clip_count; k++) {
        const CharClip *cl = &m->clips[k];
        Character_Init(&c, m);
        Character_Play(&c, k, 1);
        /* exatamente frame_count quadros de animação em quadros de vídeo (60 Hz) */
        uint32_t vbl = (uint32_t)cl->frame_count * 60u / cl->fps;
        for (uint32_t i = 0; i < vbl; i++) Character_Advance(&c, 1, 60);
        bool ok = cl->loop ? (c.frame == 0 && !c.finished) : (c.finished && c.frame == cl->frame_count - 1);
        MATRIX pose;
        ok = ok && Character_PoseMatrix(&c, 0, &pose) && (pose.m[0][0] | pose.m[1][1] | pose.m[2][2]) != 0;
        if (!ok) {
            printf("PS1ENGINE:CHARTEST FAIL clipe=%s quadro=%u fim=%u\n", cl->name, (unsigned)c.frame, (unsigned)c.finished);
            return;
        }
    }
    /* poses compactas (DT-77): a matriz que o PS1 monta do quatérnio — numa pose guardada e no quadro do meio, que ele
     * interpola — comparada com a matriz original que o Studio calculou (30 quadros/s, sem compressão) */
    int rot_kept = 0, rot_mid = 0, pos_err = 0;
    for (int k = 0; k < 2 && g_CharPoseCheck[k].character != 255; k++) {
        const CharPoseCheck *pc = &g_CharPoseCheck[k];
        MATRIX got;
        Character_Require(&g_Characters[pc->character]); /* pode ser um inimigo: vem do CD */
        Character_PoseAt(&g_Characters[pc->character], pc->clip, pc->key, pc->part, pc->frac, &got);
        for (int r = 0; r < 3; r++) {
            for (int q = 0; q < 3; q++) {
                int d = got.m[r][q] - pc->expected.m[r][q];
                if (d < 0) d = -d;
                if (k == 0 && d > rot_kept) rot_kept = d;
                if (k == 1 && d > rot_mid) rot_mid = d;
            }
            int d = got.t[r] - pc->expected.t[r];
            if (d < 0) d = -d;
            if (d > pos_err) pos_err = d;
        }
    }
    /* guardada: só o arredondamento do quatérnio (até 3/4096); meio: a interpolação de 1/30 s (até 1,5%) */
    if (g_CharPoseCheck[0].character != 255 && (rot_kept > 3 || rot_mid > 64 || pos_err > 16)) {
        printf("PS1ENGINE:CHARTEST FAIL poses compactas: dif guardada=%d meio=%d posicao=%d\n", rot_kept, rot_mid, pos_err);
        return;
    }
    printf("PS1ENGINE:CHARTEST OK nome=%s pecas=%u clipes=%u tri=%u poses: guardada dif %d/4096, meio dif %d/4096, posicao %d\n", m->name, (unsigned)m->part_count,
           (unsigned)m->clip_count, (unsigned)Character_TriangleCount(m), rot_kept, rot_mid, pos_err);
}

/*
 * PALETATEST (item 53f, as variações de cor por faixa do editor de personagem): a cor de um triângulo de uma faixa com a
 * variação, pela mesma função do desenho (RoomRender_BandColor), contra a que o Studio calculou; e ela tem de mudar.
 */
static void Ps1_PaletteSelfTest(void) {
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        const CharModel *m = &g_Characters[i];
        const CharPaletteSet *ps = Character_PaletteSet(m);
        if (!ps || !ps->check) continue;
        const CharBandCheck *pc = ps->check;
        Character_Require(m); /* pode ser um inimigo: vem do CD */
        if (pc->part >= m->part_count || !m->parts[pc->part].tris || pc->tri >= m->parts[pc->part].tri_count) {
            printf("PS1ENGINE:PALETATEST FAIL %s: a peca %u ou o triangulo %u nao existe (ou nao foi lido do CD)\n", m->name, (unsigned)pc->part, (unsigned)pc->tri);
            return;
        }
        const RenderTri *t = &m->parts[pc->part].tris[pc->tri];
        uint8_t base[3], got[3];
        RoomRender_BandColor(t, NULL, base);
        RoomRender_BandColor(t, Character_Palette(m, pc->palette), got);
        int ok = got[0] == pc->r && got[1] == pc->g && got[2] == pc->b && (got[0] != base[0] || got[1] != base[1] || got[2] != base[2]);
        printf(ok ? "PS1ENGINE:PALETATEST OK %s: %u variacoes; a faixa %u do triangulo %u da peca %u vai de %u,%u,%u para %u,%u,%u (esperado %u,%u,%u)\n"
                  : "PS1ENGINE:PALETATEST FAIL %s: %u variacoes; a faixa %u do triangulo %u da peca %u vai de %u,%u,%u para %u,%u,%u (esperado %u,%u,%u)\n",
               m->name, (unsigned)ps->count, (unsigned)t->pad, (unsigned)pc->tri, (unsigned)pc->part, base[0], base[1], base[2], got[0], got[1], got[2],
               pc->r, pc->g, pc->b);
        return;
    }
    printf("PS1ENGINE:PALETATEST SKIP nenhum personagem com variacoes de cor por faixa (o editor de personagem, item 53f)\n");
}

/*
 * INIMIGOCORTEST (DT-232, a variação de cor escolhida para cada inimigo da sala): a mesma função do spawn_entry com a
 * roda (0: a base e as variações, voltando à base), a base (1), uma variação (k + 1) e um número além das que o modelo
 * tem (fica na última); e toda entrada das salas que escolheu uma variação aponta uma que o modelo dela tem.
 */
static void Ps1_EnemyPaletteSelfTest(void) {
    const CharModel *m = NULL;
    for (uint32_t i = 0; i < g_CharacterCount && !m; i++)
        if (Character_PaletteCount(&g_Characters[i]) > 0) m = &g_Characters[i];
    if (!m) {
        printf("PS1ENGINE:INIMIGOCORTEST SKIP nenhum personagem com variacoes de cor por faixa\n");
        return;
    }
    uint8_t n = Character_PaletteCount(m), next = 0;
    int ok = 1;
    for (uint32_t k = 0; k < n + 2u; k++)
        if (Combat_EnemyPalette(0, n, &next) != (uint8_t)(k % (n + 1u))) ok = 0;
    uint8_t base = Combat_EnemyPalette(1, n, NULL), ultima = Combat_EnemyPalette((uint8_t)(n + 1u), n, NULL);
    uint8_t alem = Combat_EnemyPalette(200, n, NULL);
    if (base != 0 || ultima != n || alem != n || Combat_EnemyPalette(2, 0, NULL) != 0) ok = 0;
    uint32_t escolhidas = 0, ruins = 0;
    for (uint32_t r = 0; r < g_WorldRoomCount; r++) {
        for (uint32_t e = 0; e < g_WorldRooms[r].enemy_count; e++) {
            const RoomEnemy *re = &g_WorldRooms[r].enemies[e];
            if (!re->palette) continue;
            escolhidas++;
            const CharModel *em = Character_Find(re->character);
            if (!em || re->palette - 1u > Character_PaletteCount(em)) ruins++;
        }
    }
    if (ruins) ok = 0;
    printf(ok ? "PS1ENGINE:INIMIGOCORTEST OK %s: %u variacoes; a roda volta a base, base=%u ultima=%u alem=%u; %u inimigos das salas com a cor escolhida\n"
              : "PS1ENGINE:INIMIGOCORTEST FAIL %s: %u variacoes; base=%u ultima=%u alem=%u; %u inimigos com a cor escolhida, %u com variacao que o modelo nao tem\n",
           m->name, (unsigned)n, (unsigned)base, (unsigned)ultima, (unsigned)alem, (unsigned)escolhidas, (unsigned)ruins);
}

/*
 * ROSTOTEST (DT-233, o rosto do PS1 com textura): a TIM do rosto lida do CD está na VRAM (a soma dos pixels lida de volta
 * da VRAM é a que o Studio calculou), os triângulos do rosto estão no fim da peça da cabeça, a expressão pelo nome e o U
 * de cada célula (cell_w x k), e uma expressão que não existe volta à neutra.
 */
static void Ps1_FaceSelfTest(void) {
    if (!&g_CharFaceCount || !g_CharFaces || g_CharFaceCount == 0) {
        printf("PS1ENGINE:ROSTOTEST SKIP nenhum personagem com o rosto com textura (o editor de personagem, DT-233)\n");
        return;
    }
    const CharFace *f = &g_CharFaces[0];
    const CharModel *m = &g_Characters[f->character];
    int lido = Character_Require(m) && Character_LoadFace(m);
    uint32_t soma = lido ? Character_FaceVramSum(m) : 0;
    const CharPart *cab = f->part < m->part_count ? &m->parts[f->part] : NULL;
    int tris = cab && cab->tris && f->tri_first < cab->tri_count ? (int)(cab->tri_count - f->tri_first) : 0;
    CharInstance c;
    Character_Init(&c, m);
    uint8_t ultima = (uint8_t)(f->cells - 1);
    Character_SetExpression(&c, ultima);
    uint8_t u = Character_FaceUOffset(&c);
    int achou = Character_FindExpression(m, f->names[ultima]) == ultima && Character_FindExpression(m, "nao existe") < 0;
    Character_SetExpression(&c, 200);
    /* 27/10: o rosto de um retrato tem 1 célula (parado); com expressões, 2 ou mais */
    int ok = lido && soma == f->pixel_sum && tris > 0 && u == ultima * f->cell_w && achou && c.face == 0 && f->cells >= 1;
    printf(ok ? "PS1ENGINE:ROSTOTEST OK %s: %u expressoes (a ultima '%s' em U+%u), %d triangulos do rosto na peca %u; a TIM na VRAM soma %u (esperado %u)\n"
              : "PS1ENGINE:ROSTOTEST FAIL %s: %u expressoes (a ultima '%s' em U+%u), %d triangulos do rosto na peca %u; a TIM na VRAM soma %u (esperado %u)\n",
           m->name, (unsigned)f->cells, f->names[ultima], (unsigned)u, tris, (unsigned)f->part, (unsigned)soma, (unsigned)f->pixel_sum);
}

/*
 * PELETEST (27/10, o corpo com textura): a TIM do corpo lida do CD está na VRAM (a soma dos pixels lida de volta é a que
 * o Studio calculou), as peças com textura têm a UV de todos os triângulos e o personagem desenhado na frente da câmera
 * põe triângulos com textura (POLY_FT3) na lista do quadro.
 */
static void Ps1_SkinSelfTest(void) {
    if (!&g_CharSkinCount || !g_CharSkins || g_CharSkinCount == 0) {
        printf("PS1ENGINE:PELETEST SKIP nenhum personagem com o corpo com textura\n");
        return;
    }
    const CharSkin *s = &g_CharSkins[0];
    const CharModel *m = &g_Characters[s->character];
    int lido = Character_Require(m) && Character_LoadSkin(m);
    uint32_t soma = lido ? Character_SkinVramSum(m) : 0;
    uint32_t pecas = 0, tris = 0;
    for (uint32_t p = 0; p < s->part_count && p < m->part_count; p++)
        if (s->uv[p]) {
            pecas++;
            tris += s->tex_tris[p] <= m->parts[p].tri_count ? s->tex_tris[p] : 0u;
        }
    int ok = lido && soma == s->pixel_sum && pecas > 0 && s->part_count == m->part_count;
    printf(ok ? "PS1ENGINE:PELETEST OK %s: %u de %u pecas com textura (~%u triangulos); a TIM na VRAM soma %u (esperado %u)\n"
              : "PS1ENGINE:PELETEST FAIL %s: %u de %u pecas com textura (~%u triangulos); a TIM na VRAM soma %u (esperado %u)\n",
           m->name, (unsigned)pecas, (unsigned)m->part_count, (unsigned)tris, (unsigned)soma, (unsigned)s->pixel_sum);
}

/*
 * PELEVARTEST (29/10, as variações da pele): a 1ª variação do jogo vai para a VRAM (a soma da pele lida de volta é a da
 * pele com a variação, que o Studio calculou), a volta pelo nome vazio deixa a soma de antes, e uma variação que não
 * existe não muda nada.
 */
static void Ps1_SkinPatchSelfTest(void) {
    if (!&g_CharSkinPatchCount || !g_CharSkinPatches || g_CharSkinPatchCount == 0) {
        printf("PS1ENGINE:PELEVARTEST SKIP nenhuma variacao da pele\n");
        return;
    }
    const CharSkinPatch *p = &g_CharSkinPatches[0];
    const CharModel *m = &g_Characters[p->character];
    int lido = Character_Require(m) && Character_LoadSkin(m);
    uint32_t antes = lido ? Character_SkinVramSum(m) : 0;
    int pos = lido && Character_SkinPatch(m, p->name);
    uint32_t com = pos ? Character_SkinVramSum(m) : 0;
    int nada = Character_SkinPatch(m, "nao existe esta");
    Character_SkinPatch(m, "");
    uint32_t volta = lido ? Character_SkinVramSum(m) : 0;
    int ok = pos && com == p->sum && com != antes && volta == antes && !nada;
    printf(ok ? "PS1ENGINE:PELEVARTEST OK %s '%s': %ux%u unidades em %d,%d; a pele soma %u com ela (esperado %u) e volta a %u\n"
              : "PS1ENGINE:PELEVARTEST FAIL %s '%s': %ux%u unidades em %d,%d; a pele soma %u com ela (esperado %u), antes %u, depois %u, a que nao existe=%d\n",
           m->name, p->name, (unsigned)p->w, (unsigned)p->h, (int)p->x, (int)p->y, (unsigned)com, (unsigned)p->sum,
           ok ? (unsigned)volta : (unsigned)antes, ok ? 0u : (unsigned)volta, nada);
}

/*
 * Autoteste da sala (capítulo 3 do viewport): carrega do CD o TMD da primeira sala e os das entidades (gerados
 * pelo WorldBuilder a partir da cena do viewport) e confere que a quantidade de triângulos lida bate com os dados.
 */
static void Ps1_RoomSelfTest(void) {
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    SceneArena *arena = SceneManager_GetActiveArena();
    if (!room) {
        printf("PS1ENGINE:ROOMTEST FAIL sem sala ativa\n");
        return;
    }
    int tris = RoomRender_Activate(room, arena->base_ptr, (uint32_t)arena->capacity);
    if (tris > 0) {
        printf("PS1ENGINE:ROOMTEST OK sala=%u %s tri=%d entidades=%u camera=%s\n", (unsigned)room->id,
               room->tmd_asset_name ? room->tmd_asset_name : "-", tris, (unsigned)RoomRender_EntityCount(),
               room->camera ? "sim" : "padrao");
    } else {
        printf("PS1ENGINE:ROOMTEST FAIL sala=%u tri=%d\n", (unsigned)room->id, tris);
    }
}

/*
 * CULLTEST: recorte pela câmera.
 *   - contas: esferas na frente, atrás, fora da tela e na borda (vista identidade, H do preset atual);
 *   - de frente (câmera da sala): o recorte não tira nenhum triângulo visível (desenhados iguais com e sem recorte);
 *   - de costas (câmera girada 180 graus): nada desenhado, e com o recorte o cenário custa menos linhas do quadro.
 */
/* o tempo da GPU para desenhar a OT que o cull_draw montou (do envio até ela terminar), em linhas; desenha na tela de trás.
 * Começa logo depois do VSync: o tempo medido da GPU muda com o ponto da tela em que o desenho começa (no DuckStation, até
 * 7 linhas na mesma OT só por o código ter mudado de tamanho); as duas medidas comparadas saem do mesmo ponto. */
static uint16_t gpu_draw_lines(void) {
    DrawSync(0);
    VSync(0);
    uint16_t mark = Profiler_Mark();
    DrawOTag(s_ot[0] + (OT_LENGTH - 1));
    DrawSync(0);
    return Profiler_GetRasterScanlines(mark);
}

static void cull_draw(int culling, uint32_t *drawn, uint16_t *lines, uint32_t *chunks_out) {
    RoomRender_SetCulling(culling);
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint32_t off = 0;
    uint16_t mark = Profiler_Mark();
    *drawn = RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    *lines = Profiler_GetRasterScanlines(mark);
    *chunks_out = RoomRender_CulledChunks() + RoomRender_CulledEntities();
    RoomRender_SetCulling(1);
}

/*
 * LIGHTTEST: a cor que o desenho dá a uma face de cor (200, 200, 200) virada para a luz (cosseno 1) e de lado
 * (cosseno 0), com a luz de cada sala. A esteira refaz a conta em Python a partir do rooms.json e compara.
 */
static void Ps1_LightSelfTest(void) {
    static const uint8_t base[3] = { 200, 200, 200 };
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        CVECTOR front, side;
        RoomRender_ShadeForTest(&g_WorldRooms[i].light, base, 4096, &front);
        RoomRender_ShadeForTest(&g_WorldRooms[i].light, base, 0, &side);
        printf("PS1ENGINE:LIGHTTEST sala=%u frente=%u,%u,%u lado=%u,%u,%u\n", (unsigned)g_WorldRooms[i].id, front.r, front.g, front.b,
               side.r, side.g, side.b);
    }
}

static uint16_t s_shot_row[SCREEN_W_MAX] __attribute__((aligned(4)));

/*
 * POINTTEST: luzes pontuais (postes) na primeira sala que tem alguma.
 *   - cor: para cada luz, um ponto do chão embaixo dela, um a 1,5 m, uma face de costas e um longe; a esteira
 *     refaz a conta em Python a partir do rooms.json (POINTTEST ... cor=) e compara;
 *   - custo: a sala desenhada pela câmera dela com e sem as luzes (linhas do quadro, depois de aquecer a cache);
 *   - foto: a sala desenhada na tela de trás e mandada reduzida (POINTSHOT, 160x120) para a esteira montar o PNG.
 */
static void point_draw(int on, uint32_t *drawn, uint16_t *lines) {
    RoomRender_SetPointLights(on);
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint32_t off = 0;
    uint16_t mark = Profiler_Mark();
    *drawn = RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    *lines = Profiler_GetRasterScanlines(mark);
    RoomRender_SetPointLights(1);
}

static void Ps1_PointLightSelfTestComLuzViva(void) {
    const RoomDefinition *street = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount && !street; i++) {
        if (g_WorldRooms[i].light.point_count > 0) street = &g_WorldRooms[i];
    }
    if (!street) {
        printf("PS1ENGINE:POINTTEST SKIP nenhuma sala com luz pontual\n");
        printf("PS1ENGINE:FOGCULLTEST SKIP nenhuma sala com luz pontual (o teste usa a mesma sala)\n"); /* 25/10: o Hollow Creek */
        printf("PS1ENGINE:TEXFARTEST SKIP nenhuma sala com luz pontual (o teste volta para ela)\n");
        return;
    }
    static const uint8_t base[3] = { 200, 200, 200 };
    const RoomLight *L = &street->light;
    for (uint32_t i = 0; i < L->point_count && i < ROOM_MAX_POINT_LIGHTS; i++) {
        const RoomPointLight *p = &L->points[i];
        /* (ponto, normal): chão embaixo, chão a 1,5 m, face virada para longe da luz, chão fora do alcance */
        const int32_t cases[4][6] = {
            { p->pos[0], 0, p->pos[2], 0, -4096, 0 },
            { p->pos[0] + 1536, 0, p->pos[2], 0, -4096, 0 },
            { p->pos[0], p->pos[1], p->pos[2] + 512, 0, 0, 4096 },
            { p->pos[0], 0, p->pos[2] + p->radius + 512, 0, -4096, 0 },
        };
        for (int k = 0; k < 4; k++) {
            const int32_t *q = cases[k];
            SVECTOR at = { (int16_t)q[0], (int16_t)q[1], (int16_t)q[2], 0 };
            SVECTOR n = { (int16_t)q[3], (int16_t)q[4], (int16_t)q[5], 0 };
            CVECTOR out;
            RoomRender_ShadeAtForTest(L, base, &at, &n, &out);
            printf("PS1ENGINE:POINTTEST sala=%u luz=%u caso=%d ponto=%d,%d,%d n=%d,%d,%d dir=%d,%d,%d cor=%u,%u,%u\n", (unsigned)street->id,
                   (unsigned)i, k, (int)q[0], (int)q[1], (int)q[2], (int)q[3], (int)q[4], (int)q[5], L->dir[0], L->dir[1], L->dir[2],
                   out.r, out.g, out.b);
        }
    }

    /* a sala da rua na arena de reserva (a ativa continua carregada), pela câmera dela, com a atmosfera dela */
    SceneArena *spare = SceneManager_GetStagingArena();
    if (RoomRender_Activate(street, spare->base_ptr, (uint32_t)spare->capacity) <= 0) {
        printf("PS1ENGINE:POINTTEST FAIL sala %u nao carregou\n", (unsigned)street->id);
        return;
    }
    Atmosphere_ApplyWithFogColor((AtmospherePreset)street->atmosphere, street->fog_near, street->fog_far, street->fog_color);
    uint32_t d_off, d_on, lit;
    uint16_t l_off, l_on;
    /* "sem": sem postes e com a luz direcional calculada a cada quadro (como era); "com": postes e luz pronta */
    lit = RoomRender_PointLitTriangles();
    point_draw(1, &d_on, &l_on); /* aquecimento da cache de instruções */
    point_draw(0, &d_off, &l_off);
    point_draw(1, &d_on, &l_on);
    uint32_t smooth = RoomRender_GouraudDrawn(); /* do último desenho (com postes) */
    bool ok = d_on == d_off && d_on > 0 && lit > 0 && smooth > 0 && l_on <= l_off;
    printf(ok ? "PS1ENGINE:POINTTEST OK sala=%u luzes=%u tri=%u acesos=%u degrade=%u linhas sem postes=%u com postes=%u\n"
              : "PS1ENGINE:POINTTEST FAIL sala=%u luzes=%u tri=%u acesos=%u degrade=%u linhas sem postes=%u com postes=%u\n",
           (unsigned)street->id, (unsigned)L->point_count, (unsigned)d_on, (unsigned)lit, (unsigned)smooth, (unsigned)l_off,
           (unsigned)l_on);

    /*
     * FOGCULLTEST: neblina da sala em metros (começa em 2 m, fecha em 6 m). A conta da esfera: inteira além do fim
     * some, encostando no fim continua; e a rua desenhada com essa neblina recorta pedaços e custa menos linhas.
     */
    {
        static const MATRIX ident = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 0, 0, 0 } };
        uint32_t d_nofog, d_fog, c_nofog, c_fog;
        uint16_t l_nofog, l_fog;
        cull_draw(1, &d_nofog, &l_nofog, &c_nofog); /* aquecimento */
        cull_draw(1, &d_nofog, &l_nofog, &c_nofog);
        bool applied = Atmosphere_ApplyWithFog(ATMOSPHERE_CLEAR, 2 * 1024, 6 * 1024);
        bool math = applied && Atmosphere_FogFar() == 6 * 1024 && !RoomRender_SphereVisible(&ident, 0, 0, 7000, 500) &&
                    RoomRender_SphereVisible(&ident, 0, 0, 6500, 500);
        cull_draw(1, &d_fog, &l_fog, &c_fog);
        Atmosphere_ApplyWithFogColor((AtmospherePreset)street->atmosphere, street->fog_near, street->fog_far, street->fog_color);
        /* exato: pedaços recortados e menos triângulos; as linhas variam ~10 com a cache de instruções (só informação) */
        bool fog_ok = math && c_fog > c_nofog && d_fog < d_nofog;
        if (math && c_fog == c_nofog) {
            /* sala pequena: nada da vista está além de 6 m, não há o que recortar (não é defeito) */
            printf("PS1ENGINE:FOGCULLTEST SKIP sala %u: nada da vista alem de 6 m (contas da esfera OK)\n", (unsigned)street->id);
        } else
        printf(fog_ok ? "PS1ENGINE:FOGCULLTEST OK neblina 2-6 m: %u pedacos fora (sem neblina %u), %u tri x %u, %u linhas x %u\n"
                      : "PS1ENGINE:FOGCULLTEST FAIL contas=%u fora %u/%u tri %u/%u linhas %u/%u\n",
               fog_ok ? (unsigned)c_fog : (unsigned)math, fog_ok ? (unsigned)c_nofog : (unsigned)c_fog,
               fog_ok ? (unsigned)d_fog : (unsigned)c_nofog, fog_ok ? (unsigned)d_nofog : (unsigned)d_fog,
               fog_ok ? (unsigned)l_fog : (unsigned)d_nofog, fog_ok ? (unsigned)l_nofog : (unsigned)l_fog, (unsigned)l_nofog);
    }

    /*
     * TEXFARTEST (item 58, 1a): a rua com a "textura até" em 4 m: os triângulos com textura além de 4 m saem lisos na
     * cor média da textura; menos triângulos com textura, o mesmo total desenhado e o desenho não fica mais caro
     */
    {
        /* a 1ª sala com texturas (a rua de exemplo é de cores lisas), pela câmera dela; depois a rua de volta */
        const RoomDefinition *tr = NULL;
        /* 25/10: de preferência sem luz pontual (com ela, o liso custou 10 linhas a mais de CPU no Hollow Creek: DT-430) */
        for (int pass = 0; pass < 2 && !tr; pass++)
            for (uint32_t k = 0; k < g_WorldRoomCount && !tr; k++)
                if (g_WorldRooms[k].tex_mean_count > 0 && g_WorldRooms[k].tmd_asset_name && g_WorldRooms[k].cell_count == 0 &&
                    (pass == 1 || g_WorldRooms[k].light.point_count == 0)) tr = &g_WorldRooms[k];
        if (tr) RoomRender_Activate(tr, spare->base_ptr, (uint32_t)spare->capacity);
        uint32_t d_tex = 0, d_far = 0, c0, c1;
        uint16_t l_tex = 0, l_far = 0;
        uint16_t g_tex, g_far;
        /* 27/10: cada um medido duas vezes, o menor vale (uma medida só oscilava ~10 linhas entre rodadas) */
        uint16_t l2;
        uint32_t d2;
        RoomRender_SetTexFar(0);
        cull_draw(1, &d_tex, &l_tex, &c0);
        uint32_t tex_all = RoomRender_TexturedDrawn();
        g_tex = gpu_draw_lines();
        cull_draw(1, &d2, &l2, &c0);
        if (l2 < l_tex) l_tex = l2;
        if ((l2 = gpu_draw_lines()) < g_tex) g_tex = l2;
        RoomRender_SetTexFar(4 * 1024);
        cull_draw(1, &d_far, &l_far, &c1);
        uint32_t tex_near = RoomRender_TexturedDrawn(), flat = RoomRender_TexFarFlat();
        g_far = gpu_draw_lines();
        cull_draw(1, &d2, &l2, &c1);
        if (l2 < l_far) l_far = l2;
        if ((l2 = gpu_draw_lines()) < g_far) g_far = l2;
        RoomRender_SetTexFar(-1);
        RoomRender_Activate(street, spare->base_ptr, (uint32_t)spare->capacity);
        /* o que vale é a CPU (montar a lista) + a GPU (desenhar): o liso pode custar um pouco mais de CPU */
        uint32_t custo_tex = (uint32_t)l_tex + g_tex, custo_far = (uint32_t)l_far + g_far;
        bool ok = flat > 0 && tex_near + flat == tex_all && d_far == d_tex && custo_far <= custo_tex + 2u;
        if (!tr || tex_all == 0) {
            printf("PS1ENGINE:TEXFARTEST SKIP nenhuma sala com triangulos com textura na vista da camera\n");
        } else if (ok) {
            printf("PS1ENGINE:TEXFARTEST OK sala %u, alem de 4 m: %u de %u triangulos com textura sairam lisos; %u desenhados nos dois; cpu %u -> %u, gpu %u -> %u linhas\n",
                   (unsigned)tr->id, (unsigned)flat, (unsigned)tex_all, (unsigned)d_tex, (unsigned)l_tex, (unsigned)l_far, (unsigned)g_tex,
                   (unsigned)g_far);
        } else {
            printf("PS1ENGINE:TEXFARTEST FAIL sala %u lisos=%u com textura=%u (perto %u) desenhados %u/%u cpu %u/%u gpu %u/%u\n", (unsigned)tr->id,
                   (unsigned)flat, (unsigned)tex_all, (unsigned)tex_near, (unsigned)d_tex, (unsigned)d_far, (unsigned)l_tex, (unsigned)l_far,
                   (unsigned)g_tex, (unsigned)g_far);
        }
    }

    /* a foto é da rua como no jogo: desenha de novo, sem a neblina do teste acima */
    point_draw(1, &d_on, &l_on);

    /* foto: desenha na tela de trás (a do s_draw_env[0]) com o fundo da atmosfera e manda 1 pixel em cada 2 */
    DRAWENV env = s_draw_env[0];
    uint8_t br, bg, bb;
    Atmosphere_GetClearColor(&br, &bg, &bb);
    env.isbg = 1;
    setRGB0(&env, br, bg, bb);
    DrawSync(0);
    DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
    DrawSync(0);
    static char hex[80 * 4 + 1];
    static const char digits[] = "0123456789ABCDEF";
    for (int y = 0; y < SCREEN_H; y += SCREEN_H / 120) {
        RECT rr = { env.clip.x, (short)(env.clip.y + y), SCREEN_W, 1 };
        StoreImage(&rr, (uint32_t *)s_shot_row);
        DrawSync(0);
        /* duas metades de 80 pixels por linha (linhas longas demais se perdem no TTY do emulador) */
        for (int half = 0; half < 2; half++) {
            for (int x = 0; x < 80; x++) {
                uint16_t c = (uint16_t)(s_shot_row[(half * 80 + x) * SCREEN_W / 160] & 0x7FFF);
                for (int d = 0; d < 4; d++) hex[x * 4 + d] = digits[(c >> (12 - 4 * d)) & 15];
            }
            hex[80 * 4] = 0;
            printf("PS1ENGINE:POINTSHOT linha=%d parte=%d %s\n", y / (SCREEN_H / 120), half, hex);
        }
    }

    /* volta a sala ativa e a atmosfera limpa (a do jogo é aplicada depois dos autotestes) */
    SceneArena *arena = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    Atmosphere_Apply(ATMOSPHERE_CLEAR);
}

/*
 * PERFTEST: onde vai o tempo do desenho do cenário (todas as primitivas do TMD da sala, pela câmera da sala).
 * Etapas: 0 = só ler os índices; 1 = + levar os 3 vértices à GTE e projetar (RTPT); 2 = + descartar as de costas
 * (NCLIP); e o desenho completo sem recorte. Cada uma medida em linhas do quadro, depois de aquecer a cache.
 */
static uint16_t perf_stage(int stage, uint32_t *front) {
    const TmdModel *m = RoomRender_RoomModelForTest();
    const MATRIX *view = RoomRender_View();
    Screen_SetGteMatrix(view);
    uint32_t sink = 0, n_front = 0, pool_off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint16_t mark = Profiler_Mark();
    const uint8_t *p = m->prims;
    for (uint32_t i = 0; i < m->prim_count; i++) {
        uint32_t ilen = p[1];
        const uint8_t *ix = ((p[3] & 0xFC) == 0x24) ? p + 18 : p + 10;
        const SVECTOR *a = &m->verts[ix[0] | (ix[1] << 8)];
        const SVECTOR *b = &m->verts[ix[2] | (ix[3] << 8)];
        const SVECTOR *c = &m->verts[ix[4] | (ix[5] << 8)];
        if (stage >= 1) {
            gte_ldv3(a, b, c);
            gte_rtpt();
            uint32_t flag;
            gte_stflg(&flag);
            sink += flag;
            if (stage >= 2) {
                long opz;
                gte_nclip();
                gte_stopz(&opz);
                n_front += opz < 0;
                if (opz < 0 && stage >= 3) {
                    /* 3: + profundidade (AVSZ3) e a primitiva F3 na OT; 4: + neblina (DPCS) */
                    long otz;
                    gte_avsz3();
                    gte_stotz(&otz);
                    if (otz > 0 && otz < OT_LENGTH && pool_off + sizeof(POLY_F3) <= PRIM_POOL_SIZE) {
                        POLY_F3 *f = (POLY_F3 *)(s_prim_pool[0] + pool_off);
                        gte_stsxy3(&f->x0, &f->x1, &f->x2);
                        setPolyF3(f);
                        CVECTOR col = { p[4], p[5], p[6], 0 };
                        if (stage >= 4) Atmosphere_FogColor(&col, &col);
                        setRGB0(f, col.r, col.g, col.b);
                        addPrim(s_ot[0] + otz, f);
                        pool_off += sizeof(POLY_F3);
                    }
                }
            }
        } else {
            sink += (uint32_t)a->vx + (uint32_t)b->vy + (uint32_t)c->vz;
        }
        p += 4 + ilen * 4;
    }
    uint16_t lines = Profiler_GetRasterScanlines(mark);
    *front = n_front + (sink & 0); /* sink só para o compilador não tirar o laço */
    return lines;
}

static void Ps1_PerfSelfTest(void) {
    const TmdModel *m = RoomRender_RoomModelForTest();
    if (!m) {
        printf("PS1ENGINE:PERFTEST SKIP sem sala\n");
        return;
    }
    uint32_t front = 0, drawn = 0, chunks = 0;
    uint16_t l[5], full;
    for (int s = 0; s < 5; s++) {
        perf_stage(s, &front); /* aquecimento */
        l[s] = perf_stage(s, &front);
    }
    cull_draw(0, &drawn, &full, &chunks);
    cull_draw(0, &drawn, &full, &chunks);
    printf("PS1ENGINE:PERFTEST prims=%u frente=%u desenhados=%u linhas: indices=%u projetar=%u costas=%u na_ot=%u neblina=%u completo=%u\n",
           (unsigned)m->prim_count, (unsigned)front, (unsigned)drawn, l[0], l[1], l[2], l[3], l[4], full);
}

/*
 * GPUTEST: quanto o GPU leva para pintar (DT-80: a regra de peso do Studio só contava a CPU). Desenha na tela de trás
 * com o GPU sozinho (a CPU só espera): 4 quadros lisos da tela inteira, 4 com textura de 4 bits e a sala pela câmera
 * dela; cada um medido em linhas do vídeo, do DrawOTag ao fim do DrawSync. Na tela entrelaçada o GPU pinta só o campo
 * escondido (metade das linhas), e isso entra na medida. As medidas das resoluções calibram o Ps1Budget.
 */
/* OTHIST (F28): onde caem as primitivas da sala na OT (ClearOTagR: a fatia i aponta para a i-1; o addPrim põe a
 * primitiva na frente da corrente da fatia). Por quarto da OT, a fatia mais cheia e a faixa usada: se a frente (as
 * fatias baixas, perto da câmera) estiver espremida, a OT pela raiz do Z vira opção. Só medida. */
static void ot_hist(const uint32_t *ot, uint32_t n) {
    uint32_t quarto[4] = { 0, 0, 0, 0 }, total = 0, usadas = 0, cheia = 0, cheia_i = 0, prim = 0xFFFFFFFFu, ult = 0;
    for (uint32_t i = 0; i < n; i++) {
        uint32_t fim = i ? ((uint32_t)(uintptr_t)&ot[i - 1] & 0xFFFFFFu) : 0xFFFFFFu, p = ot[i] & 0xFFFFFFu, k = 0;
        while (p != fim && k < 20000u) {
            k++;
            p = *(const uint32_t *)(uintptr_t)(0x80000000u | p) & 0xFFFFFFu;
        }
        if (!k) continue;
        usadas++;
        total += k;
        quarto[i * 4u / n] += k;
        if (k > cheia) cheia = k, cheia_i = i;
        if (prim == 0xFFFFFFFFu) prim = i;
        ult = i;
    }
    uint32_t t = total ? total : 1u;
    printf("PS1ENGINE:OTHIST prims=%u fatias=%u de %u; por quarto %u%% %u%% %u%% %u%%; a mais cheia %u prims na %u; da %u a %u\n",
           (unsigned)total, (unsigned)usadas, (unsigned)n, (unsigned)(quarto[0] * 100u / t), (unsigned)(quarto[1] * 100u / t),
           (unsigned)(quarto[2] * 100u / t), (unsigned)(quarto[3] * 100u / t), (unsigned)cheia, (unsigned)cheia_i,
           (unsigned)(total ? prim : 0u), (unsigned)ult);
}

static uint16_t gpu_time(uint32_t *ot) {
    DrawSync(0);
    uint16_t mark = Profiler_Mark();
    DrawOTag(ot);
    DrawSync(0);
    return Profiler_GetRasterScanlines(mark);
}

static void Ps1_GpuSelfTest(void) {
    if (!RoomRender_ActiveRoom()) {
        printf("PS1ENGINE:GPUTEST FAIL sem sala ativa\n");
        return;
    }
    DRAWENV env = s_draw_env[0];
    env.isbg = 0;
    DrawSync(0);
    PutDrawEnv(&env);
    uint16_t l[3];
    for (int kind = 0; kind < 2; kind++) {
        ClearOTagR(s_ot[0], OT_LENGTH);
        uint8_t *pool = s_prim_pool[0];
        for (int k = 0; k < 4; k++) {
            if (kind == 0) {
                POLY_F4 *p = (POLY_F4 *)(pool + k * sizeof(POLY_FT4));
                setPolyF4(p);
                setRGB0(p, (uint8_t)(40 + k * 10), 40, 40);
                setXY4(p, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
                addPrim(s_ot[0] + 1, p);
            } else {
                POLY_FT4 *p = (POLY_FT4 *)(pool + k * sizeof(POLY_FT4));
                setPolyFT4(p);
                setRGB0(p, 128, 128, 128);
                setXY4(p, 0, 0, SCREEN_W, 0, 0, SCREEN_H, SCREEN_W, SCREEN_H);
                setUV4(p, 0, 0, 255, 0, 0, 255, 255, 255);
                p->tpage = getTPage(0, 0, 960, 256); /* a página da fonte da BIOS (4 bits): só o tempo importa */
                p->clut = getClut(0, 480);
                addPrim(s_ot[0] + 1, p);
            }
        }
        gpu_time(s_ot[0] + (OT_LENGTH - 1)); /* aquecimento */
        l[kind] = gpu_time(s_ot[0] + (OT_LENGTH - 1));
    }
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint32_t off = 0;
    uint32_t tri = RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    ot_hist(s_ot[0], OT_LENGTH);
    l[2] = gpu_time(s_ot[0] + (OT_LENGTH - 1));
    /* (no entrelaçado o DuckStation cobra a tela inteira, não só o campo escondido: medido, 512x480 = 2x 512x240) */
    uint32_t px = (uint32_t)SCREEN_W * SCREEN_H * 4u;
    bool ok = l[0] > 0 && l[1] > 0 && tri > 0;
    printf(ok ? "PS1ENGINE:GPUTEST OK tela=%ux%u liso=%u texturizado=%u linhas para %u px, sala=%u linhas com %u tri\n"
              : "PS1ENGINE:GPUTEST FAIL tela=%ux%u liso=%u texturizado=%u linhas para %u px, sala=%u linhas com %u tri\n",
           (unsigned)SCREEN_W, (unsigned)SCREEN_H, l[0], l[1], (unsigned)px, l[2], (unsigned)tri);
}

/*
 * CHARLOADTEST: personagens lidos do CD quando precisa. O jogador (e quem não é inimigo) já está na memória; para cada
 * sala com inimigos, entrar nela deixa na memória exatamente os inimigos dela (os outros soltos), dentro do espaço
 * fixo, e voltar à mesma sala não lê o CD de novo. Cada leitura confere o cabeçalho e a soma dos bytes do arquivo
 * (CHARLOAD FAIL se o CD não trouxe o que o Studio gravou). No fim, a sala ativa volta.
 */
static void Ps1_CharLoadSelfTest(void) {
    if (g_CharacterCount == 0) {
        printf("PS1ENGINE:CHARLOADTEST SKIP nenhum personagem\n");
        return;
    }
    bool ok = true;
    uint32_t total = 0, rooms = 0;
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        total += g_CharData[i].bytes;
        if (g_CharData[i].permanent && !g_CharLoaded[i]) ok = false;
    }
    uint32_t peak = Characters_PoolUsed();
    for (uint32_t r = 0; r < g_WorldRoomCount && ok; r++) {
        const RoomDefinition *room = &g_WorldRooms[r];
        if (!room->enemies || room->enemy_count == 0) continue;
        rooms++;
        if (!Combat_LoadRoomCharacters(room)) ok = false;
        for (uint32_t i = 0; i < g_CharacterCount && ok; i++) {
            bool in_room = false;
            for (uint32_t e = 0; e < room->enemy_count; e++) {
                if (Character_Find(room->enemies[e].character) == &g_Characters[i]) in_room = true;
            }
            bool want = g_CharData[i].permanent || in_room;
            if ((bool)g_CharLoaded[i] != want) ok = false;
        }
        if (Characters_PoolUsed() > peak) peak = Characters_PoolUsed();
        uint32_t reads = Characters_Reads();
        Combat_LoadRoomCharacters(room); /* de novo: já está tudo lá */
        if (Characters_Reads() != reads) ok = false;
    }
    Combat_LoadRoomCharacters(SceneManager_GetActiveRoom());
    printf(ok ? "PS1ENGINE:CHARLOADTEST OK %u salas com inimigos, espaco %u de %u KB (todos juntos: %u KB), %u leituras do CD\n"
              : "PS1ENGINE:CHARLOADTEST FAIL %u salas com inimigos, espaco %u de %u KB (todos juntos: %u KB), %u leituras do CD\n",
           (unsigned)rooms, (unsigned)(peak / 1024u), (unsigned)(g_CharPoolBytes / 1024u), (unsigned)(total / 1024u),
           (unsigned)Characters_Reads());
}

/*
 * FLASHTEST: a lanterna. (1) A conta: com a lanterna do projeto na origem olhando para +Z, a intensidade de 12 pontos
 * (frente, cone, borda, fora, atrás, além do alcance) tem de ser a mesma que o Studio calculou (g_FlashCheck). (2) Na
 * sala: a lanterna na câmera da sala, apontando para onde ela olha, clareia triângulos do cenário e a imagem fica mais
 * clara do que sem ela (soma dos pixels de 1 em cada 4 linhas, lida da VRAM).
 */
static uint32_t flash_frame_sum(int on, const int32_t *at, int32_t fx, int32_t fz, uint32_t *lit, uint16_t *lines) {
    RoomRender_SetFlashlight(on, at[0], at[1], at[2], fx, fz, g_GameFlow.flash_range, g_GameFlow.flash_cos_in,
                             g_GameFlow.flash_cos_out, g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
    uint32_t off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE); /* aquecimento da cache */
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    uint16_t mark = Profiler_Mark();
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    *lines = Profiler_GetRasterScanlines(mark);
    *lit = RoomRender_FlashLitTriangles();
    DRAWENV env = s_draw_env[0];
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    DrawSync(0);
    DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
    DrawSync(0);
    uint32_t sum = 0;
    for (int y = 0; y < SCREEN_H; y += 4) {
        RECT rr = { env.clip.x, (short)(env.clip.y + y), SCREEN_W, 1 };
        StoreImage(&rr, (uint32_t *)s_shot_row);
        DrawSync(0);
        for (int x = 0; x < SCREEN_W; x++) {
            uint16_t c = s_shot_row[x];
            sum += (c & 31u) + ((c >> 5) & 31u) + ((c >> 10) & 31u);
        }
    }
    return sum;
}

static void Ps1_FlashSelfTest(void) {
    if (!g_GameFlow.flash_enabled) {
        printf("PS1ENGINE:FLASHTEST SKIP o projeto nao tem lanterna (roteiro)\n");
        printf("PS1ENGINE:FLASHSHADOWTEST SKIP o projeto nao tem lanterna (roteiro)\n");
        return;
    }
    int bad = -1;
    RoomRender_SetFlashlight(1, 0, 0, 0, 0, 4096, g_GameFlow.flash_range, g_GameFlow.flash_cos_in, g_GameFlow.flash_cos_out,
                             g_GameFlow.flash_r, g_GameFlow.flash_g, g_GameFlow.flash_b);
    uint32_t nonzero = 0;
    for (int i = 0; i < 12; i++) {
        const FlashCheck *k = &g_FlashCheck[i];
        int32_t got = RoomRender_FlashIntensity(k->x, k->y, k->z);
        if (got != k->expected) {
            bad = i;
            printf("PS1ENGINE:FLASHTEST ponto %d (%d,%d,%d): PS1 %d x Studio %d\n", i, (int)k->x, (int)k->y, (int)k->z, (int)got, (int)k->expected);
            break;
        }
        if (got > 0) nonzero++;
    }
    /* DT-445 (03/11): a lanterna curta: o ponto a 1/4 do alcance aceso e o de além do alcance apagado (os 12 pontos já
     * conferem com o Studio; estes dois dizem o que a lanterna tem de fazer, com os valores de cada jogo) */
    int32_t perto = RoomRender_FlashIntensity(0, 0, g_GameFlow.flash_range / 4);
    int32_t longe = RoomRender_FlashIntensity(0, 0, g_GameFlow.flash_range + 512);
    bool alcance_ok = perto > 0 && longe == 0;
    /* o jogador onde o Novo jogo começa, na mão, apontando para onde a câmera da sala olha (3ª linha da vista, no chão) */
    const MATRIX *v = RoomRender_View();
    int32_t at[3] = { g_GameFlow.start_pos.vx, g_GameFlow.start_pos.vy + FLASH_HAND_Y, g_GameFlow.start_pos.vz };
    int32_t fx = v->m[2][0], fz = v->m[2][2];
    uint32_t len = Combat_Isqrt((uint32_t)(fx * fx + fz * fz));
    if (len > 0) {
        fx = fx * 4096 / (int32_t)len;
        fz = fz * 4096 / (int32_t)len;
    }
    uint32_t lit_off, lit_on;
    uint16_t lines_off, lines_on;
    uint32_t off = flash_frame_sum(0, at, fx, fz, &lit_off, &lines_off);
    /* a sombra da lanterna (23/10): o desenho com a lanterna sem a sombra e com ela, e os vértices que ela tapou */
    uint32_t lit_nosh;
    uint16_t lines_nosh;
    RoomRender_SetFlashShadows(0);
    (void)flash_frame_sum(1, at, fx, fz, &lit_nosh, &lines_nosh);
    RoomRender_SetFlashShadows(1);
    uint32_t on = flash_frame_sum(1, at, fx, fz, &lit_on, &lines_on);
    uint32_t mancha = RoomRender_FlashSpotDrawn(); /* DT-445: a mancha no chão (a lanterna curta não acha vértice lá fora) */
    uint32_t tapados = RoomRender_FlashShadowed();
    RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    {
        int conta = RoomRender_FlashShadowMath();
        /* o custo: a sombra pode somar até 10 % ao desenho da sala com a lanterna (e o quadro inteiro fica no orçamento) */
        uint32_t teto = (uint32_t)lines_nosh + (uint32_t)lines_nosh / 10u + 2u;
        bool barata = lines_on <= teto && lines_on <= PROFILER_LINES_PER_FRAME_NTSC * 2u;
        if (conta && barata)
            printf("PS1ENGINE:FLASHSHADOWTEST OK a conta certa (atras da parede na sombra, ao lado e na face nao); na sala %u vertices na sombra; desenho %u -> %u linhas (teto %u)\n",
                   (unsigned)tapados, (unsigned)lines_nosh, (unsigned)lines_on, (unsigned)teto);
        else
            printf("PS1ENGINE:FLASHSHADOWTEST FAIL conta=%d; na sala %u vertices na sombra; desenho %u -> %u linhas (teto %u)\n", conta,
                   (unsigned)tapados, (unsigned)lines_nosh, (unsigned)lines_on, (unsigned)teto);
    }
    /* pelo menos 1% mais clara (o cone é estreito), pelos vértices acesos ou pela mancha no chão */
    bool scene_ok = alcance_ok && lit_off == 0 && (lit_on > 0 || mancha > 0) && on > off + off / 100;
    /* 31/10: os descartes ligeiros do vértice (caixa, alcance, círculo) dão o mesmo que a conta exata */
    uint32_t pontos = 0, acesos = 0;
    int ligeiro = RoomRender_FlashCoarseSelfTest(g_GameFlow.flash_range, g_GameFlow.flash_cos_in, g_GameFlow.flash_cos_out, &pontos, &acesos);
    if (bad < 0 && scene_ok && ligeiro == 0 && acesos > 0) {
        printf("PS1ENGINE:FLASHTEST OK 12 pontos iguais ao Studio (%u acesos); a 1/4 do alcance %d, alem dele %d; na sala %u tri clareados e %u mancha, imagem %u -> %u; desenho da sala %u -> %u linhas; vertice = conta exata em %u pontos (%u acesos)\n",
               (unsigned)nonzero, (int)perto, (int)longe, (unsigned)lit_on, (unsigned)mancha, (unsigned)off, (unsigned)on, (unsigned)lines_off, (unsigned)lines_on, (unsigned)pontos,
               (unsigned)acesos);
    } else {
        printf("PS1ENGINE:FLASHTEST FAIL ponto diferente=%d; a 1/4 do alcance %d, alem dele %d; mancha %u; na sala sem lanterna %u tri clareados, com %u, imagem %u -> %u; desenho %u -> %u linhas; vertice != conta exata em %d de %u pontos (%u acesos)\n",
               bad, (int)perto, (int)longe, (unsigned)mancha, (unsigned)lit_off, (unsigned)lit_on, (unsigned)off, (unsigned)on, (unsigned)lines_off, (unsigned)lines_on, ligeiro,
               (unsigned)pontos, (unsigned)acesos);
    }
}

/*
 * FLASHFAIXA (P17, 13/11/2026): a lanterna com o alcance de 20 m (o máximo do Studio) e o cone de 20/40 graus, nos
 * pontos abaixo (x, y, z, a intensidade que o Studio calcula: FlashlightFaixaTests confere a tabela). Antes do P17 o
 * along² << 12 estourava acima de ~11,3 m de alcance e o fim do facho dava 0.
 */
static const int32_t s_flash_faixa[12][4] = {
    { 0, 0, 2048, 4055 }, { 0, 0, 4096, 3932 }, { 0, 0, 6144, 3727 }, { 0, 0, 8192, 3440 }, { 0, 0, 10240, 3072 },
    { 0, 0, 12288, 2621 }, { 0, 0, 14336, 2088 }, { 0, 0, 16384, 1474 }, { 0, 0, 18432, 778 }, { 2000, 0, 15000, 1862 },
    { -3000, -1000, 18000, 833 }, { 5000, 0, 9000, 1836 }
};

static void Ps1_FlashFaixaSelfTest(void) {
    RoomRender_SetFlashlight(1, 0, 0, 0, 0, 4096, 20480, 3849, 3138, 255, 255, 255);
    int iguais = 0, ruim = -1;
    int32_t got_ruim = 0;
    for (int i = 0; i < 12; i++) {
        int32_t got = RoomRender_FlashIntensity(s_flash_faixa[i][0], s_flash_faixa[i][1], s_flash_faixa[i][2]);
        if (got == s_flash_faixa[i][3]) iguais++;
        else if (ruim < 0) { ruim = i; got_ruim = got; }
    }
    RoomRender_SetFlashlight(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
    if (iguais == 12)
        printf("PS1ENGINE:FLASHFAIXA OK 12/12 pontos da lanterna de 20 m iguais ao Studio (o fim do facho, a 18 m: %d)\n", (int)s_flash_faixa[8][3]);
    else
        printf("PS1ENGINE:FLASHFAIXA FAIL %d/12 iguais; o ponto %d deu %d (o Studio: %d)\n", iguais, ruim, (int)got_ruim, (int)s_flash_faixa[ruim][3]);
}

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * FOGLAYERSTEST (item 61d): as 3 camadas da neblina em imagem na tela inteira (a mesma textura, ventos diferentes): cada
 * uma anda no seu passo (a fase de U muda pelo vento dela) e o custo das três juntas (a CPU montando e a GPU
 * desenhando, sem a OT vazia), para o orçamento do quadro.
 */
static void Ps1_FogLayersSelfTest(void) {
    FogLayer l[3];
    memset(l, 0, sizeof(l));
    static const int16_t su[3] = { 8 * 4096 / 60, 3 * 4096 / 60, -12 * 4096 / 60 };
    for (int k = 0; k < 3; k++) {
        l[k].active = true;
        l[k].semi_transparent = true;
        l[k].blend = FOG_BLEND_QUARTER;
        l[k].tex_x = 640;
        l[k].tex_y = 0;
        l[k].tex_w = l[k].tex_h = 64;
        l[k].r = l[k].g = l[k].b = 100;
        l[k].speed_u_q12 = su[k];
        l[k].w = SCREEN_W;
        l[k].h = SCREEN_H;
    }
    for (int f = 0; f < 60; f++)
        for (int k = 0; k < 3; k++) FogLayer_Update(&l[k]);
    /* um segundo: 8, 3 e -12 texels (o -12 dá a volta na textura de 64: 52) */
    int u0 = (int)((l[0].u_q12 + 2048) >> 12), u1 = (int)((l[1].u_q12 + 2048) >> 12), u2 = (int)((l[2].u_q12 + 2048) >> 12);
    int vento = u0 == 8 && u1 == 3 && u2 == 52;
    ClearOTagR(s_ot[0], OT_LENGTH);
    DrawSync(0);
    VSync(0);
    uint16_t bm = Profiler_Mark();
    DrawOTag(s_ot[0] + (OT_LENGTH - 1));
    DrawSync(0);
    uint16_t base = Profiler_GetRasterScanlines(bm);
    uint16_t cpu[3], gpu[3];
    for (int n = 1; n <= 3; n++) {
        ClearOTagR(s_ot[0], OT_LENGTH);
        uint8_t *p = s_prim_pool[0], *end = s_prim_pool[0] + PRIM_POOL_SIZE;
        VSync(0);
        uint16_t m = Profiler_Mark();
        for (int k = 0; k < n && p; k++) p = FogLayer_Render(&l[k], s_ot[0] + 3, p, end);
        cpu[n - 1] = Profiler_GetRasterScanlines(m);
        uint16_t gm = Profiler_Mark();
        DrawOTag(s_ot[0] + (OT_LENGTH - 1));
        DrawSync(0);
        uint16_t g = Profiler_GetRasterScanlines(gm);
        gpu[n - 1] = (uint16_t)(g > base ? g - base : 0);
    }
    /* o custo cresce com as camadas (cada uma pinta a tela inteira mais uma vez, com textura): medido ~54 linhas de GPU
     * por camada na tela de 320x240 (2026-10-24), então 3 camadas são ~30% do quadro de 30 fps; a regra de peso da sala
     * no Studio soma uma tela por camada. Aqui: a 1ª custa algo, e 2 e 3 camadas custam 2x e 3x (±15%) */
    int custo = gpu[0] > 0 && gpu[1] * 20 >= gpu[0] * 34 && gpu[1] * 20 <= gpu[0] * 46 && gpu[2] * 20 >= gpu[0] * 51 && gpu[2] * 20 <= gpu[0] * 69;
    int ok = vento && custo;
    printf(ok ? "PS1ENGINE:FOGLAYERSTEST OK vento u %d %d %d texels em 1 s; 1 camada CPU %u + GPU %u, 2 camadas %u + %u, 3 camadas %u + %u linhas\n"
              : "PS1ENGINE:FOGLAYERSTEST FAIL vento u %d %d %d texels em 1 s; 1 camada CPU %u + GPU %u, 2 camadas %u + %u, 3 camadas %u + %u linhas\n",
           u0, u1, u2, (unsigned)cpu[0], (unsigned)gpu[0], (unsigned)cpu[1],
           (unsigned)gpu[1], (unsigned)cpu[2], (unsigned)gpu[2]);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * FOGROOMTEST: a neblina em imagem na primeira sala que a usa. A sala carrega a textura gerada pelo Studio: a cor 15 da
 * paleta e os 4 primeiros texels na VRAM têm de ser os do FogTexture (g_FogImageCheck). Depois a sala é desenhada pela
 * câmera dela sem e com a camada: a imagem tem de mudar (soma dos pixels de 1 em cada 4 linhas). No fim volta a sala ativa.
 */
static uint32_t fogroom_frame_sum(int with_fog) {
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint32_t off = 0;
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    if (with_fog) {
        uint8_t *end = FogLayer_Render(&s_room_fog, s_ot[0] + 3, s_prim_pool[0] + off, s_prim_pool[0] + PRIM_POOL_SIZE);
        if (end) off = (uint32_t)(end - s_prim_pool[0]);
    }
    DRAWENV env = s_draw_env[0];
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    DrawSync(0);
    DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
    DrawSync(0);
    uint32_t sum = 0;
    for (int y = 0; y < SCREEN_H; y += 4) {
        RECT rr = { env.clip.x, (short)(env.clip.y + y), SCREEN_W, 1 };
        StoreImage(&rr, (uint32_t *)s_shot_row);
        DrawSync(0);
        for (int x = 0; x < SCREEN_W; x++) {
            uint16_t c = s_shot_row[x];
            sum += (c & 31u) + ((c >> 5) & 31u) + ((c >> 10) & 31u);
        }
    }
    return sum;
}

static void Ps1_FogRoomSelfTest(void) {
    const RoomDefinition *room = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount && !room; i++) {
        if (g_WorldRooms[i].fogimg_on) room = &g_WorldRooms[i];
    }
    if (!room) {
        printf("PS1ENGINE:FOGROOMTEST SKIP nenhuma sala com neblina em imagem\n");
        return;
    }
    SceneArena *spare = SceneManager_GetStagingArena();
    RoomRender_SetFocus(0, 0, 0);
    if (RoomRender_Activate(room, spare->base_ptr, (uint32_t)spare->capacity) <= 0) {
        printf("PS1ENGINE:FOGROOMTEST FAIL sala %u nao carregou\n", (unsigned)room->id);
        return;
    }
    while (RoomRender_Stream(1) > 0) {
    }
    Atmosphere_ApplyWithFogColor((AtmospherePreset)room->atmosphere, room->fog_near, room->fog_far, room->fog_color);
    /* a textura na VRAM: cor 15 da paleta e a 1ª unidade da imagem */
    static uint16_t px[16] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
    RECT cr = { (int16_t)((room->fogimg_clut & 0x3F) * 16), (int16_t)(room->fogimg_clut >> 6), 16, 1 };
    DrawSync(0);
    StoreImage(&cr, (uint32_t *)px);
    DrawSync(0);
    uint16_t clut15 = px[15];
    RECT ir = { (int16_t)room->fogimg_tex_x, (int16_t)room->fogimg_tex_y, 2, 1 };
    StoreImage(&ir, (uint32_t *)px);
    DrawSync(0);
    uint16_t first = px[0];
    bool vram_ok = clut15 == g_FogImageCheck[0] && first == g_FogImageCheck[1];
    RoomFog_Setup(room);
    uint32_t without = fogroom_frame_sum(0), with_fog = fogroom_frame_sum(1);
    uint32_t diff = with_fog > without ? with_fog - without : without - with_fog;
    bool image_ok = diff > without / 100u; /* mudou pelo menos 1% */
    if (vram_ok && image_ok) {
        printf("PS1ENGINE:FOGROOMTEST OK sala=%u textura na VRAM igual ao Studio (cor 15=%04X, texels=%04X); imagem %u -> %u\n",
               (unsigned)room->id, (unsigned)clut15, (unsigned)first, (unsigned)without, (unsigned)with_fog);
    } else {
        printf("PS1ENGINE:FOGROOMTEST FAIL sala=%u cor 15=%04X texels=%04X (Studio %04X %04X); imagem %u -> %u\n",
               (unsigned)room->id, (unsigned)clut15, (unsigned)first, (unsigned)g_FogImageCheck[0], (unsigned)g_FogImageCheck[1],
               (unsigned)without, (unsigned)with_fog);
    }
    s_room_fog_of = NULL; /* o jogo monta de novo para a sala dele */
    SceneArena *arena = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    Atmosphere_Apply(ATMOSPHERE_CLEAR);
}

#if defined(PS1_HOTRELOAD) && defined(PS1_SELFTEST_GAMEPLAY)
/*
 * HOTRELOADTEST (só no build ao vivo do gate "hotreload"): a esteira preparou a pasta do PC com (1) a 1ª textura da
 * 1ª sala com a cor 1 da paleta trocada por magenta (7C1Fh) e (2) um EVENTOS.BIN com "quando sinal 77 → ligar_flag 27".
 * O teste confere que o PCDrv está ligado, que a textura carregada é a da pasta do PC (a cor 1 na VRAM é a magenta), e
 * grava VIVO.TXT = versão nova: a consulta tem de perceber e a recarga tem de trazer a sala de volta e os scripts novos
 * (o sinal 77 liga a flag 27).
 */
static void Ps1_HotReloadSelfTest(void) {
    bool pcdrv = HotReload_Active() != 0;
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    bool tex = false;
    uint16_t got = 0;
    if (pcdrv && room && room->texture_count > 0) {
        int n = HotReload_ReadCdFile(room->textures[0], s_live_buf, (int)sizeof(s_live_buf));
        const uint32_t *t = (const uint32_t *)s_live_buf;
        if (n > 20 && t[0] == 0x10 && (t[1] & 8u)) {
            uint16_t cx = (uint16_t)(t[3] & 0xFFFF), cy = (uint16_t)(t[3] >> 16);
            StandardTexture st;
            Assets_LoadTimToVram(room->textures[0], &st);
            static uint16_t px[16] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
            RECT r = { (int16_t)cx, (int16_t)cy, 16, 1 };
            DrawSync(0);
            StoreImage(&r, (uint32_t *)px);
            DrawSync(0);
            got = px[1];
            tex = got == 0x7C1F;
        }
    }
    char v[8] = { '4', '1', 0 };
    uint32_t before = HotReload_Version();
    HotReload_WriteFile("VIVO.TXT", v, 2);
    int changed = HotReload_Poll(30);
    bool applied = changed && HotReload_Apply();
    Script_Post(SCRIPT_EV_SINAL, 77);
    Script_Update(1);
    Script_Update(1);
    bool flag = Script_Flag(27);
    bool ok = pcdrv && tex && changed && HotReload_Version() == 41u && applied && flag;
    if (ok) {
        printf("PS1ENGINE:HOTRELOADTEST OK PCDrv ligado; textura da pasta do PC (cor 1=%04X); versao %u -> %u percebida; sala e scripts recarregados (sinal 77 liga a flag 27)\n",
               (unsigned)got, (unsigned)before, (unsigned)HotReload_Version());
    } else {
        printf("PS1ENGINE:HOTRELOADTEST FAIL pcdrv=%d textura cor 1=%04X versao %u -> %u percebida=%d recarga=%d flag=%d\n", (int)pcdrv,
               (unsigned)got, (unsigned)before, (unsigned)HotReload_Version(), changed, (int)applied, (int)flag);
    }
}
#endif /* #if defined(PS1_HOTRELOAD) && defined(PS1_SELFTEST_GAMEPLAY) */

/*
 * STREAMTEST: carregamento por distância na primeira sala com células. Começa numa ponta (foco a 1 m do começo da sala),
 * confere que estão na memória exatamente as células que encostam no raio de carregamento; anda até a outra ponta
 * carregando uma por vez (como o jogo faz a cada quadro) e confere de novo: as de perto entraram, as longe saíram, nada
 * ficou sem vaga, e as texturas vieram junto com as células que usam.
 */
static int stream_need(const RoomDefinition *r, uint32_t c, int32_t fx, int32_t fz, int32_t slack) {
    const RoomCell *cell = &r->cells[c];
    int32_t dx = (cell->center.vx - fx) >> 4, dz = (cell->center.vz - fz) >> 4;
    int32_t reach = ((r->load_radius + cell->radius) >> 4) + slack;
    return dx * dx + dz * dz < reach * reach;
}

static int stream_consistent(const RoomDefinition *r, int32_t fx, int32_t fz) {
    for (uint32_t c = 0; c < r->cell_count; c++) {
        int res = RoomRender_CellIsResident(c);
        if (stream_need(r, c, fx, fz, 0) && !res) return 0;  /* faltou uma de perto */
        if (res && !stream_need(r, c, fx, fz, 64)) return 0; /* ficou uma longe (além da folga de 1 m) */
    }
    return 1;
}

static void Ps1_StreamSelfTest(void) {
    const RoomDefinition *big = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount && !big; i++) {
        if (g_WorldRooms[i].cell_count > 0) big = &g_WorldRooms[i];
    }
    if (!big) {
        printf("PS1ENGINE:STREAMTEST SKIP nenhuma sala com carregamento por distancia\n");
        return;
    }
    int32_t z0 = big->aabbs[0].min.vz + 1024, z1 = big->aabbs[0].max.vz - 1024;
    SceneArena *spare = SceneManager_GetStagingArena();
    RoomRender_SetFocus(0, 0, z0);
    if (RoomRender_Activate(big, spare->base_ptr, (uint32_t)spare->capacity) <= 0) {
        printf("PS1ENGINE:STREAMTEST FAIL sala %u nao carregou\n", (unsigned)big->id);
        return;
    }
    uint32_t start = RoomRender_CellsResident(), tex_start = RoomRender_TexturesLoaded();
    int ok_start = stream_consistent(big, 0, z0);
    int last_loaded = RoomRender_CellIsResident(big->cell_count - 1); /* a do outro lado não pode estar na memória */
    uint32_t drawn = 0, chunks = 0;
    uint16_t lines = 0;
    Atmosphere_ApplyWithFogColor((AtmospherePreset)big->atmosphere, big->fog_near, big->fog_far, big->fog_color);
    cull_draw(1, &drawn, &lines, &chunks);
    /* anda até a outra ponta, 1 m por passo, uma célula por passo no máximo (como um quadro do jogo) */
    uint32_t loads = 0;
    for (int32_t z = z0; z <= z1; z += 1024) {
        RoomRender_SetFocus(0, 0, z);
        loads += (uint32_t)RoomRender_Stream(1);
    }
    while (RoomRender_Stream(1) > 0) loads++;
    uint32_t end = RoomRender_CellsResident(), tex_end = RoomRender_TexturesLoaded();
    int ok_end = stream_consistent(big, 0, z1);
    int first_gone = !RoomRender_CellIsResident(0);
    bool ok = ok_start && ok_end && !last_loaded && first_gone && start > 0 && start < big->cell_count && drawn > 0 &&
              RoomRender_CellsNoSlot() == 0 && loads > 0 && tex_end >= tex_start;
    printf(ok ? "PS1ENGINE:STREAMTEST OK sala=%u celulas=%u vagas=%u inicio=%u na memoria fim=%u carregadas no caminho=%u texturas %u->%u desenhados=%u (%u linhas)\n"
              : "PS1ENGINE:STREAMTEST FAIL sala=%u celulas=%u vagas=%u inicio=%u fim=%u cargas=%u tex %u->%u tri=%u linhas=%u\n",
           (unsigned)big->id, (unsigned)big->cell_count, (unsigned)RoomRender_CellSlots(), (unsigned)start, (unsigned)end,
           (unsigned)loads, (unsigned)tex_start, (unsigned)tex_end, (unsigned)drawn, (unsigned)lines);
    if (!ok) printf("PS1ENGINE:STREAMTEST detalhe inicio_ok=%d fim_ok=%d ultima_carregada=%d primeira_saiu=%d sem_vaga=%u\n", ok_start,
                    ok_end, last_loaded, first_gone, (unsigned)RoomRender_CellsNoSlot());
    SceneArena *arena = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    Atmosphere_Apply(ATMOSPHERE_CLEAR);
}

/*
 * EXPRTEST (DT-312, 22/10): o "quando sinal 92" do jogo de referência faz "expressao "sorriso"": o rosto com textura (o
 * do editor de personagem, DT-233; o mesmo modelo do ROSTOTEST, que no jogo é o jogador) passa da neutra para o sorriso,
 * o mesmo U do Character_SetExpression. SKIP sem o rosto com a expressão "sorriso" (o jogo de referência não tem; a
 * rodada do editor de personagem do gate tem).
 */
static void Ps1_ExprSelfTest(void) {
    int handler = 0;
    for (uint32_t i = 0; i < g_ScriptHandlerCount; i++) handler |= g_ScriptHandlers[i].event == SCRIPT_EV_SINAL && g_ScriptHandlers[i].arg == 92;
    const CharModel *m = &g_CharFaceCount && g_CharFaces && g_CharFaceCount > 0 ? &g_Characters[g_CharFaces[0].character] : NULL;
    int k = m ? Character_FindExpression(m, "sorriso") : -1;
    if (!handler || k <= 0) {
        printf("PS1ENGINE:EXPRTEST SKIP sem o rosto com a expressao sorriso (editor de personagem, DT-233) ou sem o quando sinal 92\n");
        return;
    }
    CharInstance rosto, esperado;
    Character_Init(&rosto, m);
    Character_SetExpression(&rosto, 0);
    uint8_t u0 = Character_FaceUOffset(&rosto);
    Character_Init(&esperado, m);
    Character_SetExpression(&esperado, (uint8_t)k);
    uint8_t ue = Character_FaceUOffset(&esperado);
    Script_NewGame();
    Script_Post(SCRIPT_EV_SINAL, 92);
    for (int i = 0; i < 3; i++) Script_Update(1);
    apply_script_expression_to(&rosto);
    uint8_t u1 = Character_FaceUOffset(&rosto);
    int ok = u1 == ue && u1 != u0;
    if (ok) {
        printf("PS1ENGINE:EXPRTEST OK expressao \"sorriso\" pelo script: o rosto de %s foi do U+%u para o U+%u (a expressao %d)\n",
               m->name, (unsigned)u0, (unsigned)u1, k);
    } else {
        printf("PS1ENGINE:EXPRTEST FAIL o rosto de %s ficou no U+%u (neutra U+%u, esperado U+%u da expressao %d)\n",
               m->name, (unsigned)u1, (unsigned)u0, (unsigned)ue, k);
    }
    Script_NewGame();
}

/*
 * SEAMLESS2TEST (item 59b): uma sala de teste com duas portas sem tela de carregamento (para duas outras salas do
 * jogo). Perto da 1ª, a abertura mostra a sala dela; perto da 2ª, a sala dela, lida em segundo plano: o jogo segue
 * quadro a quadro (nenhuma chamada passa de 60 linhas, menos de 1/4 do quadro a 60 fps), as texturas vão em pedaços.
 */
static void Ps1_Seamless2SelfTest(void) {
    const RoomDefinition *a = SceneManager_GetActiveRoom(), *r1 = NULL, *r2 = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (!a || r->id == a->id || !r->tmd_asset_name || r->cell_count != 0) continue;
        if (!r1) r1 = r;
        else if (!r2) r2 = r;
    }
    if (!a || !r1 || !r2) {
        printf("PS1ENGINE:SEAMLESS2TEST SKIP precisa de tres salas inteiras\n");
        return;
    }
    static PortalDefinition fp[2];
    static RoomDefinition fa;
    memset(fp, 0, sizeof(fp));
    for (int k = 0; k < 2; k++) {
        fp[k].target_room_id = k == 0 ? r1->id : r2->id;
        fp[k].transition_type = ROOM_TRANSITION_SEAMLESS;
        int16_t x = (int16_t)(k == 0 ? -8192 : 8192);
        for (int q = 0; q < 4; q++) {
            fp[k].opening[q].vx = x;
            fp[k].opening[q].vy = (int16_t)(q < 2 ? -2048 : 0);
            fp[k].opening[q].vz = (int16_t)(q == 0 || q == 3 ? -512 : 512);
        }
    }
    fa = *a;
    fa.portals = fp;
    fa.portal_count = 2;
    RoomRender_ClearLink();
    s_seam_portal = NULL;
    s_seam_known_id = 0;
    s_job.state = SEAMJOB_IDLE;
    s_job_worst = 0;
    s_job_slices = 0;
    uint32_t reads0 = s_seam_reads;
    SVECTOR perto1 = { -7000, 0, 0, 0 }, perto2 = { 7000, 0, 0, 0 };
    uint32_t q1 = 0, q2 = 0;
    for (q1 = 0; q1 < 900u && !(RoomRender_LinkRoom() == r1 && s_job.state == SEAMJOB_IDLE); q1++) {
        SeamlessUpdate(&fa, &perto1);
        VSync(0);
    }
    bool primeira = RoomRender_LinkRoom() == r1;
    for (q2 = 0; q2 < 900u && !(RoomRender_LinkRoom() == r2 && s_job.state == SEAMJOB_IDLE); q2++) {
        SeamlessUpdate(&fa, &perto2);
        VSync(0);
    }
    bool segunda = RoomRender_LinkRoom() == r2;
    uint32_t leituras = s_seam_reads - reads0;
    RoomRender_ClearLink();
    s_seam_portal = NULL;
    s_seam_known_id = 0;
    bool ok = primeira && segunda && leituras == 2u && s_job_worst <= 60u;
    if (ok)
        printf("PS1ENGINE:SEAMLESS2TEST OK a porta mais perto: sala %u em %u quadros, depois a %u em %u quadros, lidas em segundo plano (%u pedacos de textura); o pior quadro do trabalho %u linhas\n",
               (unsigned)r1->id, (unsigned)q1, (unsigned)r2->id, (unsigned)q2, (unsigned)s_job_slices, (unsigned)s_job_worst);
    else
        printf("PS1ENGINE:SEAMLESS2TEST FAIL primeira=%d (%u quadros) segunda=%d (%u quadros) leituras=%u pior=%u linhas\n", (int)primeira,
               (unsigned)q1, (int)segunda, (unsigned)q2, (unsigned)leituras, (unsigned)s_job_worst);
}

/*
 * SEAMLESS3TEST (item 59c): o fundo da abertura. Com a sala de lá pronta e perto, ela é desenhada; com o quadro
 * anterior acima de 90% do orçamento, vai o fundo (1 polígono) e custa menos; com a abertura além da neblina, também o
 * fundo; durante a leitura em segundo plano, o fundo na abertura da porta lida.
 */
static void Ps1_Seamless3SelfTest(void) {
    const RoomDefinition *a = SceneManager_GetActiveRoom(), *b = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount && !b; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (a && r->id != a->id && r->tmd_asset_name && r->cell_count == 0) b = r;
    }
    if (!a || !b) {
        printf("PS1ENGINE:SEAMLESS3TEST SKIP precisa de duas salas inteiras\n");
        return;
    }
    SceneArena *act = SceneManager_GetActiveArena();
    RoomRender_Activate(a, act->base_ptr, (uint32_t)act->capacity);
    const MATRIX *v = RoomRender_View();
    int32_t cam[3], f[3], rt[3], up[3];
    for (int k = 0; k < 3; k++) {
        cam[k] = -((v->m[0][k] * v->t[0] + v->m[1][k] * v->t[1] + v->m[2][k] * v->t[2]) >> 12);
        rt[k] = v->m[0][k];
        up[k] = v->m[1][k];
        f[k] = v->m[2][k];
    }
    static PortalDefinition fp;
    static RoomDefinition fa;
    memset(&fp, 0, sizeof(fp));
    fp.target_room_id = b->id;
    fp.transition_type = ROOM_TRANSITION_SEAMLESS;
    static const int sx[4] = { -1, 1, 1, -1 }, sy[4] = { -1, -1, 1, 1 };
    for (int q = 0; q < 4; q++)
        for (int k = 0; k < 3; k++) {
            int32_t val = cam[k] + ((f[k] * 3072) >> 12) + ((rt[k] * 1024 * sx[q]) >> 12) + ((up[k] * 1024 * sy[q]) >> 12);
            if (k == 0) fp.opening[q].vx = (int16_t)val;
            else if (k == 1) fp.opening[q].vy = (int16_t)val;
            else fp.opening[q].vz = (int16_t)val;
        }
    const RoomAABB *bb = &b->aabbs[0];
    fp.link_offset.vx = (int16_t)(cam[0] + ((f[0] * 5120) >> 12) - (bb->min.vx + bb->max.vx) / 2);
    fp.link_offset.vy = (int16_t)(cam[1] - (bb->min.vy + bb->max.vy) / 2);
    fp.link_offset.vz = (int16_t)(cam[2] + ((f[2] * 5120) >> 12) - (bb->min.vz + bb->max.vz) / 2);
    fa = *a;
    fa.portals = &fp;
    fa.portal_count = 1;
    s_seam_known_id = 0;
    SeamlessPrepare(&fa);
    DRAWENV *de = &s_draw_env[0];
    uint32_t off;
    uint16_t mark, c_link, c_fill;
    /* perto e barato: a sala */
    uint32_t links0 = s_seam_links, fills0 = s_seam_fills;
    s_last_frame_lines = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    mark = Profiler_Mark();
    SeamlessDrawOpening(s_ot[0], s_prim_pool[0], &off, (int16_t)de->clip.x, (int16_t)de->clip.y, (int16_t)de->clip.w, (int16_t)de->clip.h);
    c_link = Profiler_GetRasterScanlines(mark);
    bool sala = s_seam_links == links0 + 1u && s_seam_fills == fills0;
    /* o quadro anterior caro: o fundo, mais barato */
    s_last_frame_lines = seam_budget();
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    mark = Profiler_Mark();
    SeamlessDrawOpening(s_ot[0], s_prim_pool[0], &off, (int16_t)de->clip.x, (int16_t)de->clip.y, (int16_t)de->clip.w, (int16_t)de->clip.h);
    c_fill = Profiler_GetRasterScanlines(mark);
    bool caro = s_seam_fills == fills0 + 1u && s_seam_links == links0 + 1u && off == sizeof(POLY_G4) && c_fill < c_link;
    /* além da neblina (a neblina de 2 a 2,5 m; a abertura a 3 m): o fundo */
    s_last_frame_lines = 0;
    Atmosphere_ApplyWithFog(ATMOSPHERE_CLEAR, 2048, 2560);
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    SeamlessDrawOpening(s_ot[0], s_prim_pool[0], &off, (int16_t)de->clip.x, (int16_t)de->clip.y, (int16_t)de->clip.w, (int16_t)de->clip.h);
    bool neblina = s_seam_fills == fills0 + 2u && s_seam_links == links0 + 1u;
    Atmosphere_ApplyWithFogColor((AtmospherePreset)a->atmosphere, a->fog_near, a->fog_far, a->fog_color);
    /* lendo em segundo plano: o fundo na abertura da porta lida */
    RoomRender_ClearLink();
    s_seam_portal = NULL;
    s_job.state = SEAMJOB_TMD;
    s_job.p = &fp;
    s_job.b = b;
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    SeamlessDrawOpening(s_ot[0], s_prim_pool[0], &off, (int16_t)de->clip.x, (int16_t)de->clip.y, (int16_t)de->clip.w, (int16_t)de->clip.h);
    bool lendo = s_seam_fills == fills0 + 3u;
    s_job.state = SEAMJOB_IDLE;
    s_seam_known_id = 0;
    s_last_frame_lines = 0;
    bool ok = sala && caro && neblina && lendo;
    if (ok)
        printf("PS1ENGINE:SEAMLESS3TEST OK perto: a sala (%u linhas); quadro caro, alem da neblina e lendo: o fundo da abertura (1 poligono, %u linhas)\n",
               (unsigned)c_link, (unsigned)c_fill);
    else
        printf("PS1ENGINE:SEAMLESS3TEST FAIL sala=%d caro=%d (%u x %u linhas) neblina=%d lendo=%d\n", (int)sala, (int)caro, (unsigned)c_link,
               (unsigned)c_fill, (int)neblina, (int)lendo);
}

/*
 * SEAMLESSTEST (item 59a): a porta sem tela de carregamento com duas salas do jogo. Uma porta de teste com a abertura
 * (2 x 2 m) a 3 m da câmera da sala A e a sala B logo atrás dela: a sala B é lida do CD uma vez e desenhada pela
 * abertura, recortada no retângulo dela na tela (menor que a tela); de costas para a abertura, nada; ao passar, a sala
 * B vira a ativa sem ler o CD (o TMD aproveitado), o jogador muda de origem pela porta e a sala A é vista de volta pela
 * porta de lá sem ler o CD. No fim, a sala inicial volta.
 */
static void Ps1_SeamlessSelfTest(void) {
    const RoomDefinition *a = SceneManager_GetActiveRoom(), *b = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount && !b; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (a && r->id != a->id && r->tmd_asset_name && r->cell_count == 0) b = r;
    }
    if (!a || !a->tmd_asset_name || a->cell_count != 0 || !b) {
        printf("PS1ENGINE:SEAMLESSTEST SKIP precisa de duas salas inteiras\n");
        return;
    }
    SceneArena *act = SceneManager_GetActiveArena();
    RoomRender_Activate(a, act->base_ptr, (uint32_t)act->capacity);
    const MATRIX *v = RoomRender_View();
    /* a câmera no mundo: a posição (-R^T t) e os eixos (as linhas de R: direita, baixo, frente) */
    int32_t cam[3], f[3], rt[3], up[3];
    for (int k = 0; k < 3; k++) {
        cam[k] = -((v->m[0][k] * v->t[0] + v->m[1][k] * v->t[1] + v->m[2][k] * v->t[2]) >> 12);
        rt[k] = v->m[0][k];
        up[k] = v->m[1][k];
        f[k] = v->m[2][k];
    }
    static PortalDefinition fp, fq;
    static RoomDefinition fa, fb;
    memset(&fp, 0, sizeof(fp));
    fp.target_room_id = b->id;
    fp.transition_type = ROOM_TRANSITION_SEAMLESS;
    int32_t c[3];
    for (int k = 0; k < 3; k++) c[k] = cam[k] + ((f[k] * 3072) >> 12);
    static const int sx[4] = { -1, 1, 1, -1 }, sy[4] = { -1, -1, 1, 1 };
    for (int q = 0; q < 4; q++) {
        int32_t pnt[3];
        for (int k = 0; k < 3; k++) pnt[k] = c[k] + ((rt[k] * 1024 * sx[q]) >> 12) + ((up[k] * 1024 * sy[q]) >> 12);
        fp.opening[q].vx = (int16_t)pnt[0];
        fp.opening[q].vy = (int16_t)pnt[1];
        fp.opening[q].vz = (int16_t)pnt[2];
    }
    const RoomAABB *bb = &b->aabbs[0];
    int32_t bc[3] = { (bb->min.vx + bb->max.vx) / 2, (bb->min.vy + bb->max.vy) / 2, (bb->min.vz + bb->max.vz) / 2 };
    fp.link_offset.vx = (int16_t)(c[0] + ((f[0] * 2048) >> 12) - bc[0]);
    fp.link_offset.vy = (int16_t)(c[1] - bc[1]);
    fp.link_offset.vz = (int16_t)(c[2] + ((f[2] * 2048) >> 12) - bc[2]);
    fa = *a;
    fa.portals = &fp;
    fa.portal_count = 1;
    s_seam_known_id = 0;
    uint32_t reads0 = s_seam_reads;
    SeamlessPrepare(&fa);
    bool lida = s_seam_reads == reads0 + 1u && RoomRender_LinkRoom() == b;
    /* pela abertura: a sala B desenhada e recortada num retângulo menor que a tela */
    DRAWENV *de = &s_draw_env[0];
    ClearOTagR(s_ot[0], OT_LENGTH);
    uint32_t off = 0;
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    uint16_t mark = Profiler_Mark();
    uint32_t pela = RoomRender_DrawLink(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE, (int16_t)de->clip.x, (int16_t)de->clip.y,
                                        (int16_t)de->clip.w, (int16_t)de->clip.h);
    uint16_t custo = Profiler_GetRasterScanlines(mark);
    int16_t rx, ry, rw, rh;
    RoomRender_LinkRect(&rx, &ry, &rw, &rh);
    bool recorte = pela > 0 && rw > 0 && rh > 0 && rw < de->clip.w && rh < de->clip.h;
    /* de costas para a abertura: a vista virada 180 graus no mesmo lugar */
    static MATRIX back;
    back = *v;
    for (int k = 0; k < 3; k++) {
        back.m[0][k] = (int16_t)-v->m[0][k];
        back.m[2][k] = (int16_t)-v->m[2][k];
    }
    for (int r = 0; r < 3; r++) back.t[r] = -((back.m[r][0] * cam[0] + back.m[r][1] * cam[1] + back.m[r][2] * cam[2]) >> 12);
    RoomRender_SetViewOverride(&back);
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    uint32_t costas = RoomRender_DrawLink(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE, (int16_t)de->clip.x, (int16_t)de->clip.y,
                                          (int16_t)de->clip.w, (int16_t)de->clip.h);
    RoomRender_SetViewOverride(NULL);
    /* passar pela porta: a sala B entra sem ler o CD e o jogador muda de origem */
    fix16_t px = 0, py = 0, pz = 0;
    uint32_t pre0 = RoomRender_PreloadedUsed(), cross0 = s_seam_crossings;
    bool passou = SeamlessCross(&fp, &px, &py, &pz) && SceneManager_GetActiveRoom() == b && s_seam_crossings == cross0 + 1u &&
                  px == -UnitsToFix16(fp.link_offset.vx) && pz == -UnitsToFix16(fp.link_offset.vz);
    act = SceneManager_GetActiveArena();
    RoomRender_Activate(b, act->base_ptr, (uint32_t)act->capacity);
    bool aproveitou = RoomRender_PreloadedUsed() == pre0 + 1u;
    /* a sala A vista de volta pela porta de lá, sem ler o CD */
    memset(&fq, 0, sizeof(fq));
    fq.target_room_id = a->id;
    fq.transition_type = ROOM_TRANSITION_SEAMLESS;
    for (int q = 0; q < 4; q++) fq.opening[q] = fp.opening[q];
    fq.link_offset.vx = (int16_t)-fp.link_offset.vx;
    fq.link_offset.vy = (int16_t)-fp.link_offset.vy;
    fq.link_offset.vz = (int16_t)-fp.link_offset.vz;
    fb = *b;
    fb.portals = &fq;
    fb.portal_count = 1;
    uint32_t reads1 = s_seam_reads;
    SeamlessPrepare(&fb);
    bool volta = s_seam_reads == reads1 && RoomRender_LinkRoom() == a;
    /* a sala inicial de volta, como os outros autotestes esperam */
    RoomRender_ClearLink();
    s_seam_known_id = 0;
    s_seam_portal = NULL;
    SceneManager_PrepareRoom(StartRoomId());
    SceneManager_SwapArenas();
    act = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), act->base_ptr, (uint32_t)act->capacity);
    bool ok = lida && recorte && costas == 0 && passou && aproveitou && volta;
    if (ok)
        printf("PS1ENGINE:SEAMLESSTEST OK salas %u e %u: a do outro lado lida 1 vez e desenhada pela abertura (%u tri, %u pedacos fora da abertura, recorte %dx%d em %d,%d; %u linhas); de costas nada; passou sem ler o CD e viu a de volta sem ler\n",
               (unsigned)a->id, (unsigned)b->id, (unsigned)pela, (unsigned)RoomRender_LinkCulled(), rw, rh, rx, ry, (unsigned)custo);
    else
        printf("PS1ENGINE:SEAMLESSTEST FAIL lida=%d recorte=%d (%u tri, %dx%d; pedacos de B %u, fora %u) costas=%u passou=%d aproveitou=%d volta=%d\n", (int)lida,
               (int)recorte, (unsigned)pela, rw, rh, (unsigned)b->chunk_count, (unsigned)RoomRender_LinkCulled(), (unsigned)costas, (int)passou,
               (int)aproveitou, (int)volta);
}

/*
 * IKINIMIGOTEST (DT-361, 22/10): o IK dos pés num inimigo com pernas (a tabela g_CharLegs), numa sala de teste com o chão
 * 20 cm acima dos pés: cada perna sobe (as pernas resolvidas no próximo desenho são as do modelo) e o corpo não desce
 * (nenhum chão mais baixo). O custo: 6 desenhos com o IK contra 6 sem, em linhas de varredura (Timer 1): o que um
 * inimigo perto custa a mais por quadro (a sala aceita até 6).
 */
static void Ps1_EnemyIkSelfTest(void) {
    const CharModel *m = NULL;
    /* o inimigo com mais pernas (o jogador fica de fora: o IKPESTEST já mede ele). 29/10: pelo modelo do jogador, não
     * pelo s_has_player_char: este teste roda antes do PlayerCharacter_Init, e o Hollow Creek media a Claire aqui */
    const CharModel *jogador = PlayerCharacter_Model();
    uint32_t mais = 0;
    for (uint32_t i = 0; &g_CharLegs && &g_CharLegSetCount && i < g_CharLegSetCount; i++) {
        const CharModel *c = &g_Characters[g_CharLegs[i].character];
        if (c == jogador) continue;
        if (g_CharLegs[i].leg_count > mais) {
            mais = g_CharLegs[i].leg_count;
            m = c;
        }
    }
    if (!m) {
        printf("PS1ENGINE:IKINIMIGOTEST SKIP nenhum inimigo com pernas para o IK (tabela g_CharLegs)\n");
        return;
    }
    static const RoomCollider chao = { -8192, -8192, 8192, 8192, -205, 0, 0, COLLIDER_PISO };
    static RoomDefinition sala;
    sala.collider_count = 1;
    sala.colliders = &chao;
    Combat_Init(100);
    int idx = Combat_SpawnEnemy(m, 0, 0, 3 * 1024, 0, -4096);
    const Enemy *e = Combat_GetEnemy((uint32_t)idx);
    if (!e || !Character_Require(m)) {
        printf("PS1ENGINE:IKINIMIGOTEST FAIL o inimigo '%s' nao nasceu ou nao carregou\n", m->name);
        Combat_Init(100);
        return;
    }
    MATRIX world = { { { (int16_t)e->fz, 0, (int16_t)e->fx }, { 0, 4096, 0 }, { (int16_t)-e->fx, 0, (int16_t)e->fz } }, { e->x, e->y, e->z } };
    int32_t y0 = world.t[1];
    uint32_t s0 = Character_IkSolves();
    int legs = Combat_EnemyFootIK(e, &sala, &world);
    uint32_t off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    Character_Draw(&e->anim, &world, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    uint32_t solved = Character_IkSolves() - s0;
    int body_kept = world.t[1] == y0;
    /* o custo: 6 inimigos com e sem o IK. 29/10: 3 rodadas de cada, a menor de cada lado (uma interrupção no meio de
     * uma rodada soma linhas que não são do IK: o "com" do Otis variava de 588 a 599 linhas com o "sem" parado em 522-525).
     * 03/11: 12 desenhos (2 vezes os 6) e o teto em dobro: cada lado da conta arredonda para a linha de varredura, e com 6
     * desenhos o Arthur ficava em 72 ou 73 de 72 conforme o disco (o mesmo EXE), sem o IK mudar. Com 12, a linha do
     * arredondamento pesa a metade e o teto por perna é o mesmo */
    int32_t com = 0x7FFFFFFF, sem = 0x7FFFFFFF;
    for (int rodada = 0; rodada < 3; rodada++) {
        uint16_t mark = Profiler_Mark();
        for (int i = 0; i < 12; i++) {
            MATRIX w = { { { (int16_t)e->fz, 0, (int16_t)e->fx }, { 0, 4096, 0 }, { (int16_t)-e->fx, 0, (int16_t)e->fz } }, { e->x, e->y, e->z } };
            Combat_EnemyFootIK(e, &sala, &w);
            off = 0;
            ClearOTagR(s_ot[0], OT_LENGTH);
            Character_Draw(&e->anim, &w, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
        }
        int32_t c1 = (int32_t)Profiler_GetRasterScanlines(mark);
        if (c1 < com) com = c1;
        mark = Profiler_Mark();
        for (int i = 0; i < 12; i++) {
            MATRIX w = { { { (int16_t)e->fz, 0, (int16_t)e->fx }, { 0, 4096, 0 }, { (int16_t)-e->fx, 0, (int16_t)e->fz } }, { e->x, e->y, e->z } };
            off = 0;
            ClearOTagR(s_ot[0], OT_LENGTH);
            Character_Draw(&e->anim, &w, RoomRender_View(), s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
        }
        int32_t s1 = (int32_t)Profiler_GetRasterScanlines(mark);
        if (s1 < sem) sem = s1;
    }
    int32_t extra = com > sem ? com - sem : 0;
    extra = (extra + 1) / 2; /* 03/11: os 12 desenhos de volta à conta de 6 (o teto e a mensagem seguem em 6) */
    /* o orçamento: até 5 linhas por perna, por inimigo, com todas as pernas no degrau (medido ~4,25 no Cão de 4 pernas:
     * a conta da perna, ~2,65 pelo IKPESTEST, mais a pose da canela e o chão de cada sola); no chão plano nenhuma perna é
     * resolvida. O jogo só faz o IK no inimigo mais perto por quadro (ENEMY_IK_MAX) */
    /* o teto: 6 linhas por perna por desenho. Era 5, medido com a CPU mais rápida que a do console (DT-424: no tempo
     * do console, o Interpretador, os 6 desenhos custam ~110 linhas a mais com 4 pernas, e uma rodada passou de 120) */
    int ok = legs > 0 && solved == (uint32_t)legs && body_kept && extra <= 6 * 6 * legs;
    printf(ok ? "PS1ENGINE:IKINIMIGOTEST OK %s: %d pernas subiram no chao de 20 cm (o corpo ficou), 6 desenhos com o IK: %d linhas a mais (%d com, %d sem); o jogo faz o IK so no mais perto por quadro\n"
              : "PS1ENGINE:IKINIMIGOTEST FAIL %s: pernas=%d resolvidas=%d corpo_ficou=%d custo de 6: %d linhas (%d com, %d sem)\n",
           m->name, legs, ok ? (int)extra : (int)solved, ok ? (int)com : body_kept, ok ? (int)sem : (int)extra, (int)com, (int)sem);
    Combat_Init(100);
}

/*
 * FOGOTEST (29/10, a morte pelo fogo): o 1º inimigo do jogo pega fogo por 1 s (o "queimar_inimigos" do roteiro), com o
 * jogador a 3 m: as línguas de fogo sobem dele, o corpo vai escurecendo (no meio, entre 0 e 255), não ataca, morre no
 * fim do tempo com o corpo em carvão (255), e a luz do modelo queimado tem menos verde e azul que a do normal.
 */
/*
 * ZONACLIPTEST (29/10): o clipe do golpe pela parte do corpo: sem o clipe da parte, o padrão; com ele (o primeiro
 * personagem que tiver algum "ser atingido <parte>"), o dele; fora das partes, o padrão.
 */
static void Ps1_ZoneClipSelfTest(void) {
    static const char *const partes[5] = { NULL, "ser atingido cabeca", "ser atingido tronco", "ser atingido braco", "ser atingido perna" };
    int ok = 1, achou = 0;
    for (uint32_t i = 0; i < g_CharacterCount; i++) {
        const CharModel *m = &g_Characters[i];
        for (uint8_t z = 0; z <= HIT_ZONE_LEG + 1u; z++) {
            int esperado = (z >= HIT_ZONE_HEAD && z <= HIT_ZONE_LEG) ? Character_FindClip(m, partes[z]) : -1;
            if (esperado >= 0) achou++;
            if (Combat_ZoneHitClip(m, z, 7) != (esperado >= 0 ? esperado : 7)) ok = 0;
        }
    }
    printf(ok ? "PS1ENGINE:ZONACLIPTEST OK %u clipes de golpe por parte do corpo nos personagens; sem eles, o ser atingido de sempre\n"
              : "PS1ENGINE:ZONACLIPTEST FAIL (%u clipes por parte)\n", (unsigned)achou);
}

static void Ps1_FireSelfTest(void) {
    const CharModel *m = NULL;
    const CharModel *jogador = PlayerCharacter_Model();
    for (uint32_t i = 0; i < g_CharacterCount && !m; i++)
        if (&g_Characters[i] != jogador && g_Characters[i].clip_count > 0) m = &g_Characters[i];
    if (!m) {
        printf("PS1ENGINE:FOGOTEST SKIP nenhum inimigo\n");
        return;
    }
    static RoomDefinition sala;
    Combat_Init(100);
    Impact_Clear();
    int idx = Combat_SpawnEnemy(m, 0, 0, 3 * 1024, 0, -4096);
    const Enemy *e = Combat_GetEnemy((uint32_t)idx);
    if (idx < 0 || !e) {
        printf("PS1ENGINE:FOGOTEST FAIL o inimigo '%s' nao nasceu\n", m->name);
        return;
    }
    int32_t vida0 = Combat_PlayerHealth();
    Combat_BurnEnemy((uint32_t)idx, 1000u);
    uint32_t fogo_max = 0;
    uint8_t meio = 0;
    for (int f = 0; f < 90; f++) {
        Combat_Update(&sala, 0, 0, 0, 0, 4096, false, 1, 60);
        (void)Impact_Draw(NULL, NULL, 0, NULL, NULL, 0, 1); /* só anda as partículas */
        uint32_t n = Impact_AliveKind(IMPACT_FOGO);
        if (n > fogo_max) fogo_max = n;
        if (f == 30) meio = e->burn;
    }
    int morto = e->state == ENEMY_DEAD, carvao = e->burn == 255, brasas = Impact_AliveKind(IMPACT_FOGO) > 0;
    int sem_golpe = Combat_PlayerHealth() == vida0;
    MATRIX w = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { e->x, e->y, e->z } };
    RoomRender_SetModelBurn(0);
    RoomRender_BeginModelLight(&w);
    int32_t luz0 = RoomRender_ModelLightGB();
    RoomRender_EndModelLight();
    RoomRender_SetModelBurn(255);
    RoomRender_BeginModelLight(&w);
    int32_t luz1 = RoomRender_ModelLightGB();
    RoomRender_EndModelLight();
    RoomRender_SetModelBurn(0);
    int ok = fogo_max > 0 && meio > 0 && meio < 255 && morto && carvao && brasas && sem_golpe && luz1 < luz0;
    printf(ok ? "PS1ENGINE:FOGOTEST OK %s: ate %u linguas de fogo, o corpo em %u/255 no meio e carvao no fim, morreu em 1 s sem golpear; a luz verde+azul %d -> %d\n"
              : "PS1ENGINE:FOGOTEST FAIL %s: fogo=%u meio=%u morto=%d carvao=%d brasas=%d sem_golpe=%d luz %d -> %d\n",
           m->name, (unsigned)fogo_max, (unsigned)meio, ok ? (int)luz0 : morto, ok ? (int)luz1 : carvao, brasas, sem_golpe, (int)luz0, (int)luz1);
    Combat_Init(100);
    Impact_Clear();
}

/* o número do nome (o FNV-1a de 32 bits do ScriptCompiler.NomeHash; 0 vira 1) */
static uint32_t selftest_name_hash(const char *s) {
    uint32_t h = 2166136261u;
    for (; *s; s++) {
        h ^= (uint8_t)*s;
        h *= 16777619u;
    }
    return h ? h : 1u;
}

static void Ps1_ScriptObjSelfTest(void) {
    const RoomDefinition *r1 = RoomState_Room(1), *r3 = RoomState_Room(3);
    int bau = RoomState_FindEntity(r1, selftest_name_hash("Bau"));
    int handler = 0;
    for (uint32_t i = 0; i < g_ScriptHandlerCount; i++) handler |= g_ScriptHandlers[i].event == SCRIPT_EV_SINAL && g_ScriptHandlers[i].arg == 90;
    if (bau < 0 || !handler || !r3 || r3->light.point_count < 2) {
        printf("PS1ENGINE:SCRIPTOBJTEST SKIP o projeto nao tem o Bau na sala 1, a sala 3 com 2 luzes ou o quando sinal 90\n");
        return;
    }
    RoomState_Reset();
    SceneArena *spare = SceneManager_GetStagingArena();
    RoomRender_Activate(r1, spare->base_ptr, (uint32_t)spare->capacity);
    /* a caixa de colisão do baú (a que veio da entidade) e uma linha que a atravessa na altura do meio */
    const RoomCollider *box = NULL;
    for (uint32_t i = 0; i < r1->collider_count && !box; i++) {
        if (COLLIDER_ENTITY(&r1->colliders[i]) == (uint32_t)(bau + 1)) box = &r1->colliders[i];
    }
    int32_t lz = box ? (box->z0 + box->z1) / 2 : 0, ly = box ? (box->y0 + box->y1) / 2 : 0;
    int los0 = box ? Collision_LineOfSight(r1, box->x0 - 256, lz, box->x1 + 256, lz, ly) : 0;
    uint32_t d0, d1, c0, c1;
    uint16_t l;
    cull_draw(1, &d0, &l, &c0);
    MATRIX tmp;
    const MATRIX *w0 = RoomRender_EntityWorld((uint32_t)bau, &tmp);
    MATRIX antes = *w0;

    Script_NewGame();
    Script_Post(SCRIPT_EV_SINAL, 90);
    for (int k = 0; k < 4; k++) Script_Update(1);
    int hidden = RoomState_Hidden(r1->id, (uint32_t)bau);
    cull_draw(1, &d1, &l, &c1);
    int gone = d1 + c1 < d0 + c0;
    int los1 = box ? Collision_LineOfSight(r1, box->x0 - 256, lz, box->x1 + 256, lz, ly) : 1;
    /* o giro: a metade em 15 quadros, o exato em 30, e para */
    RoomState_Update(15);
    int32_t a15 = RoomState_Angle(r1->id, (uint32_t)bau);
    RoomState_Update(15);
    int32_t a30 = RoomState_Angle(r1->id, (uint32_t)bau);
    RoomState_Update(5);
    int spin_ok = a15 == 512 && a30 == 1024 && RoomState_Angle(r1->id, (uint32_t)bau) == 1024 && RoomState_Spinning() == 0;
    const MATRIX *w1 = RoomRender_EntityWorld((uint32_t)bau, &tmp);
    int turned = memcmp(w1->m, antes.m, sizeof(antes.m)) != 0 && w1->t[0] == antes.t[0] && w1->t[2] == antes.t[2];
    /* a luz: a sala 3 entra com a 2 apagada; acesa com ela ativa, a luz pronta é refeita na hora */
    uint8_t all3 = (uint8_t)((1u << (r3->light.point_count < ROOM_MAX_POINT_LIGHTS ? r3->light.point_count : ROOM_MAX_POINT_LIGHTS)) - 1u);
    RoomRender_Activate(r3, spare->base_ptr, (uint32_t)spare->capacity);
    uint8_t mask_off = RoomRender_PointMask();
    Script_Post(SCRIPT_EV_SINAL, 91);
    for (int k = 0; k < 4; k++) Script_Update(1);
    uint8_t mask_on = RoomRender_PointMask();
    int shown = !RoomState_Hidden(r1->id, (uint32_t)bau);
    int light_ok = RoomState_LightsOff(r3->id) == 0 && mask_off == (all3 & (uint8_t)~2u) && mask_on == all3;
    int box_ok = !box || (!los0 && los1);
    /* a porta do painel de ações: o modelo gira 90 graus nos 32 vblanks da porta, não gira de novo na volta; sem modelo, nada */
    RoomState_Reset();
    static PortalDefinition porta;
    porta.transition_type = ROOM_TRANSITION_DOOR_ANIM;
    porta.door_hash = selftest_name_hash("Bau");
    porta.door_degrees = 90;
    int porta_tem = Porta_GiraModelo(r1, &porta);
    RoomState_Update(16);
    int32_t p16 = RoomState_Angle(r1->id, (uint32_t)bau);
    RoomState_Update(16);
    int32_t p32 = RoomState_Angle(r1->id, (uint32_t)bau);
    int porta_de_novo = Porta_GiraModelo(r1, &porta);
    RoomState_Update(32);
    int32_t p_volta = RoomState_Angle(r1->id, (uint32_t)bau);
    porta.door_hash = selftest_name_hash("Nao existe");
    int porta_sem = Porta_GiraModelo(r1, &porta);
    porta.door_hash = selftest_name_hash("Bau");
    porta.transition_type = ROOM_TRANSITION_INSTANT;
    int porta_instant = Porta_GiraModelo(r1, &porta);
    int porta_ok = porta_tem && porta_de_novo && !porta_sem && !porta_instant && p16 == 512 && p32 == 1024 && p_volta == 1024;
    printf("PS1ENGINE:PORTAMODELO %s 16 vblanks: %d, 32: %d, de novo: %d de 4096; sem modelo: %d, instantanea: %d\n", porta_ok ? "OK" : "FAIL",
           (int)p16, (int)p32, (int)p_volta, porta_sem, porta_instant);
    int ok = hidden && gone && box_ok && spin_ok && turned && light_ok && shown && porta_ok;
    if (ok) {
        printf("PS1ENGINE:SCRIPTOBJTEST OK esconder (desenhados+recortados %u -> %u, colisao %s), girar 90 graus (15 quadros: %d, 30: %d de 4096), apagar_luz 3 2 (mascara %02x, acesa %02x), mostrar\n",
               (unsigned)(d0 + c0), (unsigned)(d1 + c1), box ? "liberada" : "sem caixa", (int)a15, (int)a30, (unsigned)mask_off, (unsigned)mask_on);
    } else {
        printf("PS1ENGINE:SCRIPTOBJTEST FAIL escondeu=%d sumiu=%d (%u -> %u) colisao=%d (%d -> %d) giro %d %d girou=%d luz %02x %02x (esperado %02x e %02x) mostrou=%d\n",
               hidden, gone, (unsigned)(d0 + c0), (unsigned)(d1 + c1), box_ok, los0, los1, (int)a15, (int)a30, turned, (unsigned)mask_off,
               (unsigned)mask_on, (unsigned)(all3 & (uint8_t)~2u), (unsigned)all3, shown);
    }
    RoomState_Reset();
    Script_NewGame();
    SceneArena *arena = SceneManager_GetActiveArena();
    RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
}

/*
 * ITEMTEST: interações sem depender do conteúdo do jogo (uma sala de teste montada aqui):
 *   - mensagem: dentro da área, "Interagir" abre as linhas; de novo, fecha; fora da área, nada;
 *   - item: pega uma vez ("VOCE PEGOU: CHAVE"), a área fica vazia depois;
 *   - porta trancada: sem o item não leva e mostra a mensagem uma vez por chegada; com o item, leva;
 *   - save: os itens vão e voltam pelos flags;
 *   - em todas as salas do jogo, cada entidade ligada a um item some quando o item é pego (DT-405).
 */
/*
 * BLENDTEST (item 52d, 2.5): a mistura de animações e a inclinação do jogador, no console.
 *   1. a mistura de 2 camadas (os quadros k e k+1 do andar) é bit a bit a interpolação entre eles (Character_PoseAt), e
 *      a de 1 camada é a pose de sempre (as contas do CharPoseCodec.Blend, conferidas contra o double no C#);
 *   2. os pesos do blend space: os cantos são os clipes puros e todos somam 4096;
 *   3. correndo pelo controle simulado, os pesos chegam ao correr puro (a mistura desliga); parando, ao parado puro; no
 *      meio do caminho, misturou;
 *   4. correndo e girando, o corpo inclina para o lado da curva até 8 graus; parando de girar, volta a 0 exato;
 *   5. o custo: as matrizes de todas as peças com 3 camadas contra 1, em linhas do quadro (o orçamento: 3 linhas a
 *      mais, ~1% das 263 linhas do quadro de 60 Hz).
 */
/*
 * MASCARATEST (P28): a máscara por peça. A base é o parado e a camada de cima é o andar, com o peso inteiro (4096) e a
 * máscara das pernas: as pernas saem iguais às do andar sozinho e o tronco igual ao do parado sozinho, matriz por matriz
 * (diferença 0); a máscara do tronco é o contrário das pernas.
 */
static void Ps1_MaskSelfTest(void) {
    uint8_t pernas[CHAR_MASCARA_PECAS], tronco[CHAR_MASCARA_PECAS];
    if (!s_has_player_char || s_blend_clip[BLEND_PARADO] < 0 || s_blend_clip[BLEND_ANDAR] < 0 ||
        !Character_Mask(s_player_char.model, CHAR_MASCARA_PERNAS, pernas) || !Character_Mask(s_player_char.model, CHAR_MASCARA_TRONCO, tronco)) {
        printf("PS1ENGINE:MASCARATEST SKIP o jogador sem as pernas do IK ou sem os clipes parado e andar\n");
        return;
    }
    const CharModel *m = s_player_char.model;
    if (!m->clips[s_blend_clip[BLEND_PARADO]].poses || !m->clips[s_blend_clip[BLEND_ANDAR]].poses) {
        printf("PS1ENGINE:MASCARATEST SKIP o parado ou o andar nao foi lido do CD\n");
        return;
    }
    CharInstance base, acao;
    Character_Init(&base, m);
    Character_Play(&base, s_blend_clip[BLEND_PARADO], 1);
    Character_Init(&acao, m);
    Character_Play(&acao, s_blend_clip[BLEND_ANDAR], 1);
    acao.frame = acao.model->clips[acao.clip].frame_count > 2 ? 2 : 0;
    const CharInstance *dois[2] = { &base, &acao }, *so_base[1] = { &base }, *so_acao[1] = { &acao };
    const uint8_t *masks[2] = { NULL, pernas };
    int32_t w2[2] = { 0, 4096 }, w1[1] = { 4096 };
    int erros = 0, n_pernas = 0, diferentes = 0, complemento = 1;
    for (uint32_t p = 0; p < m->part_count && p < CHAR_MASCARA_PECAS; p++) {
        MATRIX x, b, a;
        memset(&x, 0, sizeof x);
        memset(&b, 0, sizeof b);
        memset(&a, 0, sizeof a);
        Character_BlendMatrixMask(dois, w2, masks, 2, p, &x);
        Character_BlendMatrix(so_base, w1, 1, p, &b);
        Character_BlendMatrix(so_acao, w1, 1, p, &a);
        n_pernas += pernas[p] == 255;
        if ((pernas[p] == 255) == (tronco[p] == 255)) complemento = 0;
        if (memcmp(&a, &b, sizeof a) != 0) diferentes++;
        if (memcmp(&x, pernas[p] == 255 ? &a : &b, sizeof x) != 0) erros++;
    }
    bool ok = erros == 0 && complemento && n_pernas > 0 && n_pernas < (int)m->part_count;
    printf("PS1ENGINE:MASCARATEST %s a mascara das pernas: %d de %d pecas (as outras no tronco: %s), %d matrizes fora do lugar (0 pedido); "
           "o andar muda %d pecas do parado\n",
           ok ? "OK" : "FAIL", n_pernas, (int)m->part_count, complemento ? "o contrario certo" : "ERRADO", erros, diferentes);
}

/*
 * RAIZTEST (P28): o root motion num personagem de teste (o "Quadril" e a "CanelaE"; um clipe sem laço de 31 poses a 30
 * por segundo em que o quadril anda 51 unidades por pose, 1530 no total, e a canela fica apoiada até a pose 15), virado
 * 45 graus: o dono anda a distância do clipe (erro < 1%) pela frente dele, e o pé apoiado fica parado no mundo enquanto o
 * quadril anda (o desenho desconta o que já andou). Sem colisão (o teste anda solto).
 */
static void Ps1_RootSelfTest(void) {
    enum { POSES = 31 };
    static const CharPart partes[2] = { { "Quadril", NULL, 0, 0, NULL }, { "CanelaE", NULL, 0, 0, NULL } };
    static CharPose poses[POSES * 2];
    static CharClip clipe = { "rolar", POSES, 0, 30, 0, { 0, 0, 0, 0 }, poses };
    static CharModel modelo;
    for (int f = 0; f < POSES; f++) {
        CharPose *q = &poses[f * 2], *c = &poses[f * 2 + 1];
        memset(q, 0, sizeof *q);
        memset(c, 0, sizeof *c);
        q->q[0] = c->q[0] = 16384;
        q->t[1] = -1024;
        q->t[2] = (int16_t)(51 * f);
        c->t[1] = -400;
        c->t[2] = (int16_t)(f <= 15 ? 307 : 307 + 102 * (f - 15));
    }
    modelo.name = "teste_raiz";
    modelo.part_count = 2;
    modelo.clip_count = 1;
    modelo.parts = partes;
    modelo.clips = &clipe;
    CharInstance c;
    CharRaiz r;
    Character_Init(&c, &modelo);
    Character_RootReset(&r);
    int tem = Character_ClipHasRoot(&modelo, 0);
    const int32_t fx = 2896, fz = 2896; /* 45 graus */
    int32_t px = 5000, pz = -3000, x0 = px, z0 = pz, pe_mn_x = 1 << 30, pe_mx_x = -(1 << 30), pe_mn_z = 1 << 30, pe_mx_z = -(1 << 30);
    int apoiado = 0;
    for (int k = 0; k < 2 * POSES + 20; k++) {
        if (k > 0) Character_Advance(&c, 1, 60);
        int32_t wx, wz;
        if (Character_RootStep(&c, &r, fx, fz, &wx, &wz)) {
            px += wx;
            pz += wz;
            Character_RootMoved(&r, wx, wz, fx, fz);
        }
        if (c.frame < 15) {
            /* a canela no mundo: a pose dela (espaço do personagem) girada pela frente, no lugar do dono menos o desconto */
            MATRIX m;
            int32_t ox, oz;
            Character_PoseMatrix(&c, 1, &m);
            Character_RootOffset(&r, fx, fz, &ox, &oz);
            int32_t wpx = px - ox + ((fz * m.t[0] + fx * m.t[2]) >> 12), wpz = pz - oz + ((-fx * m.t[0] + fz * m.t[2]) >> 12);
            if (wpx < pe_mn_x) pe_mn_x = wpx;
            if (wpx > pe_mx_x) pe_mx_x = wpx;
            if (wpz < pe_mn_z) pe_mn_z = wpz;
            if (wpz > pe_mx_z) pe_mx_z = wpz;
            apoiado++;
        }
    }
    int32_t dx = px - x0, dz = pz - z0;
    uint32_t andou = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    int32_t erro = (int32_t)andou - 51 * (POSES - 1); /* 1530 */
    if (erro < 0) erro = -erro;
    /* a frente: (fx, fz) = a direção (sen, cos) */
    int32_t frente = (dx * fx + dz * fz) / (int32_t)(andou > 0 ? andou : 1u);
    int32_t desliza = (pe_mx_x - pe_mn_x) > (pe_mx_z - pe_mn_z) ? pe_mx_x - pe_mn_x : pe_mx_z - pe_mn_z;
    bool ok = tem && erro * 100 < 51 * (POSES - 1) && frente > 4080 && apoiado >= 20 && desliza <= 2;
    printf("PS1ENGINE:RAIZTEST %s o clipe rolar (o quadril anda 1530 unidades): o dono andou %u (erro %d), na frente %d/4096; o pe apoiado "
           "deslizou %d unidades em %d quadros; root motion %s\n",
           ok ? "OK" : "FAIL", (unsigned)andou, (int)erro, (int)frente, (int)desliza, apoiado, tem ? "achado" : "NAO ACHADO");
}

static void Ps1_BlendSelfTest(void) {
    if (!s_has_player_char || s_blend_clip[BLEND_PARADO] < 0 || s_blend_clip[BLEND_ANDAR] < 0) {
        printf("PS1ENGINE:BLENDTEST SKIP o jogador sem os clipes parado e andar\n");
        return;
    }
    const CharModel *m = s_player_char.model;
    int ca = s_blend_clip[BLEND_ANDAR];
    const CharClip *cl = &m->clips[ca];
    if (!cl->poses || cl->frame_count < 3) {
        printf("PS1ENGINE:BLENDTEST SKIP o andar nao foi lido do CD ou tem menos de 3 poses\n");
        return;
    }
    /* 1. 2 camadas = a interpolação; 1 camada = a pose de sempre */
    CharInstance a, b;
    Character_Init(&a, m);
    Character_Play(&a, ca, 1);
    a.frame = 1;
    a.hz = 60;
    b = a;
    b.frame = 2;
    int bad_interp = 0, bad_single = 0;
    static const int32_t fr[4] = { 1, 777, 2048, 4095 };
    for (uint32_t p = 0; p < m->part_count; p++) {
        /* zeradas: a MATRIX tem 2 bytes de enchimento que as contas não escrevem, e o memcmp compararia o lixo da pilha
         * (o teste reprovava conforme o que rodou antes, ex.: com o clipe de um filme 3D no jogador) */
        MATRIX x, y;
        memset(&x, 0, sizeof x);
        memset(&y, 0, sizeof y);
        for (int k = 0; k < 4; k++) {
            /* zeradas: o memcmp compara também os 2 bytes de enchimento do MATRIX (entre m e t), que ficavam com o lixo da pilha */
            memset(&x, 0, sizeof x);
            memset(&y, 0, sizeof y);
            const CharInstance *two[2] = { &a, &b };
            int32_t w2[2] = { 4096 - fr[k], fr[k] };
            Character_BlendMatrix(two, w2, 2, p, &x);
            Character_PoseAt(m, ca, 1, p, fr[k], &y);
            if (memcmp(&x, &y, sizeof x) != 0) bad_interp++;
        }
        const CharInstance *one[1] = { &a };
        int32_t w1[1] = { 4096 };
        memset(&x, 0, sizeof x);
        memset(&y, 0, sizeof y);
        Character_BlendMatrix(one, w1, 1, p, &x);
        Character_PoseMatrix(&a, p, &y);
        if (memcmp(&x, &y, sizeof x) != 0) bad_single++;
    }
    /* 2. os cantos e a soma */
    int32_t w[BLEND_N];
    int bad_w = 0;
    Blend_Weights(0, 0, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_PARADO] != 4096;
    Blend_Weights(BLEND_WALK_UPS, 0, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_ANDAR] != 4096;
    Blend_Weights(BLEND_RUN_UPS, 0, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_CORRER] != 4096;
    Blend_Weights(0, BLEND_WALK_UPS, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_LADO_DIR] != 4096;
    Blend_Weights(0, -BLEND_WALK_UPS, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_LADO_ESQ] != 4096;
    Blend_Weights(BLEND_WALK_UPS, BLEND_WALK_UPS, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
    bad_w += w[BLEND_ANDAR] != 2048 || w[BLEND_LADO_DIR] != 2048;
    Blend_Weights(0, BLEND_WALK_UPS, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 0, 0, w);
    bad_w += w[BLEND_ANDAR] != 4096; /* sem o clipe do lado: anda de frente (como antes) */
    for (int32_t f = -BLEND_RUN_UPS; f <= BLEND_RUN_UPS; f += 389)
        for (int32_t sd = -BLEND_RUN_UPS; sd <= BLEND_RUN_UPS; sd += 421) {
            Blend_Weights(f, sd, BLEND_WALK_UPS, BLEND_RUN_UPS, 1, 1, 1, w);
            int32_t sum = 0;
            for (int k = 0; k < BLEND_N; k++) sum += w[k], bad_w += w[k] < 0 || w[k] > 4096;
            bad_w += sum != 4096;
        }
    /* 3 e 4. pelo controle simulado (o estado do jogador volta como estava) */
    GameInput keep_in = s_input;
    bool keep_move = s_in_move, keep_run = s_in_run, keep_aim = s_in_aim, keep_air = s_in_air;
    CharInstance keep_char = s_player_char;
    int32_t keep_vf = s_vel_f, keep_vs = s_vel_s, keep_lean = s_lean;
    memset(&s_input, 0, sizeof s_input);
    s_input.connected = 1;
    s_input.move = 1;
    s_input.run = 1;
    s_input.forward = 4096;
    s_in_move = s_in_run = true;
    s_in_aim = s_in_air = false;
    s_vel_f = s_vel_s = s_lean = 0;
    int want_run = s_player_clips[CLIP_CORRER] >= 0 ? CLIP_CORRER : CLIP_ANDAR;
    Character_Play(&s_player_char, s_player_clips[want_run], 1);
    int mixed = 0, run_frames = 0;
    for (; run_frames < 120; run_frames++) {
        Character_Advance(&s_player_char, 1, 60);
        PlayerBlend_Update(1, want_run);
        mixed += s_blend_on;
        if (!s_blend_on && s_vel_f == BLEND_RUN_UPS) break;
    }
    int k_run = s_blend_clip[BLEND_CORRER] >= 0 ? BLEND_CORRER : BLEND_ANDAR;
    bool run_pure = s_blend_w[k_run] == 4096 && !s_blend_on;
    /* correndo e girando para a direita: inclina para a direita até o máximo */
    s_input.turn = 4096;
    int lean_frames = 0;
    for (; lean_frames < 120 && s_lean != BLEND_LEAN_MAX; lean_frames++) {
        Character_Advance(&s_player_char, 1, 60);
        PlayerBlend_Update(1, want_run);
    }
    int32_t lean_max = s_lean;
    /* parou de girar: volta a 0 exato */
    s_input.turn = 0;
    int back_frames = 0;
    for (; back_frames < 120 && s_lean != 0; back_frames++) {
        Character_Advance(&s_player_char, 1, 60);
        PlayerBlend_Update(1, want_run);
    }
    int32_t lean_back = s_lean;
    /* para: os pesos voltam ao parado puro */
    s_in_move = s_in_run = false;
    s_input.move = s_input.run = 0;
    s_input.forward = 0;
    Character_Play(&s_player_char, s_player_clips[CLIP_PARADO], 1);
    int stop_frames = 0, mixed_stop = 0;
    for (; stop_frames < 120; stop_frames++) {
        Character_Advance(&s_player_char, 1, 60);
        PlayerBlend_Update(1, CLIP_PARADO);
        mixed_stop += s_blend_on;
        if (!s_blend_on && s_vel_f == 0) break;
    }
    bool stop_pure = s_blend_w[BLEND_PARADO] == 4096 && !s_blend_on;
    /* 5. o custo, com as camadas de um quadro de verdade no meio da troca (parado, andar e correr) */
    CharInstance l3[3];
    for (int k = 0; k < 3; k++) {
        Character_Init(&l3[k], m);
        Character_Play(&l3[k], s_blend_clip[k] >= 0 ? s_blend_clip[k] : ca, 1);
        l3[k].hz = 60;
        l3[k].acc = 30;
    }
    const CharInstance *L3[3] = { &l3[1], &l3[0], &l3[2] };
    int32_t W3[3] = { 2048, 1024, 1024 };
    /* uma passada (o que um quadro desenha) por medida: o Timer 1 conta as linhas e volta a zero na troca de quadro, então
     * uma medida que cruza a troca dá um número falso. Cada uma é medida 8 vezes e fica a menor (a que não cruzou) */
    MATRIX sink;
    const CharInstance *L2[2] = { &l3[1], &l3[0] };
    int32_t W2[2] = { 3072, 1024 };
    uint16_t one_l = 0xFFFF, two_l = 0xFFFF, three_l = 0xFFFF;
    for (int r = 0; r < 8; r++) {
        uint16_t mark = Profiler_Mark();
        for (uint32_t p = 0; p < m->part_count; p++) Character_PoseMatrix(&l3[1], p, &sink);
        uint16_t l = Profiler_GetRasterScanlines(mark);
        if (l < one_l) one_l = l;
        mark = Profiler_Mark();
        for (uint32_t p = 0; p < m->part_count; p++) Character_BlendMatrix(L3, W3, 3, p, &sink);
        l = Profiler_GetRasterScanlines(mark);
        if (l < three_l) three_l = l;
        mark = Profiler_Mark();
        for (uint32_t p = 0; p < m->part_count; p++) Character_BlendMatrix(L2, W2, 2, p, &sink);
        l = Profiler_GetRasterScanlines(mark);
        if (l < two_l) two_l = l;
    }
    /* o orçamento: o desenho usa 2 camadas (PlayerBlend_Layers), só nos quadros da troca; até 5 linhas a mais (1,9% das
     * 263 linhas do quadro de 60 Hz). Era 4, medido com a CPU mais rápida que a do console (DT-424: no tempo do console a
     * mistura de 2 camadas custa 4 a 5 linhas a mais, conforme onde o código cai no cache de instruções) */
    s_perf_blend = (uint16_t)(two_l > one_l ? two_l - one_l : 0);
    /* o estado do jogador volta */
    s_input = keep_in;
    s_in_move = keep_move;
    s_in_run = keep_run;
    s_in_aim = keep_aim;
    s_in_air = keep_air;
    s_player_char = keep_char;
    s_vel_f = keep_vf;
    s_vel_s = keep_vs;
    s_lean = keep_lean;
    PlayerBlend_Update(0, -1);
    bool ok = bad_interp == 0 && bad_single == 0 && bad_w == 0 && run_pure && mixed > 0 && lean_max == BLEND_LEAN_MAX &&
              lean_back == 0 && back_frames < 120 && stop_pure && mixed_stop > 0 && s_perf_blend <= 5;
    printf(ok ? "PS1ENGINE:BLENDTEST OK 2 camadas = a interpolacao em %u pecas, 1 camada = a pose; pesos certos; correr puro em %d quadros (%d misturados), parado puro em %d (%d misturados); inclinou %d/4096 em %d quadros e voltou a 0 em %d; custo da mistura no desenho (2 camadas): %u linhas a mais por quadro (1 camada %u, 2 camadas %u, 3 camadas %u)\n"
              : "PS1ENGINE:BLENDTEST FAIL pecas_ok=%u correr em %d (%d misturados) parado em %d (%d misturados) inclinou=%d em %d volta em %d custo=%u linhas (1 camada %u, 2 camadas %u, 3 camadas %u)\n",
           (unsigned)(m->part_count - (unsigned)bad_interp / 4u), run_frames, mixed, stop_frames, mixed_stop, (int)lean_max, lean_frames,
           back_frames, (unsigned)s_perf_blend, (unsigned)one_l, (unsigned)two_l, (unsigned)three_l);
    if (!ok) printf("PS1ENGINE:BLENDTEST detalhe interp_err=%d single_err=%d pesos_err=%d correr_puro=%d parado_puro=%d\n", bad_interp, bad_single, bad_w,
                    (int)run_pure, (int)stop_pure);
}

/*
 * CAMSEGUETEST (DT-191): a câmera que segue o jogador e o modo foto, numa sala de teste (seguir a 3,5 m e 1,6 m):
 *  1. no primeiro quadro o olho fica no lugar (atrás e acima dos pés, sem amortecer) e a vista leva o olho para (0, 0, 0)
 *     e o ponto olhado (a cabeça, 0,6 m adiante) para o meio da tela, na frente;
 *  2. o amortecimento: o jogador anda 2 m e o olho anda só uma parte no 1º quadro; em 2 s chega ao lugar;
 *  3. o braço: com a parede 1,5 m atrás, o olho vai na hora para antes dela (a linha da cabeça até ele fica livre);
 *  4. o modo foto: o direcional gira o olho em volta do jogador, na mesma distância; vale na sala de câmera fixa
 *     também; desligado, a sala fixa volta a ser fixa.
 */
/*
 * IKPESTEST (DT-190): o IK de 2 juntas numa perna do jogador (a tabela do Studio), na pose de agora:
 *  1. a sola sobe 30 cm e fica no alvo (até 1,2 cm de erro), o quadril não sai do lugar e a coxa e a canela continuam
 *     com o mesmo comprimento; as matrizes continuam de rotação (linhas de tamanho 4096);
 *  2. o caso que não alcança (descer 1 m com a perna quase reta) não estoura: a perna fica esticada para o alvo;
 *  3. o custo: 20 pernas resolvidas, em linhas de varredura (Timer 1); o resultado vai no PERFPARTS do jogador.
 */
static int32_t IkAbs(int32_t v) { return v < 0 ? -v : v; }

static void IkSole(const MATRIX *sh, const int16_t so[3], int32_t out[3]) {
    for (int i = 0; i < 3; i++) out[i] = ((sh->m[i][0] * so[0] + sh->m[i][1] * so[1] + sh->m[i][2] * so[2]) >> 12) + sh->t[i];
}

static int32_t IkDist(const int32_t a[3], const int32_t b[3]) {
    int32_t d[3] = { a[0] - b[0], a[1] - b[1], a[2] - b[2] };
    return (int32_t)Collision_Isqrt((uint32_t)(d[0] * d[0] + d[1] * d[1] + d[2] * d[2]));
}

static void Ps1_FootIkSelfTest(void) {
    const CharLegSet *ls = s_has_player_char ? Character_Legs(s_player_char.model) : NULL;
    if (!ls || ls->leg_count == 0) {
        printf("PS1ENGINE:IKPESTEST SKIP o jogador nao tem pernas para o IK (tabela g_CharLegs)\n");
        return;
    }
    const CharLeg *lg = &ls->legs[0];
    MATRIX th, sh;
    if (!Character_PoseMatrix(&s_player_char, lg->thigh, &th) || !Character_PoseMatrix(&s_player_char, lg->shin, &sh)) {
        printf("PS1ENGINE:IKPESTEST FAIL a pose do jogador nao foi lida\n");
        return;
    }
    int32_t a0[3], a1[3], h0[3] = { th.t[0], th.t[1], th.t[2] }, k0[3] = { sh.t[0], sh.t[1], sh.t[2] };
    IkSole(&sh, lg->sole, a0);
    int32_t l1 = IkDist(h0, k0), l2 = IkDist(k0, a0);
    MATRIX t2 = th, s2 = sh;
    uint32_t n0 = Character_IkSolves();
    int solved = Character_SolveLeg(&t2, &s2, lg->sole, -307);
    IkSole(&s2, lg->sole, a1);
    int32_t k1[3] = { s2.t[0], s2.t[1], s2.t[2] };
    int32_t ex = IkAbs(a1[0] - a0[0]), ey = IkAbs(a1[1] - (a0[1] - 307)), ez = IkAbs(a1[2] - a0[2]);
    bool hip = t2.t[0] == th.t[0] && t2.t[1] == th.t[1] && t2.t[2] == th.t[2];
    int32_t nl1 = IkDist(h0, k1), nl2 = IkDist(k1, a1);
    int32_t worst_row = 0;
    for (int i = 0; i < 3; i++) {
        int32_t r[3] = { t2.m[i][0], t2.m[i][1], t2.m[i][2] }, z[3] = { 0, 0, 0 };
        int32_t r2[3] = { s2.m[i][0], s2.m[i][1], s2.m[i][2] };
        int32_t e1 = IkAbs(IkDist(r, z) - 4096), e2 = IkAbs(IkDist(r2, z) - 4096);
        if (e1 > worst_row) worst_row = e1;
        if (e2 > worst_row) worst_row = e2;
    }
    bool t1 = solved && ex <= 12 && ey <= 12 && ez <= 12 && hip && IkAbs(nl1 - l1) <= 8 && IkAbs(nl2 - l2) <= 8 && worst_row <= 64;
    /* 2: longe demais (descer 1 m) */
    MATRIX t3 = th, s3 = sh;
    int far = Character_SolveLeg(&t3, &s3, lg->sole, 1024);
    int32_t a3[3];
    IkSole(&s3, lg->sole, a3);
    /* a perna já quase reta não alcança mais baixo: fica esticada (a sola não sobe mais que 1,6 cm e não passa do alcance) */
    bool t2ok = far && a3[1] >= a0[1] - 16 && IkDist(h0, a3) <= l1 + l2 + 8 && IkDist(h0, a3) >= l1 + l2 - 24;
    /* 3: o custo */
    uint16_t mark = Profiler_Mark();
    for (int i = 0; i < 20; i++) {
        MATRIX tt = th, ss = sh;
        Character_SolveLeg(&tt, &ss, lg->sole, -100 - i * 10);
    }
    uint16_t lines = Profiler_GetRasterScanlines(mark);
    bool ok = t1 && t2ok && Character_IkSolves() - n0 >= 22u;
    if (ok) {
        printf("PS1ENGINE:IKPESTEST OK %u pernas; a sola subiu 30 cm com erro (%d, %d, %d), quadril parado, coxa %d->%d e canela %d->%d; longe demais fica esticada; 20 pernas em %u linhas\n",
               (unsigned)ls->leg_count, (int)ex, (int)ey, (int)ez, (int)l1, (int)nl1, (int)l2, (int)nl2, (unsigned)lines);
    } else {
        printf("PS1ENGINE:IKPESTEST FAIL resolveu=%d erro (%d, %d, %d) quadril=%d coxa %d->%d canela %d->%d linha %d; longe=%d (%d: sola %d, alcance %d)\n",
               solved, (int)ex, (int)ey, (int)ez, (int)hip, (int)l1, (int)nl1, (int)l2, (int)nl2, (int)worst_row, far, (int)t2ok,
               (int)(a3[1] - a0[1]), (int)IkDist(h0, a3));
    }
}

/*
 * IKGRANDE (P05, 13/11/2026): o Character_SolveLeg com pernas de 512, 2048, 4096 e 8000 unidades (0,5 a 7,8 m: a
 * criatura grande), cada uma com o pé subindo 2/3 da perna, dobrando até sobrar 1/4 dela e descendo além do alcance.
 * Ao alcance, o pé chega ao alvo com erro até 2% da perna inteira; longe, a perna fica esticada para o alvo; nenhum
 * caso estoura (a conta antiga passava de 2^31 na dobra funda da perna de 8000).
 */
static void Ps1_IkGrandeSelfTest(void) {
    static const int16_t pernas[4] = { 512, 2048, 4096, 8000 };
    int certos = 0, casos = 0;
    int32_t pior = 0; /* o pior erro em milésimos da perna inteira */
    for (int i = 0; i < 4; i++) {
        int32_t L = pernas[i];
        const int16_t sole[3] = { 0, (int16_t)L, 0 };
        const int32_t dys[3] = { -(2 * L) / 3, -(7 * L) / 4, L };
        for (int c = 0; c < 3; c++) {
            MATRIX th, sh;
            memset(&th, 0, sizeof th);
            th.m[0][0] = th.m[1][1] = th.m[2][2] = 4096;
            sh = th;
            sh.t[1] = L; /* o quadril em 0, o joelho a L para baixo, a sola a 2L */
            int r = Character_SolveLeg(&th, &sh, sole, dys[c]);
            int32_t pe[3], alvo[3] = { 0, 2 * L + dys[c], 0 };
            IkSole(&sh, sole, pe);
            if (c == 2) alvo[1] = 2 * L - 4; /* longe: esticada até o alcance (o dmax), na direção do alvo */
            int32_t e = IkAbs(pe[0] - alvo[0]) + IkAbs(pe[1] - alvo[1]) + IkAbs(pe[2] - alvo[2]);
            int32_t mil = e * 1000 / (2 * L);
            if (mil > pior) pior = mil;
            casos++;
            if (r == 1 && mil <= 20) certos++;
        }
    }
    printf(certos == casos ? "PS1ENGINE:IKGRANDE OK %d/%d pernas de 512 a 8000 unidades no alvo (pior erro %d.%d%% da perna)\n"
                           : "PS1ENGINE:IKGRANDE FAIL %d/%d pernas de 512 a 8000 unidades no alvo (pior erro %d.%d%% da perna)\n",
           certos, casos, (int)(pior / 10), (int)(pior % 10));
}

/* MATHFIX (P04, 13/11/2026): a matemática fixa do math_fix.h contra referências de 64 bits. As duas tabelas abaixo
 * (o x e o 1/sqrt(x) em Q12; o vetor e a distância) são as mesmas que o Studio confere com a sua cópia das contas
 * (tests/Ps1Engine.Tests/MathFixTests.cs). */
static const uint32_t s_mf_invsqrt[13][2] = {
    { 65u, 32515 }, { 100u, 26214 }, { 1000u, 8290 }, { 4096u, 4096 }, { 4097u, 4096 }, { 8192u, 2896 }, { 16384u, 2048 },
    { 65536u, 1024 }, { 262144u, 512 }, { 1000000u, 262 }, { 4194304u, 128 }, { 16777216u, 64 }, { 4294967295u, 4 }
};
static const int32_t s_mf_dist[7][4] = {
    { 0, 1000, 0, 1000 }, { 1000, 0, 0, 1000 }, { 1000, 1000, 1000, 1593 }, { -3000, 400, -4000, 5131 }, { 1, 2, 3, 3 },
    { 65535, -65535, 1024, 88318 }, { 0, 0, 0, 0 }
};

static uint32_t s_mf_lcg;
/* o LCG da ps1_libc (sdk/src/ps1_libc.c), com a semente própria: o rand() do jogo não muda */
static int32_t MfRand(void) {
    s_mf_lcg = s_mf_lcg * 1103515245u + 12345u;
    return (int32_t)((s_mf_lcg / 65536u) % 32768u);
}

static uint64_t MfRaiz64(uint64_t v) {
    uint64_t r = 0, bit = (uint64_t)1 << 62;
    while (bit > v) bit >>= 2;
    while (bit) {
        if (v >= r + bit) { v -= r + bit; r = (r >> 1) + bit; }
        else r >>= 1;
        bit >>= 2;
    }
    return r;
}

static void Ps1_MathFixSelfTest(void) {
    int mul_ok = 0, div_ok = 0, inv_ok = 0, dist_ok = 0, dc_ok = 0, tab_ok = 0;
    int32_t pior_inv = 0, pior_dist = 0; /* em décimos de por cento */
    s_mf_lcg = 0x5EED;
    /* Fix16_Mul e Fix16_Div (os dois caminhos) contra o int64, em 1000 pares com negativos e extremos */
    static const int32_t extremos[6] = { 0x7FFFFFFF, (int32_t)0x80000001, 0x10000, -0x10000, 32767, -32767 };
    for (int i = 0; i < 1000; i++) {
        uint32_t r1 = (uint32_t)MfRand(), r2 = (uint32_t)MfRand(), r3 = (uint32_t)MfRand(), r4 = (uint32_t)MfRand();
        int32_t a = (int32_t)((r1 << 17) ^ (r2 << 2) ^ r3), b = (int32_t)((r4 << 9) ^ (uint32_t)MfRand());
        if (i < 36) { a = extremos[i % 6]; b = extremos[(i / 6) % 6]; }
        if (i % 3 == 1) a >>= 14; /* pequenos: o caminho de 32 bits da divisão */
        if (MfRand() & 1) b = -b;
        if (Fix16_Mul(a, b) == (fix16_t)(((int64_t)a * b) >> 16)) mul_ok++;
        fix16_t d = Fix16_Div(a, b);
        if (b == 0 ? d == 0 : d == (fix16_t)((((int64_t)a) << 16) / b)) div_ok++;
    }
    /* Fix12_InvSqrt: 1000 x de 65 a 2^24 (de passo geométrico); até 2^22 erro relativo < 1%, acima até 1 unidade */
    for (int i = 0; i < 1000; i++) {
        uint32_t x = 65u + (uint32_t)(((uint64_t)i * i * i * 16777151u) / 997002999u);
        int32_t y = Fix12_InvSqrt(x);
        int32_t ref = (int32_t)((MfRaiz64(((uint64_t)1 << 60) / x) + 2048) >> 12); /* 2^18/sqrt(x), arredondado */
        int32_t err = y > ref ? y - ref : ref - y;
        int32_t mil = err * 1000 / ref;
        if (x <= (1u << 22) && mil > pior_inv) pior_inv = mil;
        if (x <= (1u << 22) ? err * 100 < ref : err <= 1) inv_ok++;
    }
    for (int i = 0; i < 13; i++)
        if (Fix12_InvSqrt(s_mf_invsqrt[i][0]) == (int32_t)s_mf_invsqrt[i][1]) tab_ok++;
    /* Dist3_Octagonal: 1000 vetores, erro < 9% contra a raiz de 64 bits */
    for (int i = 0; i < 1000; i++) {
        int32_t dx = MfRand() - 16384, dy = (MfRand() - 16384) >> (i & 3), dz = (MfRand() - 16384) >> ((i >> 2) & 3);
        int32_t ref = (int32_t)MfRaiz64((uint64_t)((int64_t)dx * dx + (int64_t)dy * dy + (int64_t)dz * dz));
        int32_t d = Dist3_Octagonal(dx, dy, dz);
        int32_t err = d > ref ? d - ref : ref - d;
        int32_t mil = ref ? err * 1000 / ref : err * 1000;
        if (mil > pior_dist) pior_dist = mil;
        if (mil < 90) dist_ok++;
    }
    for (int i = 0; i < 7; i++)
        if (Dist3_Octagonal(s_mf_dist[i][0], s_mf_dist[i][1], s_mf_dist[i][2]) == s_mf_dist[i][3]) tab_ok++;
    /* Dot e Cross contra a soma de 64 bits (até 3 unidades: cada produto desce >> 12 antes da soma), saturada no int16 */
    for (int i = 0; i < 1000; i++) {
        int sh = (i & 1) ? 0 : 3; /* metade com o int16 inteiro (satura), metade perto de vetores unitários */
        Vec3Q12 a = { (fix12_t)((MfRand() * 2 - 32768) >> sh), (fix12_t)((MfRand() * 2 - 32768) >> sh), (fix12_t)((MfRand() * 2 - 32768) >> sh), 0 };
        Vec3Q12 b = { (fix12_t)((MfRand() * 2 - 32768) >> sh), (fix12_t)((MfRand() * 2 - 32768) >> sh), (fix12_t)((MfRand() * 2 - 32768) >> sh), 0 };
        int64_t rd = ((int64_t)a.x * b.x + (int64_t)a.y * b.y + (int64_t)a.z * b.z) >> 12;
        int64_t rc[3] = { ((int64_t)a.y * b.z - (int64_t)a.z * b.y) >> 12, ((int64_t)a.z * b.x - (int64_t)a.x * b.z) >> 12,
                          ((int64_t)a.x * b.y - (int64_t)a.y * b.x) >> 12 };
        Vec3Q12 c = Vec3Q12_Cross(&a, &b);
        int32_t got[4] = { Vec3Q12_Dot(&a, &b), c.x, c.y, c.z };
        int64_t want[4] = { rd, rc[0], rc[1], rc[2] };
        int certo = 1;
        for (int k = 0; k < 4; k++) {
            int64_t w = want[k] > 32767 ? 32767 : (want[k] < -32768 ? -32768 : want[k]);
            int64_t e = got[k] - w;
            if (e > 3 || e < -3) certo = 0;
        }
        dc_ok += certo;
    }
    /* o tempo de 1000 divisões pelos dois caminhos (informativo), em linhas de vídeo (~2150 ciclos cada) */
    volatile fix16_t soma = 0;
    uint16_t t0 = Profiler_Mark();
    for (int i = 1; i <= 1000; i++) soma += Fix16_Div(i & 0x3FFF, 7 + i);
    uint16_t l32 = Profiler_GetRasterScanlines(t0);
    t0 = Profiler_Mark();
    for (int i = 1; i <= 1000; i++) soma += Fix16_Div(0x40000 + i, 7 + i);
    uint16_t l64 = Profiler_GetRasterScanlines(t0);
    int ok = mul_ok == 1000 && div_ok == 1000 && inv_ok == 1000 && dist_ok == 1000 && dc_ok == 1000 && tab_ok == 20;
    printf("PS1ENGINE:MATHFIX %s mul %d/1000, div %d/1000, invsqrt %d/1000 (pior %d.%d%% ate 2^22), dist %d/1000 (pior %d.%d%%), dot e cross %d/1000, tabelas %d/20; 1000 divisoes: %u linhas pelo div de 32 bits, %u pelo de 64\n",
           ok ? "OK" : "FAIL", mul_ok, div_ok, inv_ok, (int)(pior_inv / 10), (int)(pior_inv % 10), dist_ok, (int)(pior_dist / 10),
           (int)(pior_dist % 10), dc_ok, tab_ok, (unsigned)l32, (unsigned)l64);
}

static void CamXform(const MATRIX *m, const int32_t p[3], int32_t out[3]) {
    for (int i = 0; i < 3; i++) out[i] = (((int32_t)m->m[i][0] * p[0] + (int32_t)m->m[i][1] * p[1] + (int32_t)m->m[i][2] * p[2]) >> 12) + m->t[i];
}

static int32_t CamAbs(int32_t v) { return v < 0 ? -v : v; }

static void Ps1_FollowCamSelfTest(void) {
    static RoomDefinition room;
    static const RoomCollider wall = { -4096, -1600, 4096, -1400, -3072, 0, 0, 0 };
    memset(&room, 0, sizeof(room));
    room.follow_dist = 3584;
    room.follow_height = 1638;
    CameraFollow_Reset();
    /* 1: no lugar */
    int on = CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    int32_t e[3], c[3], a[3];
    CameraFollow_Eye(e);
    bool t1 = on == 1 && e[0] == 0 && e[1] == -1638 && e[2] == -3584;
    static const int32_t look[3] = { 0, -CAMF_HEAD_Y, CAMF_LOOK_AHEAD };
    CamXform(CameraFollow_View(), e, c);
    CamXform(CameraFollow_View(), look, a);
    bool t2 = CamAbs(c[0]) <= 4 && CamAbs(c[1]) <= 4 && CamAbs(c[2]) <= 4 && CamAbs(a[0]) <= 4 && CamAbs(a[1]) <= 4 && a[2] > 3000;
    /* 2: o amortecimento */
    CameraFollow_Update(&room, 0, 0, 2048, 0, 4096, 1, 0, 0, 0);
    int32_t e1[3];
    CameraFollow_Eye(e1);
    for (int f = 0; f < 120; f++) CameraFollow_Update(&room, 0, 0, 2048, 0, 4096, 1, 0, 0, 0);
    CameraFollow_Eye(e);
    bool t3 = e1[2] > -3584 + 100 && e1[2] < 2048 - 3584 - 100 && CamAbs(e[2] - (2048 - 3584)) <= 8;
    /* 3: a parede atrás aparece: o braço encurta na hora */
    CameraFollow_Reset();
    CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    room.collider_count = 1;
    room.colliders = &wall;
    CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    int32_t ew[3];
    CameraFollow_Eye(ew);
    bool t4 = ew[2] > -1400 && ew[2] < -700 && Collision_LineOfSight(&room, 0, 0, ew[0], ew[2], (ew[1] - CAMF_HEAD_Y) / 2);
    room.collider_count = 0;
    room.colliders = NULL;
    /* 4: o modo foto */
    CameraFollow_Reset();
    CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    CameraFollow_SetPhoto(1);
    CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    int32_t p0[3], p1[3];
    CameraFollow_Eye(p0);
    for (int f = 0; f < 30; f++) CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 4096, 0, 0);
    CameraFollow_Eye(p1);
    int32_t r0 = (int32_t)Collision_Isqrt((uint32_t)(p0[0] * p0[0] + (p0[1] + CAMF_HEAD_Y) * (p0[1] + CAMF_HEAD_Y) + p0[2] * p0[2]));
    int32_t r1 = (int32_t)Collision_Isqrt((uint32_t)(p1[0] * p1[0] + (p1[1] + CAMF_HEAD_Y) * (p1[1] + CAMF_HEAD_Y) + p1[2] * p1[2]));
    bool t5 = CamAbs(p1[0]) > 1000 && CamAbs(r1 - r0) <= 24;
    room.follow_dist = 0; /* a sala de câmera fixa */
    int fixed_photo = CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    CameraFollow_SetPhoto(0);
    int fixed_off = CameraFollow_Update(&room, 0, 0, 0, 0, 4096, 1, 0, 0, 0);
    bool t6 = fixed_photo == 1 && fixed_off == 0;
    CameraFollow_Reset();
    bool ok = t1 && t2 && t3 && t4 && t5 && t6;
    if (ok) {
        printf("PS1ENGINE:CAMSEGUETEST OK olho no lugar e no centro da vista; andando 2 m: 1o quadro z=%d, depois z=%d; parede 1,5 m atras: olho em z=%d; foto: girou para x=%d no raio %d (antes %d)\n",
               (int)e1[2], (int)e[2], (int)ew[2], (int)p1[0], (int)r1, (int)r0);
    } else {
        printf("PS1ENGINE:CAMSEGUETEST FAIL lugar=%d centro=%d amortece=%d parede=%d foto=%d fixa=%d; 1o quadro z=%d depois z=%d; parede z=%d; foto x=%d raio %d (antes %d)\n",
               (int)t1, (int)t2, (int)t3, (int)t4, (int)t5, (int)t6, (int)e1[2], (int)e[2], (int)ew[2], (int)p1[0], (int)r1, (int)r0);
    }
}

/*
 * SHAKETEST (item 52d, 2.7): o tremor por trauma. Dois golpes fortes param no máximo (4096); com o tremor ligado no
 * roteiro, a vista desenhada muda (a câmera da sala não); o trauma cai até 0 em 1 s (60 quadros) e, no fim, a vista é
 * de novo a mesma matriz da câmera da sala, bit a bit. Desligado no roteiro: a vista nunca muda.
 */
static void Ps1_ShakeSelfTest(void) {
    const MATRIX *base = RoomRender_View();
    MATRIX copy = *base;
    int32_t keep = s_trauma;
    s_trauma = 0;
    Shake_Add(3000);
    Shake_Add(3000);
    bool clamped = s_trauma == 4096;
    int moved = 0, frames = 0;
    int32_t worst_dx = 0;
    for (; frames < 120 && s_trauma > 0; frames++) {
        Shake_Update(1, 60);
        const MATRIX *v = RoomRender_View();
        if (v != base) {
            moved++;
            int32_t dx = v->t[0] - copy.t[0];
            if (dx < 0) dx = -dx;
            if (dx > worst_dx) worst_dx = dx;
        }
    }
    Shake_Update(1, 60);
    bool back = RoomRender_View() == base && memcmp(RoomRender_View(), &copy, sizeof copy) == 0 && memcmp(base, &copy, sizeof copy) == 0;
    bool on = g_GameFlow.shake_level > 0;
    bool ok = clamped && frames <= 60 && back && (on ? moved > 0 : moved == 0);
    s_trauma = keep;
    if (ok)
        printf("PS1ENGINE:SHAKETEST OK nivel %u: trauma no maximo 4096, a vista tremeu em %d quadros (ate %d unidades), voltou a 0 em %d quadros e a vista e de novo a da camera da sala\n",
               (unsigned)g_GameFlow.shake_level, moved, (int)worst_dx, frames);
    else
        printf("PS1ENGINE:SHAKETEST FAIL nivel %u maximo=%d tremeu=%d (%d unidades) quadros=%d voltou=%d\n", (unsigned)g_GameFlow.shake_level,
               (int)clamped, moved, (int)worst_dx, frames, (int)back);
}

#ifdef PS1_SELFTEST_GAMEPLAY
/* conta os quadros em que a vista desenhada sai da vista base até o trauma acabar; devolve se voltou a ela, bit a bit */
static bool TremerFrames(const MATRIX *base, const MATRIX *copy, int *moved, int *frames) {
    *moved = 0;
    for (*frames = 0; *frames < 120 && s_trauma > 0; (*frames)++) {
        Shake_Update(1, 60);
        if (RoomRender_View() != base) (*moved)++;
    }
    Shake_Update(1, 60);
    return RoomRender_View() == base && memcmp(RoomRender_View(), copy, sizeof *copy) == 0;
}

/*
 * TREMERTEST (DT-192): o tremor pedido pelo roteiro. (1) O "quando sinal 97 / tremer 50" do eventos.ps1s (compilado
 * pelo Studio): o pedido da VM é 50 % de trauma = 2048 em Q12, pego uma vez só, e soma no tremor (a vista treme com o
 * tremor ligado no roteiro e volta à da sala). (2) A trilha "Tremor" da 1ª cena que tem uma: tocada inteira, cada chave
 * soma o trauma dela no quadro em que o tempo passa do instante dela (nem antes, nem depois); pular a cena não treme.
 */
static void Ps1_TremerSelfTest(void) {
    const MATRIX *base = RoomRender_View();
    MATRIX copy = *base;
    int32_t keep = s_trauma;
    bool on = g_GameFlow.shake_level > 0;
    /* 1. o script */
    s_trauma = 0;
    (void)Script_TakeShake();
    Script_Post(SCRIPT_EV_SINAL, 97);
    Script_Update(1);
    int32_t q_script = Script_TakeShake(), q_again = Script_TakeShake();
    if (q_script > 0) Shake_Add(q_script);
    int32_t trauma_script = s_trauma;
    int moved_s = 0, frames_s = 0;
    bool back_s = TremerFrames(base, &copy, &moved_s, &frames_s);
    bool script_ok = q_script == 2048 && q_again == 0 && trauma_script == 2048 && back_s && frames_s <= 31 && (on ? moved_s > 0 : moved_s == 0);

    /* 2. a cena */
    const Cutscene *c = NULL;
    for (uint32_t i = 0; i < g_CutsceneCount && !c; i++) {
        if (g_Cutscenes[i].shake_count > 0) c = &g_Cutscenes[i];
    }
    bool cut_ok = false, skip_ok = false, back_c = false;
    int32_t want = 0, got = 0;
    uint32_t first_ms = 0, bad_time = 0;
    int moved_c = 0, frames_c = 0;
    if (c) {
        uint32_t keep_seen = Cutscene_Seen();
        for (uint32_t k = 0; k < c->shake_count; k++) want += c->shakes[k].q12;
        if (want > 4096) want = 4096;
        Cutscene_Start(c);
        uint32_t next = 0;
        for (uint32_t f = 0; f < 8000u && Cutscene_Active(); f++) {
            bool ended = Cutscene_Update(1, 60, false);
            uint32_t now = ended ? c->duration_ms : Cutscene_TimeMs();
            int32_t q = Cutscene_TakeShake();
            /* o esperado: as chaves ainda não tocadas com o instante até o tempo de agora */
            int32_t expect = 0;
            while (next < c->shake_count && c->shakes[next].ms <= now) {
                expect += c->shakes[next].q12;
                next++;
            }
            if (expect > 4096) expect = 4096;
            if (q != expect) bad_time++;
            if (q > 0 && got == 0) first_ms = now;
            got += q;
            if (ended) break;
        }
        if (got > 4096) got = 4096;
        s_trauma = 0;
        Shake_Add(got);
        back_c = TremerFrames(base, &copy, &moved_c, &frames_c);
        /* pular logo no começo: as chaves que faltavam não tremem */
        Cutscene_Start(c);
        Cutscene_Update(1, 60, true);
        skip_ok = !c->skippable || Cutscene_TakeShake() == 0;
        Cutscene_NewGame();
        Cutscene_SetSeen(keep_seen);
        cut_ok = bad_time == 0 && got == want && first_ms >= c->shakes[0].ms && back_c && (on ? moved_c > 0 : moved_c == 0) && skip_ok;
    }
    s_trauma = keep;
    RoomRender_SetShake(0, 0, 0);
    /* um projeto sem o "quando sinal 97" com tremer e sem cena com tremor (o teste é do conteúdo do jogo de referência) */
    if (q_script == 0 && !c) {
        printf("PS1ENGINE:TREMERTEST SKIP o projeto nao tem o quando sinal 97 com tremer nem cena com tremor\n");
        return;
    }
    bool ok = script_ok && c && cut_ok;
    if (ok)
        printf("PS1ENGINE:TREMERTEST OK nivel %u: tremer 50 do script = %d (Q12), a vista tremeu em %d quadros e voltou em %d; cena %s: %u chave(s) somaram %d no instante certo (a 1a em %u ms), tremeu em %d quadros e voltou; pular nao treme\n",
               (unsigned)g_GameFlow.shake_level, (int)q_script, moved_s, frames_s, c->id, (unsigned)c->shake_count, (int)got, (unsigned)first_ms, moved_c);
    else
        printf("PS1ENGINE:TREMERTEST FAIL nivel %u script=%d de novo=%d trauma=%d tremeu=%d quadros=%d voltou=%d cena=%s somou=%d de %d fora_de_hora=%u 1a=%u tremeu=%d voltou=%d pular=%d\n",
               (unsigned)g_GameFlow.shake_level, (int)q_script, (int)q_again, (int)trauma_script, moved_s, frames_s, (int)back_s, c ? c->id : "(nenhuma com tremor)",
               (int)got, (int)want, (unsigned)bad_time, (unsigned)first_ms, moved_c, (int)back_c, (int)skip_ok);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * STEPTEST: sons de passo no ritmo dos pés. Para andar e correr do jogador: os quadros de contato que o Studio achou
 * na animação existem (2 por ciclo), e um ciclo inteiro do clipe tocado no tempo do vídeo (como o jogo faz) passa por
 * cada um exatamente uma vez. O tiro toca no começo do disparo (COMBAT_EV_SHOT, conferido pelo ENEMYTEST).
 */
static void Ps1_StepSelfTest(void) {
    if (!s_has_player_char) {
        printf("PS1ENGINE:STEPTEST SKIP sem personagem do jogador\n");
        return;
    }
    const int want[2] = { CLIP_ANDAR, CLIP_CORRER };
    uint32_t counted[2] = { 0, 0 }, expected[2] = { 0, 0 };
    bool ok = true;
    for (int w = 0; w < 2; w++) {
        int clip = s_player_clips[want[w]];
        if (clip < 0) {
            ok = false;
            continue;
        }
        const CharClip *cl = &s_player_char.model->clips[clip];
        CharInstance inst;
        memset(&inst, 0, sizeof(inst));
        inst.model = s_player_char.model;
        Character_Play(&inst, clip, true);
        /* um ciclo inteiro: frame_count quadros de animação a fps por segundo, em quadros de vídeo de 60 Hz */
        uint32_t vbl = (uint32_t)cl->frame_count * 60u / cl->fps;
        for (uint32_t i = 0; i < vbl; i++) {
            uint16_t before = inst.frame;
            Character_Advance(&inst, 1, 60);
            counted[w] += StepsCrossed(cl, before, inst.frame);
        }
        expected[w] = cl->step_count;
        ok = ok && cl->step_count >= 2 && counted[w] == expected[w];
    }
    const CharClip *ca = s_player_clips[CLIP_ANDAR] >= 0 ? &s_player_char.model->clips[s_player_clips[CLIP_ANDAR]] : NULL;
    const CharClip *cc = s_player_clips[CLIP_CORRER] >= 0 ? &s_player_char.model->clips[s_player_clips[CLIP_CORRER]] : NULL;
    printf(ok ? "PS1ENGINE:STEPTEST OK andar: quadros %u e %u, %u passos por ciclo | correr: quadros %u e %u, %u passos por ciclo\n"
              : "PS1ENGINE:STEPTEST FAIL andar %u/%u correr %u/%u (quadros %u %u)\n",
           ok ? (unsigned)(ca ? ca->steps[0] : 0) : (unsigned)counted[0], ok ? (unsigned)(ca ? ca->steps[1] : 0) : (unsigned)expected[0],
           ok ? (unsigned)counted[0] : (unsigned)counted[1], ok ? (unsigned)(cc ? cc->steps[0] : 0) : (unsigned)expected[1],
           (unsigned)(cc ? cc->steps[1] : 0), (unsigned)counted[1]);
}

static void Ps1_ItemSelfTest(void) {
    static const RoomInteraction its[2] = {
        { { { 0, -2048, 0, 0 }, { 1024, 0, 1024, 0 } }, 0, 0, 2, 0, { "UMA FOTO ANTIGA.", "ATRAS: 1999", NULL }, 0, 0, 0, 0, 0, 0 },
        { { { 2048, -2048, 0, 0 }, { 3072, 0, 1024, 0 } }, 1, 3, 1, 0, { "CHAVE", NULL, NULL }, 0, 0, 0, 0, 0, 0 },
    };
    static RoomDefinition room;
    room.interaction_count = 2;
    room.interactions = its;
    static const PortalDefinition door = { 2, 0, { { 0, 0, 0, 0 }, { 0, 0, 0, 0 } }, { 0, 0, 0, 0 }, 3, "ESTA TRANCADA.", { 0, 0, 0, 0 }, { { 0, 0, 0, 0 }, { 0, 0, 0, 0 }, { 0, 0, 0, 0 }, { 0, 0, 0, 0 } }, 0u, 0, -1, -1 };
    Options keep_opt = g_Options;
    g_Options.text_speed = 3; /* a lógica das interações; a velocidade do texto é o OPTIONSTEST */
    Interaction_NewGame();
    bool ok = true;
    Interaction_Update(&room, 5000, 0, 5000, true); /* fora de tudo */
    ok = ok && !Interaction_MessageOpen();
    Interaction_Update(&room, 512, 0, 512, true); /* foto */
    ok = ok && Interaction_MessageOpen() && Interaction_MessageLine(1) && strcmp(Interaction_MessageLine(1), "ATRAS: 1999") == 0;
    Interaction_Update(&room, 512, 0, 512, false);
    ok = ok && Interaction_MessageOpen(); /* sem apertar, continua aberta */
    Interaction_Update(&room, 512, 0, 512, true);
    ok = ok && !Interaction_MessageOpen();
    bool before = Interaction_PortalAllowed(&door);
    bool shown = Interaction_MessageOpen() && strcmp(Interaction_MessageLine(0), "ESTA TRANCADA.") == 0;
    Interaction_Update(&room, 0, 0, 0, true); /* fecha */
    bool again = !Interaction_PortalAllowed(&door) && Interaction_MessageOpen(); /* apertar de novo na porta: mostra de novo */
    Interaction_Update(&room, 0, 0, 0, true);
    /* dicas na tela: alcance de 55 cm em volta da caixa */
    const char *p_photo = Interaction_Prompt(&room, 1024 + 400, -100, 512), *p_key = Interaction_Prompt(&room, 2500, -100, 500);
    bool prompts = p_photo && strcmp(p_photo, "EXAMINAR") == 0 && p_key && strcmp(p_key, "PEGAR") == 0 &&
                   !Interaction_Prompt(&room, 512, -100, 1024 + 700); /* 70 cm além da foto (e longe da chave): sem dica */
    bool next_arrival = prompts;
    Interaction_Update(&room, 2500, 0, 500, true); /* pega a chave */
    bool took = Interaction_Has(3) && Interaction_MessageOpen() && strcmp(Interaction_MessageLine(0), "VOCE PEGOU: CHAVE") == 0;
    Interaction_Update(&room, 2500, 0, 500, true);
    Interaction_Update(&room, 2500, 0, 500, true);
    bool once = !Interaction_MessageOpen() && !Interaction_Prompt(&room, 2500, -100, 500); /* a área do item fica vazia (e sem dica) */
    bool after = Interaction_PortalAllowed(&door);
    uint32_t saved = Interaction_Items();
    Interaction_NewGame();
    bool reset = !Interaction_Has(3);
    Interaction_SetItems(saved);
    bool restored = Interaction_Has(3);
    /* 07/11/2026: o cadeado (kind 4): a dica é USAR e quem responde é o script gerado, não abre a mensagem da área */
    static const RoomInteraction cadeado[1] = { { { { 0, -2048, 0, 0 }, { 1024, 0, 1024, 0 } }, 4, 0, 1, 0, { "CADEADO", NULL, NULL }, 0, 0, 0, 0, 0, 0 } };
    static RoomDefinition sala_cadeado;
    sala_cadeado.interaction_count = 1;
    sala_cadeado.interactions = cadeado;
    const char *dica_cadeado = Interaction_Prompt(&sala_cadeado, 512, -100, 512);
    Interaction_Update(&sala_cadeado, 512, 0, 512, true);
    bool cadeado_ok = dica_cadeado && strcmp(dica_cadeado, "USAR") == 0 && !Interaction_MessageOpen();
    /* 07/11/2026: a travessia (kind 5): a dica é USAR, nenhuma mensagem abre e o main recebe a área uma vez só; o voo sai
     * exato nas pontas, sobe o arco no meio e não passa do destino */
    static const RoomInteraction gancho[1] = { { { { 0, -2048, 0, 0 }, { 1024, 0, 1024, 0 } }, 5, 0, 1, 0, { "GANCHO", NULL, NULL }, 4096, -2048, 8192, 1024, 0, 60 } };
    static RoomDefinition sala_gancho;
    sala_gancho.interaction_count = 1;
    sala_gancho.interactions = gancho;
    const char *dica_gancho = Interaction_Prompt(&sala_gancho, 512, -100, 512);
    Interaction_Update(&sala_gancho, 512, 0, 512, true);
    const RoomInteraction *tg = Interaction_TakeTravessia(), *tg2 = Interaction_TakeTravessia();
    int32_t a0, b0, c0, am, bm, cm, a1, b1, c1, ax, bx, cx;
    Travessia_Ponto(0, 0, 0, 4096, -2048, 8192, 1024, 0, 60, &a0, &b0, &c0);
    Travessia_Ponto(0, 0, 0, 4096, -2048, 8192, 1024, 30, 60, &am, &bm, &cm);
    Travessia_Ponto(0, 0, 0, 4096, -2048, 8192, 1024, 60, 60, &a1, &b1, &c1);
    Travessia_Ponto(0, 0, 0, 4096, -2048, 8192, 1024, 99, 60, &ax, &bx, &cx);
    /* o maior caso que o Studio aceita: 62 m de caminho, 16 m de arco e 600 quadros, sem estourar */
    int32_t gx, gy, gz;
    Travessia_Ponto(-31744, 0, 0, 31744, 0, 0, 16384, 300, 600, &gx, &gy, &gz);
    bool gancho_ok = dica_gancho && strcmp(dica_gancho, "USAR") == 0 && !Interaction_MessageOpen() && tg == &gancho[0] && !tg2 &&
                     a0 == 0 && b0 == 0 && c0 == 0 && am == 2048 && bm == -1024 - 1024 && cm == 4096 && a1 == 4096 && b1 == -2048 && c1 == 8192 &&
                     ax == 4096 && bx == -2048 && cx == 8192 && gx == 0 && gy == -16384 && gz == 0;
    printf("PS1ENGINE:TRAVESSIA %s meio do voo x=%d y=%d z=%d (espera 2048, -2048, 4096); o maior caso y=%d (espera -16384)\n", gancho_ok ? "OK" : "FAIL", (int)am, (int)bm, (int)cm, (int)gy);
    ok = ok && !before && shown && again && next_arrival && took && once && after && reset && restored && cadeado_ok && gancho_ok;

    /* conteúdo do jogo: em todas as salas (DT-405; antes só a sala ativa e o primeiro item dela), cada entidade ligada
     * a um item some quando ele é pego. Com o recorte ligado, a entidade de um item que ainda não foi pego ou é
     * desenhada ou é recortada pela câmera; pega, não entra em nenhuma das duas contas (vale com a câmera onde estiver) */
    const char *hide = "SKIP";
    uint32_t hide_rooms = 0, hide_items = 0, hide_bad = 0;
    SceneArena *spare = SceneManager_GetStagingArena();
    for (uint32_t r = 0; r < g_WorldRoomCount; r++) {
        const RoomDefinition *wr = &g_WorldRooms[r];
        bool has_item = false;
        for (uint32_t i = 0; i < wr->entity_count; i++) has_item |= wr->entities[i].item_id != 0;
        if (!has_item) continue;
        Interaction_NewGame();
        if (RoomRender_Activate(wr, spare->base_ptr, (uint32_t)spare->capacity) < 0) {
            printf("PS1ENGINE:ITEMTEST sala=%u nao carregou\n", (unsigned)wr->id);
            hide_bad++;
            continue;
        }
        hide_rooms++;
        for (uint32_t i = 0; i < wr->entity_count; i++) {
            uint32_t id = wr->entities[i].item_id;
            if (!id || id > 32u) continue;
            uint32_t d1, d2, c1, c2, e1, e2;
            uint16_t l;
            /* e: as entidades que chegaram ao desenho (o contador do LOD), mesmo sem nenhum triângulo na tela (o
             * pé-de-cabra atrás dos sacos, colado na parede: a esfera toca a vista e nenhuma face entra) */
            Interaction_NewGame();
            cull_draw(1, &d1, &l, &c1);
            e1 = RoomRender_LodDrawn(0) + RoomRender_LodDrawn(1) + RoomRender_LodDrawn(2) + RoomRender_LodDrawn(3);
            Interaction_SetItems(1u << (id - 1u));
            cull_draw(1, &d2, &l, &c2);
            e2 = RoomRender_LodDrawn(0) + RoomRender_LodDrawn(1) + RoomRender_LodDrawn(2) + RoomRender_LodDrawn(3);
            hide_items++;
            if (d2 < d1 || c2 < c1 || e2 < e1) continue;
            hide_bad++;
            printf("PS1ENGINE:ITEMTEST sala=%u entidade=%u item=%u nao sumiu (desenhados %u->%u, recortadas %u->%u, entidades %u->%u)\n",
                   (unsigned)wr->id, (unsigned)i, (unsigned)id, (unsigned)d1, (unsigned)d2, (unsigned)c1, (unsigned)c2,
                   (unsigned)e1, (unsigned)e2);
        }
    }
    if (hide_rooms > 0 || hide_bad > 0) hide = hide_bad == 0 ? "OK" : "FAIL";
    ok = ok && hide_bad == 0;
    {
        SceneArena *arena = SceneManager_GetActiveArena();
        RoomRender_Activate(SceneManager_GetActiveRoom(), arena->base_ptr, (uint32_t)arena->capacity);
    }
    Interaction_NewGame();
    if (ok) {
        printf("PS1ENGINE:ITEMTEST OK mensagem, item uma vez, porta trancada ate ter o item (botao), dicas EXAMINAR/PEGAR, save dos itens, objeto do item some=%s (%u salas, %u itens)\n",
               hide, (unsigned)hide_rooms, (unsigned)hide_items);
    } else {
        printf("PS1ENGINE:ITEMTEST FAIL antes=%d aviso=%d repete=%d dicas=%d pegou=%d uma=%d depois=%d zera=%d volta=%d some=%s (%u salas, %u itens, %u com falha)\n",
               (int)before, (int)shown, (int)again, (int)next_arrival, (int)took, (int)once, (int)after, (int)reset, (int)restored, hide,
               (unsigned)hide_rooms, (unsigned)hide_items, (unsigned)hide_bad);
    }
    g_Options = keep_opt;
    {
        char cm[200]; /* F49: as combinações e o segredo da inspeção */
        int cok = Inventory_CombineTest(cm, (int)sizeof cm);
        printf("PS1ENGINE:COMBINATEST %s %s\n", cok ? "OK" : "FAIL", cm);
        cok = Enigma_Teste(cm, (int)sizeof cm); /* F50: o cofre e os tubos */
        printf("PS1ENGINE:ENIGMATEST %s %s\n", cok ? "OK" : "FAIL", cm);
        cok = Fantasma_Teste(cm, (int)sizeof cm); /* F62: a fita de posições do fantasma */
        printf("PS1ENGINE:FANTASMATEST %s %s\n", cok ? "OK" : "FAIL", cm);
        cok = Fantasma_TesteTv(cm, (int)sizeof cm); /* F63: a câmera de TV do replay (o ângulo e o H) */
        printf("PS1ENGINE:FANTASMATVTEST %s %s\n", cok ? "OK" : "FAIL", cm);
        cok = Pedacos_Teste(cm, (int)sizeof cm); /* F59: os pedaços do objeto que quebra */
        printf("PS1ENGINE:PEDACOSTEST %s %s\n", cok ? "OK" : "FAIL", cm);
    }
    {
        /* F52: o multitap. No gate comum (sem ele) a leitura pelo modo do multitap cai na de um controle comum; na rodada com
         * o multitap ligado no DuckStation (PS1_SELFTEST_MULTITAP) os 4 aparecem, com o controle A no buffer do jogo. */
#ifdef PS1_SELFTEST_MULTITAP
        const bool espera_tap = true;
#else
        const bool espera_tap = false;
#endif
        Multitap_Ligar(true);
        for (int i = 0; i < 30 && !Multitap_Presente(); i++) VSync(0);
        VSync(0);
        VSync(0);
        bool tem = Multitap_Presente(), pad_ok = s_pad_buff[0][0] == 0;
        int ligados = 0;
        for (int i = 0; i < 4; i++) ligados += Multitap_Pad(i)[0] == 0 ? 1 : 0;
        uint8_t id_a = Multitap_Pad(0)[1];
        Multitap_Ligar(false);
        bool ok = espera_tap ? tem && pad_ok && ligados >= 1 && (id_a == 0x41 || id_a == 0x73) : !tem && pad_ok;
        printf("PS1ENGINE:MULTITAPTEST %s multitap=%d (esperado %d) controle_do_jogo=%d ligados=%d id_A=%02X\n", ok ? "OK" : "FAIL", (int)tem,
               (int)espera_tap, (int)pad_ok, ligados, (unsigned)id_a);
    }
}

/*
 * PARAMTEST (CP1, 03/12/2026): um PARAM.BIN montado aqui como o Studio grava (2 parâmetros, as salas 1 e 3; a sala 3
 * muda a gravidade): o global vale fora das salas e na sala sem tabela, a sala 3 sobrepõe, o id que falta dá o padrão
 * do chamador, e um bloco estragado é recusado (os padrões voltam). O boot carrega o do disco logo depois.
 */
static void Ps1_ParamSelfTest(void) {
    static const uint8_t b[] = {
        'P', 'R', 'M', '1', 1, 0, 2, 0, 2, 0, 0, 0, /* versão 1, 2 parâmetros, 2 salas, inteiros */
        1, 0, 5, 0,                                 /* os ids: 1 (gravidade) e 5 (pulo) */
        3, 0, 0, 0, 55, 0, 0, 0,                    /* o global */
        3, 0, 0, 0, 55, 0, 0, 0,                    /* a sala 1 (igual ao global) */
        7, 0, 0, 0, 55, 0, 0, 0,                    /* a sala 3: a gravidade 7 */
        '1', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
        '3', 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
    };
    uint32_t np = 0, ns = 0;
    bool leu = Param_Bloco(b, sizeof b) != 0;
    Param_Contagem(&np, &ns);
    Param_Sala(0);
    bool global = Param_Valor(1, -1) == 3 && Param_Valor(5, -1) == 55 && Param_Valor(6, 256) == 256;
    Param_Sala(3);
    bool sala3 = Param_Valor(1, -1) == 7 && Param_Valor(5, -1) == 55 && GRAVITY == 7 && JUMP_SPEED == 55; /* CP3: a física segue */
    Param_Sala(2);
    bool sem_tabela = Param_Valor(1, -1) == 3;
    uint8_t ruim[sizeof b];
    memcpy(ruim, b, sizeof b);
    ruim[6] = 9; /* 9 parâmetros num bloco que não tem os bytes */
    bool recusou = !Param_Bloco(ruim, sizeof ruim) && Param_Valor(1, -1) == -1 && GRAVITY == GRAVITY_PADRAO && STEP_UP == STEP_UP_PADRAO;
    bool ok = leu && np == 2 && ns == 2 && global && sala3 && sem_tabela && recusou;
    printf("PS1ENGINE:PARAMTEST %s leu=%d (%u parametros, %u salas) global=%d sala3=%d sem_tabela=%d recusou=%d\n", ok ? "OK" : "FAIL",
           (int)leu, (unsigned)np, (unsigned)ns, (int)global, (int)sala3, (int)sem_tabela, (int)recusou);
}

/*
 * ESCOLHATEST (EF59, 03/12/2026): a mensagem com escolhas. Abre 3 opções, desce uma (a 2ª), "Interagir" fecha com a
 * escolha 2 e o script liga a flag + 1 (a 1ª e a 3ª ficam como estavam); subir da 1ª dá a volta para a 3ª; uma
 * mensagem comum não devolve escolha. As flags do jogo voltam como estavam.
 */
static void Ps1_EscolhaSelfTest(void) {
    static const char *const ops[3] = { "SIM", "NAO", "TALVEZ" };
    uint32_t antes[SCRIPT_FLAG_WORDS], zero[SCRIPT_FLAG_WORDS] = { 0 };
    Script_FlagWords(antes);
    Script_SetFlagWords(zero);
    Interaction_ShowChoice(ops, 3);
    bool aberta = Interaction_ChoiceOpen() && Interaction_MessageLine(0) && strcmp(Interaction_MessageLine(0), "> SIM") == 0;
    Interaction_ChoiceMove(+1);
    bool marcou = Interaction_MessageLine(1) && strcmp(Interaction_MessageLine(1), "> NAO") == 0 &&
                  strcmp(Interaction_MessageLine(0), "  SIM") == 0;
    Interaction_Update(NULL, 0, 0, 0, true);
    uint32_t esc = Interaction_TakeChoice();
    Script_AplicarEscolha(40, esc);
    bool flags = !Interaction_MessageOpen() && esc == 2 && !Script_Flag(40) && Script_Flag(41) && !Script_Flag(42) &&
                 Interaction_TakeChoice() == 0;
    Interaction_ShowChoice(ops, 3);
    Interaction_ChoiceMove(-1);
    bool volta = Interaction_MessageLine(2) && strcmp(Interaction_MessageLine(2), "> TALVEZ") == 0;
    Interaction_CloseMessage();
    static const char *const msg[1] = { "SO UMA MENSAGEM" };
    Interaction_ShowMessage(msg, 1);
    bool comum = !Interaction_ChoiceOpen();
    Interaction_CloseMessage();
    Script_SetFlagWords(antes);
    bool ok = aberta && marcou && flags && volta && comum && Interaction_TakeChoice() == 0;
    printf("PS1ENGINE:ESCOLHATEST %s aberta=%d marcou=%d escolha=%u flags=%d volta=%d comum=%d\n", ok ? "OK" : "FAIL", (int)aberta,
           (int)marcou, (unsigned)esc, (int)flags, (int)volta, (int)comum);

    /* RETRATOTEST (EF59, 04/12): o retrato só com a caixa aberta, desenhado (o quadro 0 do 1º atlas, um POLY_FT4 a mais
     * no pool) e tirado com o atlas -1 */
    {
        static uint8_t pool[64] __attribute__((aligned(4)));
        static uint32_t ot[2];
        static const char *const linha[1] = { "OLHE." };
        int ra;
        uint32_t rq, usado = 0;
        Interaction_Retrato(0, 0);
        bool fechada = Interaction_RetratoAtual(&ra, &rq);
        Interaction_ShowMessage(linha, 1);
        bool aberta2 = Interaction_RetratoAtual(&ra, &rq) && ra == 0 && rq == 0;
        int desenhou = g_SpriteAtlasCount > 0 ? Sprites_Desenhar2D(0, 0, 16, 166, ot, pool, &usado, sizeof pool) : -1;
        Interaction_Retrato(-1, 0);
        bool tirado = Interaction_RetratoAtual(&ra, &rq);
        Interaction_CloseMessage();
        bool ok2 = !fechada && aberta2 && !tirado && (desenhou == 1 ? usado == sizeof(POLY_FT4) : desenhou == -1);
        printf("PS1ENGINE:RETRATOTEST %s fechada=%d aberta=%d desenhou=%d (%u bytes) tirado=%d\n", ok2 ? "OK" : "FAIL", (int)fechada,
               (int)aberta2, desenhou, (unsigned)usado, (int)tirado);
    }
}

/*
 * FILMEPS1 (item 54d): o filme da aba Filme 3D que uma cena usa, no jogador de verdade: o clipe f3d_nome achado pelo
 * nome (CUT_CLIP_FILME + k), sem laço, com a pose andando pelos quadros de vídeo (1 s = as poses de 1 s do clipe, a grade
 * de 29,97 no NTSC) e mudando de verdade (o corpo da tomada), e parado no fim. SKIP sem filme nas cenas.
 * 31/10 (DT-334): também quanto o corpo inteiro andou da primeira à última pose (a peça que menos andou, em cm): o
 * ator que anda pela sala leva todas as peças junto; o ator no lugar, perto de 0 (o gate confere com o --anda).
 */
/* a soma da diferença de rotação (Q12) da peça p entre duas matrizes */
static int troca_dif(const MATRIX *a, const MATRIX *b) {
    int d = 0;
    for (int i = 0; i < 9; i++) {
        int x = a->m[i / 3][i % 3] - b->m[i / 3][i % 3];
        d += x < 0 ? -x : x;
    }
    return d;
}

/* TROCATEST (F26): o jogador anda no clipe 0, troca para o 1; o salto da peça que mais muda no quadro da troca, com a
 * troca suave e sem ela (troca = 0 à força); depois de CHAR_TROCA_MS a pose é a do clipe novo puro. */
static void Ps1_TrocaSelfTest(void) {
    const CharModel *m = s_has_player_char ? s_player_char.model : NULL;
    if (!m || m->clip_count < 2 || !Character_Require(m) || !m->clips[0].poses || !m->clips[1].poses) {
        printf("PS1ENGINE:TROCATEST SKIP o jogador sem 2 clipes\n");
        return;
    }
    uint32_t hz = VideoHz();
    int suave = 0, seco = 0, resto = 0;
    for (uint32_t p = 0; p < m->part_count; p++) {
        CharInstance a, b;
        MATRIX antes, depois;
        Character_Init(&a, m);
        Character_Advance(&a, hz / 3u, hz);
        Character_PoseMatrix(&a, p, &antes);
        b = a;
        Character_Play(&a, 1, 1);
        Character_Play(&b, 1, 1);
        b.troca = 0; /* a troca seca de antes */
        Character_Advance(&a, 1, hz);
        Character_Advance(&b, 1, hz);
        Character_PoseMatrix(&a, p, &depois);
        int d = troca_dif(&antes, &depois);
        if (d > suave) suave = d;
        Character_PoseMatrix(&b, p, &depois);
        d = troca_dif(&antes, &depois);
        if (d > seco) seco = d;
        Character_Advance(&a, hz * CHAR_TROCA_MS / 1000u + 1u, hz);
        Character_Advance(&b, hz * CHAR_TROCA_MS / 1000u + 1u, hz);
        Character_PoseMatrix(&a, p, &antes);
        Character_PoseMatrix(&b, p, &depois);
        resto += troca_dif(&antes, &depois) + (a.troca != 0);
    }
    int ok = seco < 200 || suave * 3 <= seco; /* clipes quase iguais: nada a medir */
    printf("PS1ENGINE:TROCATEST %s salto no quadro da troca %d (seco %d); depois de %d ms igual ao clipe novo: %s\n",
           ok && resto == 0 ? "OK" : "FAIL", suave, seco, CHAR_TROCA_MS, resto == 0 ? "sim" : "NAO");
}

static void Ps1_FilmSelfTest(void) {
    if (g_CutsceneFilmCount == 0) {
        printf("PS1ENGINE:FILMEPS1 SKIP nenhuma cena usa um filme 3D\n");
        return;
    }
    const CharModel *m = s_has_player_char ? s_player_char.model : NULL;
    int f = m ? Character_FindClip(m, g_CutsceneFilms[0]) : -1;
    if (f < 0 || !Character_Require(m)) {
        printf("PS1ENGINE:FILMEPS1 FAIL o jogador nao tem o clipe %s (o build sem o filme?)\n", g_CutsceneFilms[0]);
        return;
    }
    const CharClip *cl = &m->clips[f];
    CharInstance ci;
    Character_Init(&ci, m);
    Character_Play(&ci, f, 1);
    MATRIX a, b;
    Character_PoseMatrix(&ci, 0, &a);
    uint32_t hz = VideoHz();
    Character_Advance(&ci, hz, hz); /* 1 s de quadros de vídeo */
    uint16_t pose1s = ci.frame;
    /* a peça que mais mudou entre o começo e 1 s */
    int mudou = 0;
    for (uint32_t p = 0; p < m->part_count; p++) {
        Character_Init(&ci, m);
        Character_Play(&ci, f, 1);
        Character_PoseMatrix(&ci, p, &a);
        Character_Advance(&ci, hz / 2u, hz);
        Character_PoseMatrix(&ci, p, &b);
        int d = 0;
        for (int i = 0; i < 9; i++) {
            int x = a.m[i / 3][i % 3] - b.m[i / 3][i % 3];
            d += x < 0 ? -x : x;
        }
        if (d > mudou) mudou = d;
    }
    /* o corpo inteiro andou: a peça que menos se moveu entre a primeira e a última pose (1024 unidades = 1 m) */
    int32_t anda_cm = 0x7FFFFFFF;
    for (uint32_t p = 0; p < m->part_count; p++) {
        Character_PoseAt(m, f, 0, p, 0, &a);
        Character_PoseAt(m, f, cl->frame_count - 1u, p, 0, &b);
        int32_t dx = b.t[0] - a.t[0], dy = b.t[1] - a.t[1], dz = b.t[2] - a.t[2];
        int32_t d = (int32_t)SquareRoot0(dx * dx + dy * dy + dz * dz) * 100 / 1024;
        if (d < anda_cm) anda_cm = d;
    }
    if (m->part_count == 0) anda_cm = 0;
    /* até o fim: o clipe sem laço para na última pose */
    for (uint32_t k = 0; k < 40u && !ci.finished; k++) Character_Advance(&ci, hz, hz);
    bool ok = !cl->loop && pose1s == cl->fps && mudou > 100 && ci.finished && ci.frame == cl->frame_count - 1u;
    printf(ok ? "PS1ENGINE:FILMEPS1 OK o clipe %s do jogador: %u poses a %u por segundo, sem laco; 1 s = a pose %u; a peca que mais muda em 0,5 s: %d/4096; laco %u, fim %u na pose %u; o corpo anda %d cm\n"
              : "PS1ENGINE:FILMEPS1 FAIL o clipe %s: %u poses a %u por segundo; 1 s = a pose %u; mudou %d; laco %u, fim %u na pose %u; anda %d cm\n",
           g_CutsceneFilms[0], (unsigned)cl->frame_count, (unsigned)cl->fps, (unsigned)pose1s, mudou, (unsigned)cl->loop, (unsigned)ci.finished, (unsigned)ci.frame, (int)anda_cm);
}

#ifdef PS1_SELFTEST_CAPTURA
/*
 * CAPTURAPS1 (31/10, item B da captura; só no build do gate "filme3d"): o "andar" do jogador gravado no celular (o
 * .SKEL32 do Modelo 3D importado na aba Filme 3D com o nome do clipe "andar"). O clipe repete (trocou o andar com laço),
 * tem os passos (os pés trocando de apoio, para o som) e a emenda do fim no começo não pula: a maior diferença de uma
 * peça entre a última pose e a primeira fica no máximo no dobro da maior entre duas poses vizinhas.
 */
static int capt_dif(const MATRIX *a, const MATRIX *b) {
    int d = 0;
    for (int i = 0; i < 9; i++) {
        int x = a->m[i / 3][i % 3] - b->m[i / 3][i % 3];
        d += x < 0 ? -x : x;
    }
    return d;
}

static void Ps1_CapturaSelfTest(void) {
    const CharModel *m = s_has_player_char ? s_player_char.model : NULL;
    int f = m ? Character_FindClip(m, "andar") : -1;
    if (f < 0 || !Character_Require(m)) {
        printf("PS1ENGINE:CAPTURAPS1 FAIL o jogador nao tem o clipe andar\n");
        return;
    }
    const CharClip *cl = &m->clips[f];
    uint32_t n = cl->frame_count;
    int vizinho = 0, emenda = 0;
    MATRIX a, b;
    for (uint32_t p = 0; p < m->part_count; p++) {
        for (uint32_t k = 0; k + 1u < n; k++) {
            Character_PoseAt(m, f, k, p, 0, &a);
            Character_PoseAt(m, f, k + 1u, p, 0, &b);
            int d = capt_dif(&a, &b);
            if (d > vizinho) vizinho = d;
        }
        Character_PoseAt(m, f, n - 1u, p, 0, &a);
        Character_PoseAt(m, f, 0, p, 0, &b);
        int d = capt_dif(&a, &b);
        if (d > emenda) emenda = d;
    }
    bool ok = cl->loop && cl->step_count >= 2u && n >= 2u && vizinho > 0 && emenda <= 2 * vizinho;
    printf("PS1ENGINE:CAPTURAPS1 %s o andar do jogador: %u poses a %u por segundo, laco %u, %u passos; a emenda %d/4096 (a maior entre vizinhas %d)\n",
           ok ? "OK" : "FAIL", (unsigned)n, (unsigned)cl->fps, (unsigned)cl->loop, (unsigned)cl->step_count, emenda, vizinho);
}
#endif /* #ifdef PS1_SELFTEST_CAPTURA */

/*
 * CUTSCENETEST: a 1ª cena do jogo.
 *  - a vista da câmera no PS1 (inteiros) bate com a que o Studio calculou (g_CutsceneCheck, 3 instantes);
 *  - tocada quadro a quadro, dura o tempo certo, toca todos os sons, mostra a 1ª legenda e o fade chega perto do fim;
 *  - START pula (se a cena deixar), "uma vez só" não volta, e as cenas vistas vão e voltam no save (bits 16-31).
 */
/*
 * DUCKTEST (DT-333, 23/10): a trilha "Música" da cena. Uma cena de 1 s com o volume indo a 30 % em 100 ms e a 100 % em
 * 500 ms: depois de 200 ms o pedido é 30 e o volume chega lá em ~0,25 s (7 por quadro, sem pular); depois de 600 ms volta
 * a 100; e o pular no meio de uma fala também devolve a música a 100.
 */
static void Ps1_DuckSelfTest(void) {
    static const CutMusic mus[2] = { { 100, 30, { 0, 0, 0 } }, { 500, 100, { 0, 0, 0 } } };
    static Cutscene fake;
    memset(&fake, 0, sizeof(fake));
    fake.id = "DUCK";
    fake.duration_ms = 1000;
    fake.skippable = 1;
    fake.video = -1;
    fake.music_count = 2;
    fake.music = mus;
    uint32_t antes = CDAudio_Duck();
    Cutscene_Start(&fake);
    Cutscene_Update(12, 60, false); /* 200 ms: passou a 1ª chave */
    uint32_t q = 0, d_meio = 0;
    bool degraus = true;
    for (; q < 30 && CDAudio_Duck() != 30; q++) {
        uint32_t a = CDAudio_Duck();
        CDAudio_UpdateFade();
        if (a - CDAudio_Duck() > 7) degraus = false;
        if (q == 2) d_meio = CDAudio_Duck();
    }
    uint32_t chegou = CDAudio_Duck();
    Cutscene_Update(24, 60, false); /* 600 ms: a 2ª chave */
    for (int k = 0; k < 30; k++) CDAudio_UpdateFade();
    uint32_t voltou = CDAudio_Duck();
    /* pular no meio da fala: volta a 100 */
    Cutscene_Start(&fake);
    Cutscene_Update(12, 60, false);
    for (int k = 0; k < 30; k++) CDAudio_UpdateFade();
    uint32_t na_fala = CDAudio_Duck();
    Cutscene_Update(1, 60, true);
    for (int k = 0; k < 30; k++) CDAudio_UpdateFade();
    uint32_t pulou = CDAudio_Duck();
    bool ok = antes == 100 && chegou == 30 && degraus && d_meio < 100 && d_meio > 30 && q >= 9 && q <= 12 && voltou == 100 &&
              na_fala == 30 && pulou == 100 && !Cutscene_Active();
    if (ok)
        printf("PS1ENGINE:DUCKTEST OK a musica foi a 30%% em %u quadros (sem pular), voltou a %u%% na chave e a %u%% ao pular\n", (unsigned)q,
               (unsigned)voltou, (unsigned)pulou);
    else
        printf("PS1ENGINE:DUCKTEST FAIL quadros=%u chegou=%u voltou=%u pulou=%u (antes %u, meio %u, na fala %u)\n", (unsigned)q,
               (unsigned)chegou, (unsigned)voltou, (unsigned)pulou, (unsigned)antes, (unsigned)d_meio, (unsigned)na_fala);
}

/*
 * CUTCURVA (P37, 14/11/2026): a curva Catmull-Rom da câmera das cenas (o ease 2) igual à do Studio: as 4 chaves fixas
 * (-3000, 1200, 5000, 2600) e 200 pontos do trecho do meio somados (soma * 31 + ponto, em 32 bits) dão o número que o
 * CutsceneMath.CurvaTesteSoma do Studio dá (1836507477); a curva passa pelas duas chaves e a velocidade entre passos
 * vizinhos muda no máximo 4 unidades dentro do trecho.
 */
/*
 * AREATEST (P34, 14/11/2026): as áreas de evento. Uma caixa (área 1, ficar a cada 4) e um caminho que fica fora 3
 * quadros, dentro 11 e fora 3: 1 entrar, o ficar nos quadros 4 e 8 de dentro e 1 sair (o mesmo caminho do teste do PS2,
 * Ps2CenaTests). A área 2, "uma vez", entra 2 vezes e só a 1ª conta. Outra sala não conta.
 */
static uint16_t s_area_ev[24], s_area_ar[24];
static uint32_t s_area_n;
static void AreaTesteAnota(uint16_t evento, uint16_t area) {
    if (s_area_n < 24) {
        s_area_ev[s_area_n] = evento;
        s_area_ar[s_area_n] = area;
    }
    s_area_n++;
}
static void Ps1_AreaSelfTest(void) {
    static const ScriptArea areas[2] = {
        { .id = 1, .room = 5, .x0 = 0, .z0 = 0, .x1 = 2048, .z1 = 2048, .cada = 4, .uma_vez = 0 },
        { .id = 2, .room = 5, .x0 = 4096, .z0 = 0, .x1 = 6144, .z1 = 2048, .cada = 30, .uma_vez = 1 },
    };
    Script_AreasZerar();
    s_area_n = 0;
    for (int q = 0; q < 17; q++) {
        int32_t x = (q >= 3 && q < 14) ? 1024 : -1024;
        Script_AreasCom(areas, 2, 5, x, 1024, AreaTesteAnota);
    }
    uint32_t n1 = s_area_n;
    bool a1 = n1 == 4 && s_area_ev[0] == SCRIPT_EV_AREA_ENTRAR && s_area_ev[1] == SCRIPT_EV_AREA_FICAR &&
              s_area_ev[2] == SCRIPT_EV_AREA_FICAR && s_area_ev[3] == SCRIPT_EV_AREA_SAIR && s_area_ar[0] == 1 && s_area_ar[3] == 1;
    /* a área 2 (uma vez): entra, sai, entra de novo; e a sala 6 com a mesma posição não conta */
    s_area_n = 0;
    Script_AreasCom(areas, 2, 5, 5000, 1024, AreaTesteAnota);
    Script_AreasCom(areas, 2, 5, 9000, 1024, AreaTesteAnota);
    Script_AreasCom(areas, 2, 5, 5000, 1024, AreaTesteAnota);
    Script_AreasCom(areas, 2, 6, 1024, 1024, AreaTesteAnota);
    bool a2 = s_area_n == 2 && s_area_ev[0] == SCRIPT_EV_AREA_ENTRAR && s_area_ar[0] == 2 && s_area_ev[1] == SCRIPT_EV_AREA_SAIR;
    Script_AreasZerar();
    printf("PS1ENGINE:AREATEST %s caminho de 17 quadros: %u eventos (1 entrar, 2 ficar, 1 sair); a uma vez: %u (entrar e sair, a 2a entrada nao conta)\n",
           a1 && a2 ? "OK" : "FAIL", (unsigned)n1, (unsigned)s_area_n);
}

#define CUTCURVA_SOMA 1836507477
static void Ps1_CutCurvaSelfTest(void) {
    uint32_t soma = 0;
    int32_t ant = 0, vel_ant = 0, salto = 0;
    for (int i = 0; i < 200; i++) {
        int32_t t = i * 4096 / 199;
        int32_t v = Cutscene_CurvaQ12(-3000, 1200, 5000, 2600, t);
        soma = soma * 31u + (uint32_t)v;
        if (i > 0) {
            int32_t vel = v - ant;
            if (i > 1) {
                int32_t dv = vel - vel_ant;
                if (dv < 0) dv = -dv;
                if (dv > salto) salto = dv;
            }
            vel_ant = vel;
        }
        ant = v;
    }
    int32_t p0 = Cutscene_CurvaQ12(-3000, 1200, 5000, 2600, 0), p1 = Cutscene_CurvaQ12(-3000, 1200, 5000, 2600, 4096);
    bool ok = (int32_t)soma == CUTCURVA_SOMA && p0 == 1200 && p1 == 5000 && salto <= 4; /* (a aceleração da curva + o arredondamento: 3) */
    printf("PS1ENGINE:CUTCURVA %s soma %d (o Studio %d), pontas %d e %d, maior salto de velocidade %d por passo\n", ok ? "OK" : "FAIL",
           (int)(int32_t)soma, CUTCURVA_SOMA, (int)p0, (int)p1, (int)salto);
}

static void Ps1_CutsceneSelfTest(void) {
    if (g_CutsceneCheckIndex < 0) {
        printf("PS1ENGINE:CUTSCENETEST SKIP o jogo nao tem cenas do motor\n");
        return;
    }
    const Cutscene *c = &g_Cutscenes[g_CutsceneCheckIndex];
    bool ok = true;
    /* o seno do cutscene.c (tabela) erra menos de 1/4096 e os produtos arredondam: a rotação pode diferir uns poucos
     * 1/4096 e a posição ~0,1% da distância da câmera ao centro da sala. Um erro de conta (ordem, sinal) daria milhares. */
    int worst = 0, worst_t = 0;
    bool view_ok = true;
    for (uint32_t i = 0; i < g_CutsceneCheckCount; i++) {
        MATRIX m;
        Cutscene_ViewAt(c, g_CutsceneCheck[i].ms, &m);
        int32_t dist = 0;
        for (int r = 0; r < 3; r++) dist += g_CutsceneCheck[i].view.t[r] < 0 ? -g_CutsceneCheck[i].view.t[r] : g_CutsceneCheck[i].view.t[r];
        for (int r = 0; r < 3; r++) {
            for (int k = 0; k < 3; k++) {
                int d = m.m[r][k] - g_CutsceneCheck[i].view.m[r][k];
                if (d < 0) d = -d;
                if (d > worst) worst = d;
            }
            int d = m.t[r] - g_CutsceneCheck[i].view.t[r];
            if (d < 0) d = -d;
            if (d > worst_t) worst_t = d;
            if (d > 8 + dist / 1024) view_ok = false;
        }
    }
    view_ok = view_ok && worst <= 8; /* a fração do trecho em Q12 num giro grande (150 graus) já dá ~5 */

    /* área: o meio dela (para achar a cena por área) */
    int32_t ax = 0, ay = 0, az = 0;
    if (c->trigger == CUT_TRIGGER_AREA) {
        ax = ((int32_t)c->area.min.vx + c->area.max.vx) / 2;
        ay = ((int32_t)c->area.min.vy + c->area.max.vy) / 2;
        az = ((int32_t)c->area.min.vz + c->area.max.vz) / 2;
    }
    Cutscene_NewGame();
    bool found = Cutscene_Find(c->trigger, c->room, ax, ay, az) == c;
    bool away = c->trigger != CUT_TRIGGER_AREA || Cutscene_Find(c->trigger, c->room, ax + 30000, ay, az) != c;

    /* toca inteira, 1 vblank por vez (60 Hz) */
    Cutscene_Start(c);
    uint32_t bit = 1u << g_CutsceneCheckIndex;
    bool seen = (Cutscene_Seen() & bit) != 0;
    uint32_t frames = 0, max_fade = 0;
    bool text_ok = c->text_count == 0, ended = false;
    while (frames < 8000u) {
        frames++;
        if (Cutscene_Update(1, 60, false)) {
            ended = true;
            break;
        }
        const char *line = Cutscene_TextLine();
        if (c->text_count > 0 && line == c->texts[0].lines[0]) text_ok = true;
        bool white;
        uint32_t f = Cutscene_FadeLevel(&white);
        if (f > max_fade) max_fade = f;
    }
    uint32_t want_frames = (c->duration_ms * 60u + 999u) / 1000u;
    bool time_ok = ended && !Cutscene_Active() && Cutscene_TimeMs() == c->duration_ms && (frames + 1u >= want_frames && frames <= want_frames + 1u);
    bool sounds_ok = Cutscene_SoundsPlayed() == c->sound_count;
    bool fade_ok = c->fade_count == 0 || max_fade >= 200u;
    bool once_ok = !c->once || Cutscene_Find(c->trigger, c->room, ax, ay, az) != c;

    /* pular */
    Cutscene_NewGame();
    Cutscene_Start(c);
    Cutscene_Update(1, 60, false);
    bool skipped = Cutscene_Update(1, 60, true);
    bool skip_ok = c->skippable ? (skipped && !Cutscene_Active()) : (!skipped || c->duration_ms <= 40u);

    /* save: itens embaixo, cenas em cima */
    uint32_t flags = 0x0005u | (Cutscene_Seen() << 16);
    Cutscene_NewGame();
    bool cleared = Cutscene_Seen() == 0;
    Cutscene_SetSeen(flags >> 16);
    bool save_ok = cleared && (Cutscene_Seen() & bit) && (flags & 0xFFFFu) == 0x0005u;

    Cutscene_NewGame();
    ok = view_ok && found && away && seen && time_ok && sounds_ok && text_ok && fade_ok && once_ok && skip_ok && save_ok;
    if (ok) {
        printf("PS1ENGINE:CUTSCENETEST OK %s: camera igual ao Studio (dif %d/4096, posicao %d), %u ms em %u quadros, %u sons, legenda, fade %u, pular, uma vez, save\n",
               c->id, worst, worst_t, (unsigned)c->duration_ms, (unsigned)frames, (unsigned)c->sound_count, (unsigned)max_fade);
    } else {
        printf("PS1ENGINE:CUTSCENETEST FAIL vista=%d(dif %d pos %d) acha=%d fora=%d vista_bit=%d tempo=%d(%u/%u) sons=%d legenda=%d fade=%d(%u) uma=%d pular=%d save=%d\n",
               (int)view_ok, worst, worst_t, (int)found, (int)away, (int)seen, (int)time_ok, (unsigned)frames, (unsigned)want_frames,
               (int)sounds_ok, (int)text_ok, (int)fade_ok, (unsigned)max_fade, (int)once_ok, (int)skip_ok, (int)save_ok);
    }
}

/*
 * COLLISIONTEST: a colisão com o cenário.
 *  - os pontos que o Studio calculou (RoomCollision.ResolveUnits) dão a mesma posição no PS1 (contas iguais);
 *  - andando reto contra a 1ª caixa, o jogador para encostado nela (raio) e não atravessa;
 *  - andando na diagonal, desliza ao longo da caixa (o Z continua andando).
 */
static void Ps1_CollisionSelfTest(void) {
    if (g_CollisionCheckCount == 0) {
        printf("PS1ENGINE:COLLISIONTEST SKIP nenhuma sala tem colisao\n");
        return;
    }
    const RoomDefinition *room = WorldRooms_GetRoom(g_CollisionCheck[0].room_id);
    bool same = room != NULL;
    for (uint32_t k = 0; same && k < g_CollisionCheckCount; k++) {
        int32_t x = g_CollisionCheck[k].x, z = g_CollisionCheck[k].z;
        Collision_Resolve(room, &x, &z, 0, COLLISION_RADIUS);
        if (x != g_CollisionCheck[k].ex || z != g_CollisionCheck[k].ez) {
            printf("PS1ENGINE:COLLISIONTEST FAIL ponto %u: PS1 (%d,%d) Studio (%d,%d)\n", (unsigned)k, (int)x, (int)z,
                   (int)g_CollisionCheck[k].ex, (int)g_CollisionCheck[k].ez);
            same = false;
        }
    }
    /* andar e deslizar: numa sala de teste com uma caixa só (1 x 1 m), para nada atrapalhar */
    static const RoomCollider one = { 0, 0, 1024, 1024, -1843, -154, 0, 0 };
    static RoomDefinition test_room;
    test_room.collider_count = 1;
    test_room.colliders = &one;
    uint32_t real_boxes = room ? room->collider_count : 0u;
    const RoomCollider *b = &one;
    room = &test_room;
    bool stops = false, slides = false;
    {
        int32_t x = b->x0 - 2048, z = (b->z0 + b->z1) / 2;
        for (int i = 0; i < 60; i++) {
            x += 51;
            Collision_Resolve(room, &x, &z, 0, COLLISION_RADIUS);
        }
        stops = x <= b->x0 - COLLISION_RADIUS + 2;
        /* na diagonal (+X e +Z): o X para, o Z continua */
        int32_t dx = b->x0 - 600, dz = b->z0, z0 = dz;
        for (int i = 0; i < 30; i++) {
            dx += 40;
            dz += 40;
            Collision_Resolve(room, &dx, &dz, 0, COLLISION_RADIUS);
        }
        slides = dx <= b->x0 + 2 && dz > z0 + 600;
    }
    bool ok = same && stops && slides;
    printf(ok ? "PS1ENGINE:COLLISIONTEST OK sala=%u %u caixas: pontos iguais ao Studio, para encostado e desliza na diagonal\n"
              : "PS1ENGINE:COLLISIONTEST FAIL sala=%u %u caixas: iguais=%d para=%d desliza=%d\n",
           (unsigned)g_CollisionCheck[0].room_id, (unsigned)real_boxes, (int)same, (int)stops, (int)slides);
}

#ifdef PS1_SELFTEST_GAMEPLAY
/* a sala desenhada pela câmera dela na tela de trás: as linhas do quadro (a CPU montando a OT e a GPU desenhando) e a
 * soma dos pixels de 1 em cada 4 linhas, lida da VRAM (AOTEST e ROBOTEST) */
static uint32_t room_frame(uint16_t *lines, int read_back) {
    uint32_t off = 0;
    ClearOTagR(s_ot[0], OT_LENGTH);
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE); /* aquecimento da cache */
    ClearOTagR(s_ot[0], OT_LENGTH);
    off = 0;
    DRAWENV env = s_draw_env[0];
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    DrawSync(0);
    uint16_t mark = Profiler_Mark();
    RoomRender_Draw(s_ot[0], OT_LENGTH, s_prim_pool[0], &off, PRIM_POOL_SIZE);
    DrawOTagEnv(s_ot[0] + (OT_LENGTH - 1), &env);
    DrawSync(0);
    *lines = Profiler_GetRasterScanlines(mark);
    uint32_t sum = 0;
    for (int y = 0; read_back && y < SCREEN_H; y += 4) {
        RECT rr = { env.clip.x, (short)(env.clip.y + y), SCREEN_W, 1 };
        StoreImage(&rr, (uint32_t *)s_shot_row);
        DrawSync(0);
        for (int x = 0; x < SCREEN_W; x++) {
            uint16_t c = s_shot_row[x];
            sum += (c & 31u) + ((c >> 5) & 31u) + ((c >> 10) & 31u);
        }
    }
    return sum;
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_ArenaSelfTest(void) {
    static uint32_t usado[ARENA_SALAS_MAX], tris[ARENA_SALAS_MAX];
    static const RoomDefinition *salas[ARENA_SALAS_MAX];
    uint32_t n = 0;
    for (uint32_t id = 1; id < 256u && n < ARENA_SALAS_MAX; id++) {
        const RoomDefinition *r = WorldRooms_GetRoom(id);
        if (r) salas[n++] = r;
    }
    if (n == 0) {
        printf("PS1ENGINE:ARENATEST SKIP nenhuma sala\n");
        return;
    }
    SceneArena *spare = SceneManager_GetStagingArena();
    uint32_t pilha0 = Stack_FreeBytes(), erros = 0, falhas = 0;
    for (uint32_t i = 0; i < n; i++) usado[i] = tris[i] = 0xFFFFFFFFu;
    for (uint32_t k = 0; k < ARENA_TROCAS; k++) {
        uint32_t i = k % n;
        SceneArena_Reset(spare);
        int t = RoomRender_Activate(salas[i], spare->base_ptr, (uint32_t)spare->capacity);
        if (t < 0) {
            falhas++;
            continue;
        }
        uint32_t u = RoomRender_ActivateUsed();
        if (usado[i] == 0xFFFFFFFFu) {
            usado[i] = u;
            tris[i] = (uint32_t)t;
        } else if (usado[i] != u || tris[i] != (uint32_t)t) {
            erros++;
        }
    }
    uint32_t pilha1 = Stack_FreeBytes();
    selftest_back_to_active_room();
    bool ok = erros == 0 && falhas == 0 && pilha1 == pilha0;
    printf(ok ? "PS1ENGINE:ARENATEST OK %u ativacoes em %u salas: cada sala sempre os mesmos bytes e triangulos, pilha livre igual (%u)\n"
              : "PS1ENGINE:ARENATEST FAIL %u ativacoes em %u salas: diferentes=%u falhas=%u pilha livre %u -> %u\n",
           (unsigned)ARENA_TROCAS, (unsigned)n, ok ? (unsigned)pilha0 : (unsigned)erros, (unsigned)falhas, (unsigned)pilha0,
           (unsigned)pilha1);
}

/*
 * AOTEST (item 52a): a oclusão de ambiente e o rebote de cor, calculados no PC (rooms.json "oclusao") e gravados no fim
 * do TMD de cada sala; a luz pronta multiplica uma vez, na entrada da sala.
 *   - a conta: 200 x 128/128 = 200, 200 x 64/128 = 100, 255 x 128/128 = 255, 100 x 0 = 0;
 *   - a primeira sala com o bloco: com a oclusão, a luz pronta escurece vértices; sem ela, nenhum; a imagem da sala
 *     pela câmera dela, lida da VRAM, fica mais escura com a oclusão; e as linhas do quadro das duas, para a regra do
 *     orçamento (263 linhas a 60 quadros por segundo).
 */
static void Ps1_AoSelfTest(void) {
    bool math = RoomRender_AoApply(200, 128) == 200 && RoomRender_AoApply(200, 64) == 100 && RoomRender_AoApply(255, 128) == 255 &&
                RoomRender_AoApply(100, 0) == 0;
    SceneArena *spare = SceneManager_GetStagingArena();
    const RoomDefinition *room = NULL;
    uint32_t corners = 0;
    RoomRender_SetAo(1);
    for (uint32_t i = 0; i < g_WorldRoomCount && !room; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (r->cell_count > 0) continue; /* as salas inteiras (as de células carregam pelo foco) */
        if (RoomRender_Activate(r, spare->base_ptr, (uint32_t)spare->capacity) > 0 && RoomRender_AoCorners() > 0) {
            room = r;
            corners = RoomRender_AoCorners();
        }
    }
    if (!room) {
        printf(math ? "PS1ENGINE:AOTEST SKIP nenhuma sala com a oclusao (rooms.json: oclusao desligada); a conta OK\n"
                    : "PS1ENGINE:AOTEST FAIL a conta da multiplicacao errada\n");
        selftest_back_to_active_room();
        return;
    }
    Atmosphere_ApplyWithFogColor((AtmospherePreset)room->atmosphere, room->fog_near, room->fog_far, room->fog_color);
    uint16_t l_on, l_off;
    uint32_t g_on, g_off;
    uint32_t s_on = room_frame(&l_on, 1);
    g_on = RoomRender_GouraudDrawn();
    RoomRender_SetAo(0);
    RoomRender_Activate(room, spare->base_ptr, (uint32_t)spare->capacity);
    uint32_t corners_off = RoomRender_AoCorners();
    uint32_t s_off = room_frame(&l_off, 1);
    g_off = RoomRender_GouraudDrawn();
    RoomRender_SetAo(1);
    bool ok = math && corners > 0 && corners_off == 0 && s_on < s_off;
    printf(ok ? "PS1ENGINE:AOTEST OK sala=%u %u vertices escurecidos (sem a oclusao %u), imagem %u -> %u, degrade %u -> %u tri, linhas %u -> %u (orcamento %u)\n"
              : "PS1ENGINE:AOTEST FAIL sala=%u %u vertices escurecidos (sem a oclusao %u), imagem %u -> %u, degrade %u -> %u tri, linhas %u -> %u (orcamento %u)\n",
           (unsigned)room->id, (unsigned)corners, (unsigned)corners_off, (unsigned)s_off, (unsigned)s_on, (unsigned)g_off, (unsigned)g_on,
           (unsigned)l_off, (unsigned)l_on, (unsigned)PROFILER_LINES_PER_FRAME_NTSC);
    selftest_back_to_active_room();
}

/*
 * VARIANTTEST (B3, 26/10): as variantes de paleta. Uma textura de 4 bits (16x16, todo pixel com a cor 1) e uma paleta
 * de 2 linhas (a cor 1 vermelha na linha 0 e verde na linha 1, como a TIM com variantes que o PC grava) na VRAM; a GPU
 * desenha o mesmo triângulo com a paleta da linha 0 e da linha 1 (o CBA que o TMD grava em cada face) numa área de
 * 16x16, lida de volta. As áreas usadas são guardadas antes e devolvidas depois (podem ser de outra textura).
 */
static void Ps1_VariantSelfTest(void) {
    enum { TX = 768, TY = 448, CX = 784, CY = 464, DX = 704, DY = 400 };
    /* tudo o que vai e volta pelo DMA (LoadImage/StoreImage) alinhado a 4 bytes. 03/11 (DT-445): no buffer comum dos
     * autotestes (g_SelfTestReadback, 8 KB; os 1408 bytes deste teste tiravam da pilha), os começos em múltiplos de 2 */
    uint16_t *comum = (uint16_t *)g_SelfTestReadback;
    uint16_t *save_tex = comum, *save_clut = comum + 64, *save_draw = comum + 96;
    uint16_t *tex = comum + 352, *clut = comum + 416, *readback = comum + 448;
    _Static_assert((448 + 16 * 16) * 2 <= sizeof(g_SelfTestReadback), "o buffer comum não cabe");
    RECT rt = { TX, TY, 4, 16 }, rc = { CX, CY, 16, 2 }, rd = { DX, DY, 16, 16 };
    StoreImage(&rt, (uint32_t *)save_tex);
    StoreImage(&rc, (uint32_t *)save_clut);
    StoreImage(&rd, (uint32_t *)save_draw);
    DrawSync(0);
    for (int i = 0; i < 4 * 16; i++) tex[i] = 0x1111; /* 4 pixels de 4 bits por unidade, todos com a cor 1 */
    memset(clut, 0, 16 * 2 * sizeof(uint16_t));
    clut[1] = 0x001F;      /* linha 0: a cor 1 vermelha */
    clut[16 + 1] = 0x03E0; /* linha 1: a cor 1 verde */
    LoadImage(&rt, (uint32_t *)tex);
    LoadImage(&rc, (uint32_t *)clut);
    DrawSync(0);
    int red[2] = { -1, -1 }, green[2] = { -1, -1 };
    for (int row = 0; row < 2; row++) {
        static POLY_FT3 tri;
        static uint32_t ot[8];
        ClearOTagR(ot, 8);
        setPolyFT3(&tri);
        setRGB0(&tri, 128, 128, 128);
        setXY3(&tri, 0, 0, 32, 0, 0, 32);
        setUV3(&tri, 0, TY - 256, 15, TY - 256, 0, TY - 256 + 15);
        tri.tpage = (uint16_t)getTPage(0, 0, TX, 256);
        tri.clut = (uint16_t)getClut(CX, CY + row);
        addPrim(ot + 4, &tri);
        DRAWENV env;
        SetDefDrawEnv(&env, DX, DY, 16, 16);
        env.isbg = 1;
        setRGB0(&env, 0, 0, 0);
        env.dtd = 0;
        DrawOTagEnv(ot + 7, &env);
        DrawSync(0);
        StoreImage(&rd, (uint32_t *)readback);
        DrawSync(0);
        uint16_t px = readback[4 * 16 + 4];
        red[row] = px & 31;
        green[row] = (px >> 5) & 31;
    }
    LoadImage(&rt, (uint32_t *)save_tex);
    LoadImage(&rc, (uint32_t *)save_clut);
    LoadImage(&rd, (uint32_t *)save_draw);
    DrawSync(0);
    bool ok = red[0] >= 28 && green[0] == 0 && red[1] == 0 && green[1] >= 28;
    printf(ok ? "PS1ENGINE:VARIANTTEST OK a mesma textura com a paleta da linha 0 (vermelho %d verde %d) e da linha 1 (vermelho %d verde %d): a variante e so o CBA da face\n"
              : "PS1ENGINE:VARIANTTEST FAIL linha 0 (vermelho %d verde %d), linha 1 (vermelho %d verde %d)\n",
           red[0], green[0], red[1], green[1]);
}

/*
 * LUZTEST (A2, 26/10): a luz assada do PC. A conta num TMD feito à mão (RoomRender_LuzSelfTest: o bloco LUZ1 lido, a
 * cor do canto = base x byte do PC + só a lâmpada ligável) e, se o jogo tem salas com a luz assada (rooms.json
 * luzAssada), a 1ª sala inteira com ela: os cantos usaram o bloco, desligando a luz assada a imagem muda (volta a conta
 * do console) e o custo do quadro não sobe com ela.
 */
static void Ps1_LuzSelfTest(void) {
    char m[200];
    int unit = RoomRender_LuzSelfTest(m);
    SceneArena *spare = SceneManager_GetStagingArena();
    const RoomDefinition *room = NULL;
    uint32_t corners = 0;
    RoomRender_SetLuzAssada(1);
    for (uint32_t i = 0; i < g_WorldRoomCount && !room; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (r->cell_count > 0) continue;
        if (RoomRender_Activate(r, spare->base_ptr, (uint32_t)spare->capacity) > 0 && RoomRender_LuzCorners() > 0) {
            room = r;
            corners = RoomRender_LuzCorners();
        }
    }
    if (!room) {
        printf(unit ? "PS1ENGINE:LUZTEST OK %s; nenhuma sala com a luz assada (rooms.json luzAssada desligada)\n"
                    : "PS1ENGINE:LUZTEST FAIL %s\n", m);
        selftest_back_to_active_room();
        return;
    }
    Atmosphere_ApplyWithFogColor((AtmospherePreset)room->atmosphere, room->fog_near, room->fog_far, room->fog_color);
    uint16_t l_on, l_off;
    uint32_t s_on = room_frame(&l_on, 1);
    RoomRender_SetLuzAssada(0);
    RoomRender_Activate(room, spare->base_ptr, (uint32_t)spare->capacity);
    uint32_t corners_off = RoomRender_LuzCorners();
    uint32_t s_off = room_frame(&l_off, 1);
    RoomRender_SetLuzAssada(1);
    /* o custo: a cor é a mesma cópia da luz pronta, mas o canto com luz diferente vira degradê (G3/GT3, mais caro que o
     * liso; o PC deixa liso o triângulo de luz quase igual): no máximo 1/10 a mais que a luz do console */
    bool ok = unit && corners > 0 && corners_off == 0 && s_on != s_off && l_on <= l_off + l_off / 10u;
    printf(ok ? "PS1ENGINE:LUZTEST OK %s; sala=%u %u cantos com a luz assada (desligada %u), imagem %u -> %u, linhas %u -> %u (orcamento %u)\n"
              : "PS1ENGINE:LUZTEST FAIL %s; sala=%u %u cantos com a luz assada (desligada %u), imagem %u -> %u, linhas %u -> %u (orcamento %u)\n",
           m, (unsigned)room->id, (unsigned)corners, (unsigned)corners_off, (unsigned)s_off, (unsigned)s_on, (unsigned)l_off,
           (unsigned)l_on, (unsigned)PROFILER_LINES_PER_FRAME_NTSC);
    selftest_back_to_active_room();
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_RoboSelfTest(void) {
    Ps1_RoboSalas(0, 0);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * WALKTEST: degraus e andares (caixas COLLIDER_PISO), numa sala de teste: um degrau de 30 cm, uma plataforma de 60 cm
 * e um bloco de 1,5 m, lado a lado. Andando em +X a partir do chão, o jogador sobe o degrau e a plataforma (aos
 * poucos, não de uma vez) e para encostado no bloco (alto demais: é parede). Voltando, cai da plataforma no degrau e
 * do degrau no chão, com gravidade (não de uma vez). As contas são as do RoomCollision.StepUnits do Studio.
 */
static void Ps1_WalkSelfTest(void) {
    static const RoomCollider boxes[3] = {
        { 1024, 0, 2048, 1024, -307, 0, 0, COLLIDER_PISO },
        { 2048, 0, 3072, 1024, -614, 0, 0, COLLIDER_PISO },
        { 3072, 0, 4096, 1024, -1536, 0, 0, COLLIDER_PISO },
    };
    static RoomDefinition room;
    room.collider_count = 3;
    room.colliders = boxes;
    int32_t x = 0, z = 512, y = 0, fall = 0;
    bool climbs_slowly = false, saw_step = false;
    for (int i = 0; i < 120; i++) {
        int32_t before = y;
        x += 40;
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        if (before - y > 0 && before - y <= STEP_RISE) climbs_slowly = true;
        if (y == -307) saw_step = true;
    }
    bool stops = x <= 3072 - COLLISION_RADIUS + 2 && x >= 3072 - COLLISION_RADIUS - 2, on_top = y == -614;
    int32_t top_x = x;
    bool falls_slowly = false;
    for (int i = 0; i < 120; i++) {
        int32_t before = y;
        x -= 40;
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        if (y > before && y < -307 && before == -614) falls_slowly = true; /* 1º quadro da queda: ainda no ar */
    }
    bool back = y == 0 && fall == 0;
    bool ok = climbs_slowly && saw_step && stops && on_top && falls_slowly && back;
    printf(ok ? "PS1ENGINE:WALKTEST OK sobe degrau e plataforma, para no bloco x=%d, cai de volta y=%d\n"
              : "PS1ENGINE:WALKTEST FAIL x=%d y=%d sobe=%d degrau=%d para=%d topo=%d cai=%d volta=%d\n",
           (int)top_x, (int)y, (int)climbs_slowly, (int)saw_step, (int)stops, (int)on_top, (int)falls_slowly, (int)back);
}

/*
 * JUMPTEST: o pulo. Numa sala sem piso, parado: sobe ~52 cm, fica uns 37 quadros no ar, volta exatamente à altura de
 * onde saiu e não pula de novo no ar. Numa sala com uma caixa de 70 cm (alta demais para subir andando): andando contra
 * ela o jogador para; pulando e andando, termina em cima dela. As contas são as do RoomCollision do Studio.
 */
static void Ps1_JumpSelfTest(void) {
    static RoomDefinition empty, room;
    static const RoomCollider box = { 1024, 0, 2048, 1024, -700, 0, 0, COLLIDER_PISO };
    room.collider_count = 1;
    room.colliders = &box;
    int32_t y = -100, fall = 0, apex = -100, frames = 0;
    bool started = Collision_TryJump(&empty, 0, 0, &y, &fall, -100) != 0;
    bool again = Collision_TryJump(&empty, 0, 0, &y, &fall, -100) != 0; /* no ar: não pula de novo */
    while (fall != 0 && frames < 200) {
        Collision_StepY(&empty, 0, 0, &y, &fall, -100);
        if (y < apex) apex = y;
        frames++;
    }
    bool flat = started && !again && y == -100 && apex <= -100 - 500 && apex >= -100 - 560 && frames >= 30 && frames <= 45;
    /* a caixa: sem pular, para encostado; pulando, sobe */
    int32_t x = 0, z = 512, wy = 0, wf = 0;
    for (int i = 0; i < 60; i++) {
        x += 40;
        Collision_Resolve(&room, &x, &z, wy, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &wy, &wf, 0);
    }
    bool blocked = wy == 0 && x <= 1024 - COLLISION_RADIUS + 2;
    Collision_TryJump(&room, x, z, &wy, &wf, 0);
    for (int i = 0; i < 25; i++) { /* 1 m andando: fica em cima da caixa (que tem 1 m) */
        x += 40;
        Collision_Resolve(&room, &x, &z, wy, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &wy, &wf, 0);
    }
    bool on_box = wy == -700 && x > 1024;
    bool ok = flat && blocked && on_box;
    printf(ok ? "PS1ENGINE:JUMPTEST OK pulo de %d unidades, %d quadros no ar; subiu na caixa de 70 cm pulando\n"
              : "PS1ENGINE:JUMPTEST FAIL pulo=%d quadros=%d comecou=%d de_novo=%d voltou_y=%d parou=%d caixa_y=%d x=%d\n",
           (int)(-100 - apex), (int)frames, (int)started, (int)again, (int)y, (int)blocked, (int)wy, (int)x);
}

/*
 * NAVFLOORTEST: inimigos e andares, numa sala de teste de 8 x 4 m: uma plataforma de 1,5 m (alta demais para subir
 * direto: é parede vista do chão) e uma escada de 6 degraus de 25 cm encostada nela. Com o jogador em cima da
 * plataforma, um "inimigo" no chão segue Nav_Direction andando como os inimigos andam (Collision_Resolve e
 * Collision_StepY): tem de chegar lá em cima passando pela escada. Depois, com o jogador no chão, ele desce (cai da
 * plataforma ou volta pela escada) e chega ao chão. No fim a grade da sala de verdade volta.
 */
static void Ps1_NavFloorSelfTest(const RoomDefinition *real) {
    static RoomCollider boxes[7];
    static const RoomAABB bounds = { { 0, -3072, 0, 0 }, { 8192, 0, 4096, 0 } };
    static RoomDefinition room;
    for (int i = 0; i < 6; i++) {
        RoomCollider s = { (int16_t)(1024 + 512 * i), 0, (int16_t)(1024 + 512 * (i + 1)), 1024, (int16_t)(-256 * (i + 1)), 0, 0, COLLIDER_PISO };
        boxes[i] = s;
    }
    RoomCollider plat = { 4096, 0, 8192, 4096, -1536, 0, 0, COLLIDER_PISO };
    boxes[6] = plat;
    room.collider_count = 7;
    room.colliders = boxes;
    room.aabb_count = 1;
    room.aabbs = &bounds;
    Nav_EnterRoom(&room);
    uint32_t nodes = Nav_NodeCount();
    /* subir: do chão (atrás da escada) até o meio da plataforma */
    int32_t x = 512, y = 0, z = 3584, fall = 0;
    Nav_SetGoal(6144, -1536, 2560);
    uint16_t start = Nav_DistanceAt(x, y, z);
    uint32_t steps = 0;
    bool stairs = false;
    while (Nav_DistanceAt(x, y, z) > 0 && steps < 600u) {
        int32_t dx, dz;
        if (!Nav_Direction(x, y, z, &dx, &dz)) break;
        x += dx / 32; /* 12,5 cm */
        z += dz / 32;
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        if (y < -100 && y > -1500 && z < 1024) stairs = true; /* no meio da subida, em cima da escada */
        steps++;
    }
    for (int i = 0; i < 40; i++) Collision_StepY(&room, x, z, &y, &fall, 0); /* termina de subir o último degrau */
    bool up = Nav_DistanceAt(x, y, z) == 0 && y == -1536 && stairs;
    uint32_t up_steps = steps;
    /* descer: o jogador no chão, longe da escada */
    Nav_SetGoal(512, 0, 3584);
    steps = 0;
    while (Nav_DistanceAt(x, y, z) > 0 && steps < 600u) {
        int32_t dx, dz;
        if (!Nav_Direction(x, y, z, &dx, &dz)) break;
        x += dx / 32;
        z += dz / 32;
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        steps++;
    }
    for (int i = 0; i < 60; i++) Collision_StepY(&room, x, z, &y, &fall, 0);
    bool down = Nav_DistanceAt(x, y, z) == 0 && y == 0;
    bool ok = up && down && start != NAV_FAR && nodes > 0;
    printf(ok ? "PS1ENGINE:NAVFLOORTEST OK subiu a escada ate a plataforma em %u passos (caminho de %u celulas, %u lugares na grade) e desceu em %u\n"
              : "PS1ENGINE:NAVFLOORTEST FAIL passos=%u caminho=%u lugares=%u descida=%u subiu=%d escada=%d desceu=%d x=%d y=%d z=%d\n",
           (unsigned)up_steps, (unsigned)start, (unsigned)nodes, (unsigned)steps, (int)up, (int)stairs, (int)down, (int)x, (int)y, (int)z);
    Nav_EnterRoom(real);
}

/*
 * NAVPILARTEST (H4, 11/11/2026): o pilar. Sala de teste de 8 x 4 m com uma coluna de 1 x 1 m (do chão a 3 m) no meio,
 * entre o "inimigo" (a 1 m da parede da esquerda) e o jogador (a 1 m da da direita), os três na mesma linha. Em linha
 * reta, empurrado pela colisão, ele empaca na coluna; seguindo a grade (Nav_Direction), andando como os inimigos andam
 * (Collision_Resolve e Collision_StepY), ele contorna e chega, sem nunca entrar na coluna.
 */
static void Ps1_NavPilarSelfTest(const RoomDefinition *real) {
    static const RoomCollider pilar = { 3584, 1536, 4608, 2560, -3072, 0, 0, 0 };
    static const RoomAABB bounds = { { 0, -3072, 0, 0 }, { 8192, 0, 4096, 0 } };
    static RoomDefinition room;
    room.collider_count = 1;
    room.colliders = &pilar;
    room.aabb_count = 1;
    room.aabbs = &bounds;
    Nav_EnterRoom(&room);
    /* em linha reta: 12,5 cm por passo para a direita, 600 passos */
    int32_t x = 1024, z = 2048, y = 0, fall = 0;
    for (int i = 0; i < 600; i++) {
        x += 128;
        Collision_KeepInRoom(&room, &x, &z);
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
    }
    int32_t reto_x = x;
    bool empacou = reto_x < 3584;
    /* pela grade */
    x = 1024;
    z = 2048;
    Nav_SetGoal(7168, 0, 2048);
    uint16_t start = Nav_DistanceAt(x, y, z);
    uint32_t steps = 0;
    bool entrou = false;
    int32_t zmax = 0;
    while (Nav_DistanceAt(x, y, z) > 0 && steps < 600u) {
        int32_t dx, dz;
        if (!Nav_Direction(x, y, z, &dx, &dz)) break;
        x += dx / 32;
        z += dz / 32;
        Collision_KeepInRoom(&room, &x, &z);
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        if (Collision_Penetra(&room, x, z, y, COLLISION_RADIUS)) entrou = true;
        int32_t desvio = z > 2048 ? z - 2048 : 2048 - z;
        if (desvio > zmax) zmax = desvio;
        steps++;
    }
    bool chegou = Nav_DistanceAt(x, y, z) == 0 && x > 6144;
    bool ok = empacou && chegou && !entrou && start != NAV_FAR;
    printf(ok ? "PS1ENGINE:NAVPILARTEST OK em linha reta empacou em x=%d; pela grade contornou o pilar (desvio de %d cm) e chegou em %u passos (caminho de %u celulas)\n"
              : "PS1ENGINE:NAVPILARTEST FAIL reto x=%d desvio=%d passos=%u caminho=%u chegou=%d entrou=%d x=%d z=%d\n",
           (int)reto_x, (int)(zmax * 100 / 1024), (unsigned)steps, (unsigned)start, (int)chegou, (int)entrou, (int)x, (int)z);
    Nav_EnterRoom(real);
}

/*
 * NAV3TEST: três andares no mesmo lugar. Sala de teste de 16 x 4 m: uma laje a 2,25 m (de x = 4,5 m em diante) e outra a
 * 4,5 m (de x = 9 m em diante), cada uma com uma escada de 9 degraus de 25 cm (degraus de 0,5 m, um por célula). No
 * fundo da sala, cada célula tem três lugares em pé: o chão, a 1ª laje e a 2ª. Com o jogador na 2ª laje, um "inimigo"
 * no chão bem embaixo dele (a linha reta não leva a nada) segue a grade: volta até a 1ª escada, sobe, anda até a 2ª,
 * sobe e chega nele, andando como os inimigos andam. A conta é a mesma do NavLevels do Studio.
 */
static void Ps1_Nav3SelfTest(const RoomDefinition *real) {
    static RoomCollider boxes[20];
    static const RoomAABB bounds = { { 0, -6144, 0, 0 }, { 16384, 0, 4096, 0 } };
    static RoomDefinition room;
    int n = 0;
    for (int i = 0; i < 9; i++) { /* escada 1: do chão até a 1ª laje */
        RoomCollider s = { (int16_t)(512 * i), 0, (int16_t)(512 * (i + 1)), 1024, (int16_t)(-256 * (i + 1)), 0, 0, COLLIDER_PISO };
        boxes[n++] = s;
    }
    RoomCollider slab1 = { 4608, 0, 16384, 4096, -2304, -2099, 0, COLLIDER_PISO };
    boxes[n++] = slab1;
    for (int i = 0; i < 9; i++) { /* escada 2: em cima da 1ª laje, até a 2ª */
        RoomCollider s = { (int16_t)(4608 + 512 * i), 0, (int16_t)(4608 + 512 * (i + 1)), 1024, (int16_t)(-2304 - 256 * (i + 1)), -2304, 0, COLLIDER_PISO };
        boxes[n++] = s;
    }
    RoomCollider slab2 = { 9216, 0, 16384, 4096, -4608, -4403, 0, COLLIDER_PISO };
    boxes[n++] = slab2;
    room.collider_count = (uint16_t)n;
    room.colliders = boxes;
    room.aabb_count = 1;
    room.aabbs = &bounds;
    Nav_EnterRoom(&room);
    uint32_t nodes = Nav_NodeCount();
    int32_t x = 12800, y = 0, z = 3584, fall = 0;
    Nav_SetGoal(12800, -4608, 2560);
    uint16_t start = Nav_DistanceAt(x, y, z);
    uint32_t steps = 0;
    int32_t top = 0;
    while (Nav_DistanceAt(x, y, z) > 0 && steps < 1500u) {
        int32_t dx, dz;
        if (!Nav_Direction(x, y, z, &dx, &dz)) break;
        x += dx / 32;
        z += dz / 32;
        Collision_Resolve(&room, &x, &z, y, COLLISION_RADIUS);
        Collision_StepY(&room, x, z, &y, &fall, 0);
        if (y < top) top = y;
        steps++;
    }
    for (int i = 0; i < 40; i++) Collision_StepY(&room, x, z, &y, &fall, 0);
    bool reached = Nav_DistanceAt(x, y, z) == 0 && y == -4608;
    bool ok = reached && start != NAV_FAR && nodes > 0;
    printf(ok ? "PS1ENGINE:NAV3TEST OK do chao ate a 2a laje (4,5 m) por duas escadas em %u passos (caminho de %u celulas, %u lugares na grade)\n"
              : "PS1ENGINE:NAV3TEST FAIL passos=%u caminho=%u lugares=%u chegou=%d x=%d y=%d z=%d mais_alto=%d\n",
           (unsigned)steps, (unsigned)start, (unsigned)nodes, (int)reached, (int)x, (int)y, (int)z, (int)top);
    Nav_EnterRoom(real);
}

static void Ps1_CullSelfTest(void) {
    static const MATRIX ident = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 0, 0, 0 } };
    int32_t h = Atmosphere_CurrentH();
    int32_t edge = 1024 * 160 / h; /* x da borda direita da tela a 1 m (1024) de distância */
    bool math_ok = RoomRender_SphereVisible(&ident, 0, 0, 2048, 100) &&            /* na frente */
                   !RoomRender_SphereVisible(&ident, 0, 0, -2048, 100) &&          /* atrás */
                   !RoomRender_SphereVisible(&ident, 8 * 1024, 0, 1024, 100) &&    /* longe à direita */
                   RoomRender_SphereVisible(&ident, edge + 50, 0, 1024, 100) &&    /* passa da borda, mas encosta na tela */
                   !RoomRender_SphereVisible(&ident, edge + 400, 0, 1024, 100) &&  /* passa da borda com folga */
                   !RoomRender_SphereVisible(&ident, 0, 4 * 1024, 1024, 100) &&    /* muito abaixo */
                   RoomRender_SphereVisible(&ident, 0, 0, -50, 100);               /* a câmera dentro da esfera */
    if (!RoomRender_ActiveRoom()) {
        printf("PS1ENGINE:CULLTEST FAIL sem sala ativa\n");
        return;
    }
    uint32_t front_on, front_off, back_on, back_off, c0, c1, c2, c3;
    uint16_t lf_on, lf_off, lb_on, lb_off;
    /* aquecimento: a primeira passada paga a cache de instruções fria (mediria o código, não o recorte) */
    cull_draw(0, &front_off, &lf_off, &c1);
    cull_draw(1, &front_on, &lf_on, &c0);
    cull_draw(0, &front_off, &lf_off, &c1);
    /* de costas: a vista da sala girada 180 graus em Y */
    static const MATRIX turn = { { { -4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, -4096 } }, { 0, 0, 0 } };
    static MATRIX away;
    CompMatrix((MATRIX *)&turn, (MATRIX *)RoomRender_View(), &away);
    RoomRender_SetViewOverride(&away);
    cull_draw(1, &back_on, &lb_on, &c2);
    cull_draw(0, &back_off, &lb_off, &c3);
    RoomRender_SetViewOverride(NULL);
    printf("PS1ENGINE:CULLTEST de frente: %u linhas sem recorte, %u com recorte\n", (unsigned)lf_off, (unsigned)lf_on);
    /* o recorte nunca tira um triângulo visível (de frente e de costas, iguais com e sem) e de costas custa menos */
    bool ok = math_ok && front_on == front_off && front_on > 0 && back_on == back_off && lb_on < lb_off && c2 > 0;
    printf(ok ? "PS1ENGINE:CULLTEST OK de frente %u tri (iguais com e sem recorte, %u fora) | de costas: %u linhas sem recorte, %u com recorte (%u pedacos fora)\n"
              : "PS1ENGINE:CULLTEST FAIL contas=%d frente %u/%u costas %u/%u linhas %u/%u fora=%u\n",
           ok ? front_on : (unsigned)math_ok, ok ? c0 : front_on, ok ? lb_off : front_off, ok ? lb_on : back_on, ok ? c2 : back_off,
           (unsigned)lb_off, (unsigned)lb_on, (unsigned)c2);
}

/*
 * Autoteste do portal (DT-70): o jogador no centro da caixa de disparo (posição em fix16, como no jogo) tem que
 * disparar o portal; 3 m fora, não. Usa a mesma conversão de unidades do laço do jogo.
 */
static void Ps1_PortalSelfTest(void) {
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    if (!room || room->portal_count == 0) {
        printf("PS1ENGINE:PORTALTEST SKIP sala sem portais\n");
        return;
    }
    const PortalDefinition *p = &room->portals[0];
    int32_t cx = (p->trigger_box.min.vx + p->trigger_box.max.vx) / 2;
    int32_t cy = (p->trigger_box.min.vy + p->trigger_box.max.vy) / 2;
    int32_t cz = (p->trigger_box.min.vz + p->trigger_box.max.vz) / 2;
    SVECTOR inside, outside;
    PlayerUnits(UnitsToFix16(cx), UnitsToFix16(cy), UnitsToFix16(cz), &inside);
    PlayerUnits(UnitsToFix16(cx + 3 * 1024), UnitsToFix16(cy), UnitsToFix16(cz), &outside);
    const PortalDefinition *hit = NULL, *miss = NULL;
    bool in = SceneManager_CheckPortalTrigger(&inside, &hit);
    bool out = SceneManager_CheckPortalTrigger(&outside, &miss);
    if (in && hit == p && !out) {
        printf("PS1ENGINE:PORTALTEST OK sala=%u -> %u caixa=(%d,%d,%d)\n", (unsigned)room->id, (unsigned)p->target_room_id,
               (int)cx, (int)cy, (int)cz);
    } else {
        printf("PS1ENGINE:PORTALTEST FAIL dentro=%d fora=%d\n", (int)in, (int)out);
    }
}

#ifdef PS1_SELFTEST_PORTA
static int Ps1_Caminhar(const RoomDefinition *room, int32_t x0, int32_t z0, int32_t x1, int32_t z1, int32_t y,
                        const PortalDefinition *p, int *passou) {
    int32_t x = x0, z = z0;
    int i;
    *passou = 0;
    for (i = 0; i < 200; i++) {
        int32_t dx = x1 - x, dz = z1 - z;
        int32_t d = (int32_t)Collision_Isqrt((uint32_t)(dx * dx + dz * dz));
        if (d <= 41) return 1;
        x += dx * 41 / d;
        z += dz * 41 / d;
        Collision_Resolve(room, &x, &z, 0, COLLISION_RADIUS);
        if (p) {
            SVECTOR s;
            const PortalDefinition *hit = NULL;
            PlayerUnits(UnitsToFix16(x), UnitsToFix16(y), UnitsToFix16(z), &s);
            if (SceneManager_CheckPortalTrigger(&s, &hit) && hit == p) *passou = 1;
        }
    }
    return 0;
}
#endif /* #ifdef PS1_SELFTEST_PORTA */

static void Ps1_PortaPassaSelfTest(void) {
#ifndef PS1_SELFTEST_PORTA
    printf("PS1ENGINE:PORTAPASSA SKIP sem a porta recortada (o gate corta a parede e compila com -DPS1_SELFTEST_PORTA)\n");
#else
    const RoomDefinition *room = SceneManager_GetActiveRoom();
    if (!room || room->portal_count == 0) {
        printf("PS1ENGINE:PORTAPASSA FAIL sala sem portais\n");
        return;
    }
    const PortalDefinition *p = &room->portals[0];
    int32_t cx = (p->trigger_box.min.vx + p->trigger_box.max.vx) / 2;
    int32_t cy = (p->trigger_box.min.vy + p->trigger_box.max.vy) / 2;
    int32_t cz = (p->trigger_box.min.vz + p->trigger_box.max.vz) / 2;
    int eixo;
    for (eixo = 0; eixo < 2; eixo++) {
        /* eixo 0: atravessa pelo Z (parede fina no Z); 1: pelo X. O lado: 1,5 m na outra direção */
        int32_t ax = eixo ? 1536 : 0, az = eixo ? 0 : 1536, lx = eixo ? 0 : 1536, lz = eixo ? 1536 : 0;
        int passou = 0, passou_lado = 0;
        int chegou = Ps1_Caminhar(room, cx - ax, cz - az, cx + ax, cz + az, cy, p, &passou);
        int lado = Ps1_Caminhar(room, cx - ax + lx, cz - az + lz, cx + ax + lx, cz + az + lz, cy, NULL, &passou_lado);
        if (chegou && passou && !lado) {
            printf("PS1ENGINE:PORTAPASSA OK sala=%u -> %u: o jogador atravessou o vao pelo %s (%d -> %d) e entrou no portal; 1,5 m ao lado a parede segurou\n",
                   (unsigned)room->id, (unsigned)p->target_room_id, eixo ? "X" : "Z", (int)(eixo ? cx - ax : cz - az), (int)(eixo ? cx + ax : cz + az));
            return;
        }
    }
    printf("PS1ENGINE:PORTAPASSA FAIL o jogador nao atravessou o vao do portal sala=%u (centro %d,%d)\n", (unsigned)room->id, (int)cx, (int)cz);
#endif
}

static void Ps1_AtmosphereSelfTest(void) {
    const AtmosphereConfig *sh = &g_AtmospherePresets[ATMOSPHERE_SILENT_HILL_FOG];
    int16_t dqa = 0;
    int32_t dqb = 0;
    uint16_t h = Atmosphere_HFromFov(sh->fov_deg);
    if (!Atmosphere_ComputeFog(sh->near_z, sh->far_z, h, &dqa, &dqb) || !Atmosphere_Apply(ATMOSPHERE_SILENT_HILL_FOG)) {
        printf("PS1ENGINE:ATMOTEST FAIL preset\n");
        return;
    }
    int32_t r_h = gte_read_ctrl(26) & 0xFFFF; /* H é lido de volta com extensão de sinal (psx-spx) */
    int32_t r_dqa = (int16_t)gte_read_ctrl(27);
    int32_t r_dqb = gte_read_ctrl(28);
    int32_t r_fc = gte_read_ctrl(21);
    CVECTOR base = { 200, 100, 50, 0 }, near_c, far_c;
    int32_t ir_near = -1, ir_far = -1;
    atmo_project_and_fog(sh->near_z, &base, &near_c, &ir_near);
    atmo_project_and_fog(sh->far_z, &base, &far_c, &ir_far);
    Atmosphere_Apply(ATMOSPHERE_CLEAR);
    int regs_ok = r_h == h && r_dqa == dqa && r_dqb == dqb && r_fc == (int32_t)sh->fog_r << 4;
    int near_ok = near_c.r >= 196 && near_c.g >= 96 && near_c.g <= 104 && near_c.b <= 54;
    int far_ok = far_c.r >= 166 && far_c.r <= 174 && far_c.g >= 171 && far_c.g <= 179 && far_c.b >= 181;
    if (regs_ok && near_ok && far_ok) {
        printf("PS1ENGINE:ATMOTEST OK h=%d dqa=%d dqb=%d ir0_perto=%d ir0_longe=%d perto=%u,%u,%u longe=%u,%u,%u\n",
               (int)r_h, (int)r_dqa, (int)r_dqb, (int)ir_near, (int)ir_far, near_c.r, near_c.g, near_c.b,
               far_c.r, far_c.g, far_c.b);
    } else {
        printf("PS1ENGINE:ATMOTEST FAIL h=%d/%d dqa=%d/%d dqb=%d/%d fc=%d ir0=%d,%d perto=%u,%u,%u longe=%u,%u,%u\n",
               (int)r_h, (int)h, (int)r_dqa, (int)dqa, (int)r_dqb, (int)dqb, (int)r_fc, (int)ir_near, (int)ir_far,
               near_c.r, near_c.g, near_c.b, far_c.r, far_c.g, far_c.b);
    }

    /* FOGCOLORTEST (23/10): a cor livre da sala (laranja 255,128,0) troca a do Silent Hill nos registradores da GTE
     * (RFC/GFC/BFC = cor << 4), no fundo da tela e na cor de um vértice no fim da neblina; sem a cor livre, volta a do
     * preset */
    {
        Atmosphere_ApplyWithFogColor(ATMOSPHERE_SILENT_HILL_FOG, 0, 0, ATMO_FOG_COLOR_SET | 0xFF8000u);
        int32_t fr = gte_read_ctrl(21), fg = gte_read_ctrl(22), fb = gte_read_ctrl(23);
        uint8_t cr, cg, cb;
        Atmosphere_GetClearColor(&cr, &cg, &cb);
        CVECTOR longe;
        int32_t ir = -1;
        atmo_project_and_fog(sh->far_z, &base, &longe, &ir);
        Atmosphere_ApplyWithFogColor(ATMOSPHERE_SILENT_HILL_FOG, 0, 0, 0);
        uint8_t pr, pg, pb;
        Atmosphere_GetClearColor(&pr, &pg, &pb);
        int32_t vr = gte_read_ctrl(21);
        Atmosphere_Apply(ATMOSPHERE_CLEAR);
        bool regs = fr == 255 << 4 && fg == 128 << 4 && fb == 0;
        bool fundo = cr == 255 && cg == 128 && cb == 0;
        bool vertice = longe.r >= 251 && longe.g >= 124 && longe.g <= 132 && longe.b <= 4;
        bool volta = pr == sh->fog_r && pg == sh->fog_g && pb == sh->fog_b && vr == (int32_t)sh->fog_r << 4;
        if (regs && fundo && vertice && volta)
            printf("PS1ENGINE:FOGCOLORTEST OK cor livre 255,128,0 na GTE, no fundo e no vertice do fim (%u,%u,%u); sem ela volta %u,%u,%u\n",
                   longe.r, longe.g, longe.b, pr, pg, pb);
        else
            printf("PS1ENGINE:FOGCOLORTEST FAIL fc=%d,%d,%d fundo=%u,%u,%u vertice=%u,%u,%u volta=%u,%u,%u fc=%d\n", (int)fr, (int)fg,
                   (int)fb, cr, cg, cb, longe.r, longe.g, longe.b, pr, pg, pb, (int)vr);
    }
    /* NEBLINACOR (P21, 13/11/2026): em cada preset e numa cor livre de sala, o FarColor da GTE (RFC/GFC/BFC, os
     * registradores de controle 21-23, = cor << 4, psx-spx "GTE Registers") é a cor com que o quadro do jogo limpa a tela
     * (CorDoFundo, a mesma do laço): o fim da neblina some no fundo, sem borda. */
    {
        int certos = 0, total = 0;
        int errado = -1;
        for (int p = 0; p <= ATMOSPHERE_COUNT; p++) {
            if (p < ATMOSPHERE_COUNT) Atmosphere_Apply((AtmospherePreset)p);
            else Atmosphere_ApplyWithFogColor(ATMOSPHERE_SILENT_HILL_FOG, 0, 0, ATMO_FOG_COLOR_SET | 0x3070A0u); /* a cor livre */
            uint8_t r, g, b;
            CorDoFundo(GAME_STATE_PLAYING, &r, &g, &b);
            int32_t fr = gte_read_ctrl(21), fg = gte_read_ctrl(22), fb = gte_read_ctrl(23);
            total++;
            if (fr == (int32_t)r << 4 && fg == (int32_t)g << 4 && fb == (int32_t)b << 4) certos++;
            else if (errado < 0) errado = p;
        }
        Atmosphere_Apply(ATMOSPHERE_CLEAR);
        printf(certos == total ? "PS1ENGINE:NEBLINACOR OK %d de %d (os %d presets e uma cor livre): o FarColor da GTE = a cor de limpeza do quadro\n"
                               : "PS1ENGINE:NEBLINACOR FAIL %d de %d iguais; o primeiro diferente: %d (o ultimo e a cor livre)\n",
               certos, total, certos == total ? (int)ATMOSPHERE_COUNT : errado);
    }
}

#ifdef PS1_SELFTEST_MC
/*
 * Autoteste do memory card (DT-11), só nos builds da esteira (make EXTRA_CFLAGS=-DPS1_SELFTEST_MC):
 * grava um save conhecido no cartão da porta 1 pela BIOS, lê de volta e compara. A esteira depois
 * confere o arquivo .mcd do emulador com o validador do formato.
 */
static void Ps1_McSelfTest(void) {
    GameSavePayload out, in;
    /* contador de execuções: o conteúdo muda a cada boot, então o emulador sempre regrava o .mcd */
    uint32_t runs = (MemCard_LoadGame(MEMCARD_SLOT_0, &in) == MEMCARD_STATUS_OK) ? in.play_time_sec + 1 : 1;
    memset(&out, 0, sizeof(out));
    out.play_time_sec = runs;
    out.version = 1;
    out.current_room = 3;
    out.pos_x = 0x12345;
    out.pos_z = -0x6789;
    out.health = 77;
    out.flags = 0xA5A5u;
    int w = MemCard_SaveGame(MEMCARD_SLOT_0, &out);
    memset(&in, 0, sizeof(in));
    int r = MemCard_LoadGame(MEMCARD_SLOT_0, &in);
    if (w == MEMCARD_STATUS_OK && r == MEMCARD_STATUS_OK && in.current_room == 3 && in.pos_x == 0x12345
        && in.pos_z == -0x6789 && in.health == 77 && in.flags == 0xA5A5u && in.play_time_sec == runs) {
        printf("PS1ENGINE:MCTEST OK file=%s run=%d\n", g_SaveMcFileName, (int)runs);
    } else {
        int passo, valor;
        MemCard_LastFailure(&passo, &valor);
        printf("PS1ENGINE:MCTEST FAIL save=%d load=%d passo=%d bios=%d\n", w, r, passo, valor);
    }

    /* OPTSAVETEST, INVSAVETEST e SAVEVERTEST nas mesmas 2 gravações e 1 carga (P32, 12/11/2026: com as 2 cópias, cada
     * save e cada carga leem o cartão mais vezes; a rodada do gate chegava a 324 de 360 s). As opções do teste e o
     * inventário vão juntos nas 2 gravações, e a carga confere as opções (bloco "OPTS"), o inventário ("INVT") e a
     * versão ("VERS"); cada teste escreve o seu OK ou FAIL. Os saves que só devolviam o cartão ao estado de antes saíram:
     * o teste seguinte grava por cima, e o último (o do MCABTEST) deixa o save do MCTEST. */
    Options keep = g_Options, want_o, got_o;
    memset(&want_o, 0, sizeof(want_o));
    want_o.brightness = -3; want_o.music = 4; want_o.sfx = 7; want_o.mono = 1;
    want_o.difficulty = 2; want_o.text_speed = 0; want_o.auto_aim = 1;
    g_Options = want_o;
    /* INVSAVETEST (item 48c): cada save leva as quantidades de agora (a 2ª gravação com mais munição substitui a 1ª) */
    Inventory_Clear();
    Inventory_Add(1u, 30u);   /* munição */
    Inventory_Add(3u, 1u);    /* a chave */
    Inventory_Add(32u, 9999u);
    int w3 = MemCard_SaveGame(MEMCARD_SLOT_0, &out);
    Inventory_Add(1u, 12u);   /* pegou mais munição e salvou de novo */
    Inventory_Add(7u, 2u);
    int w4 = MemCard_SaveGame(MEMCARD_SLOT_0, &out);
    g_Options = keep;
    Inventory_Clear();
    memset(&got_o, 0, sizeof(got_o));
    int r3 = MemCard_LoadGame(MEMCARD_SLOT_0, &in);

    /* OPTSAVETEST: as opções vão para o cartão com o save e voltam iguais (bloco "OPTS" depois do payload) */
    {
        bool lo = r3 == MEMCARD_STATUS_OK && MemCard_LoadOptions(&got_o);
        bool same = lo && memcmp(&got_o, &want_o, sizeof(Options)) == 0 && in.current_room == 3;
        if (w4 == MEMCARD_STATUS_OK && same) {
            printf("PS1ENGINE:OPTSAVETEST OK opcoes gravadas e lidas iguais (brilho %d musica %u mono %u dificuldade %u)\n",
                   (int)got_o.brightness, (unsigned)got_o.music, (unsigned)got_o.mono, (unsigned)got_o.difficulty);
        } else {
            printf("PS1ENGINE:OPTSAVETEST FAIL save=%d load=%d opcoes=%d iguais=%d\n", w4, r3, (int)lo, (int)same);
        }
    }

    /* INVSAVETEST (item 48c): o inventário com as quantidades vai para o cartão no bloco "INVT" (depois do "OPTS") e
     * volta igual */
    {
        bool li = r3 == MEMCARD_STATUS_OK && MemCard_LoadInventory();
        bool igual = li && Inventory_Count(1u) == 42u && Inventory_Count(3u) == 1u && Inventory_Count(7u) == 2u && Inventory_Count(32u) == 9999u
                     && Inventory_Count(2u) == 0u && in.current_room == 3;
        bool limites = !Inventory_Add(0u, 1u) && !Inventory_Add(33u, 1u) && Inventory_Remove(1u, 50u) == 42u && Inventory_Count(1u) == 0u;
        Inventory_Clear();
        if (w3 == MEMCARD_STATUS_OK && w4 == MEMCARD_STATUS_OK && igual && limites) {
            printf("PS1ENGINE:INVSAVETEST OK quantidades gravadas e lidas iguais (municao 42, chave 1, item 7 = 2, item 32 = 9999) no bloco INVT de %u bytes\n",
                   (unsigned)MEMCARD_INVENTORY_BYTES);
        } else {
            printf("PS1ENGINE:INVSAVETEST FAIL save=%d/%d load=%d inventario=%d iguais=%d limites=%d\n", w3, w4, r3, (int)li, (int)igual, (int)limites);
        }
    }

    /* SAVEVERTEST (H4): o bloco "VERS" volta com a assinatura e a versão do jogo; numa sala com limites, uma posição fora
     * dela (como a de um save de outra versão) é trocada por um lugar bom, e uma boa fica onde está */
    {
        int w5 = w4, r5 = r3; /* a mesma gravação e a mesma carga de cima */
        uint32_t c = 0;
        char v[MEMCARD_VERSAO_LEN];
        bool lv = r5 == MEMCARD_STATUS_OK && MemCard_LoadVersao(&c, v);
        bool igual = lv && c == MemCard_Assinatura() && strncmp(v, JOGO_VERSAO, MEMCARD_VERSAO_LEN - 1) == 0;
        const RoomDefinition *room = NULL;
        for (uint32_t i = 0; i < g_WorldRoomCount && !room; i++)
            if (g_WorldRooms[i].aabbs && g_WorldRooms[i].aabb_count) room = &g_WorldRooms[i];
        int corrigiu = 1, ficou = 1, dentro = 1;
        if (room) {
            const RoomAABB *a = &room->aabbs[0];
            int32_t x = a->max.vx + 4096, y = 0, z = a->max.vz + 4096; /* 1 m fora da sala */
            corrigiu = MemCard_PosicaoSegura(room, &x, &y, &z);
            dentro = x >= a->min.vx && x <= a->max.vx && z >= a->min.vz && z <= a->max.vz && !Collision_Penetra(room, x, z, y, 256);
            int32_t x2 = x, y2 = y, z2 = z;
            ficou = !MemCard_PosicaoSegura(room, &x2, &y2, &z2) && x2 == x && z2 == z;
        }
        if (w5 == MEMCARD_STATUS_OK && igual && corrigiu && dentro && ficou) {
            printf("PS1ENGINE:SAVEVERTEST OK bloco VERS (conteudo %08x, versao %s); fora da sala %u -> lugar bom, e o lugar bom fica\n",
                   (unsigned)c, v, room ? (unsigned)room->id : 0u);
        } else {
            printf("PS1ENGINE:SAVEVERTEST FAIL save=%d bloco=%d igual=%d corrigiu=%d dentro=%d ficou=%d\n", w5, (int)lv, (int)igual,
                   corrigiu, dentro, ficou);
        }
    }

    /* FLAGSAVETEST (30/10): as 255 flags dos scripts: a 1, a 33, a 200 e a 255 vão para o cartão (a 1 no payload, as
     * outras no bloco "FLG2") e voltam; a 256 não existe; um save sem o bloco desliga as de cima */
    {
        uint32_t antes[SCRIPT_FLAG_WORDS], w[SCRIPT_FLAG_WORDS] = { 0 };
        Script_FlagWords(antes);
        w[0] = 1u;
        w[1] = 1u;                 /* a 33 */
        w[6] = 1u << (199u & 31u); /* a 200 */
        w[7] = 1u << 30;           /* a 255 */
        Script_SetFlagWords(w);
        out.script_flags = Script_Flags();
        int w6 = MemCard_SaveGame(MEMCARD_SLOT_0, &out);
        uint32_t zero[SCRIPT_FLAG_WORDS] = { 0 };
        Script_SetFlagWords(zero);
        int r6 = MemCard_LoadGame(MEMCARD_SLOT_0, &in);
        Script_SetFlags(in.script_flags);
        bool bloco = MemCard_LoadScriptFlags();
        bool voltou = Script_Flag(1) && Script_Flag(33) && Script_Flag(200) && Script_Flag(255) && !Script_Flag(34) && !Script_Flag(199) &&
                      !Script_Flag(256);
        Script_SetFlagWords(zero);
        out.script_flags = 0; /* o save sem as flags de teste vai no fim do MCABTEST, logo abaixo (P32) */
        Script_SetFlagWords(antes);
        if (w6 == MEMCARD_STATUS_OK && r6 == MEMCARD_STATUS_OK && bloco && voltou) {
            printf("PS1ENGINE:FLAGSAVETEST OK as flags 1, 33, 200 e 255 gravadas e lidas (bloco FLG2); a 256 nao existe\n");
        } else {
            printf("PS1ENGINE:FLAGSAVETEST FAIL save=%d load=%d bloco=%d voltou=%d\n", w6, r6, (int)bloco, (int)voltou);
        }
        /* JOGOSAVETEST (CP5b, 04/12): o bloco "JOGO" do save acima volta com o tamanho que o jogo_salvar deu (o jogo de
         * teste confere os bytes no jogo_carregar; sem código do jogo, 0 bytes) */
        int lido = MemCard_LoadJogo();
        if (w6 == MEMCARD_STATUS_OK && r6 == MEMCARD_STATUS_OK && lido >= 0 && (uint32_t)lido == MemCard_JogoGravado()) {
            printf("PS1ENGINE:JOGOSAVETEST OK bloco JOGO com %d bytes do jogo_salvar, de volta ao jogo_carregar\n", lido);
        } else {
            printf("PS1ENGINE:JOGOSAVETEST FAIL lido=%d gravado=%u\n", lido, (unsigned)MemCard_JogoGravado());
        }
        /* SALVARTEST (EF58, 04/12): o autosave (o "salvar" do roteiro passa pelo mesmo SalvarJogoAgora do atalho) grava a
         * sala e a posição, e o cartão devolve as duas */
        const RoomDefinition *sala = SceneManager_GetActiveRoom();
        int ws = SalvarJogoAgora(TO_FIX16(2), 0, TO_FIX16(-3), NULL);
        memset(&in, 0, sizeof(in));
        int rs = MemCard_LoadGame(MEMCARD_SLOT_0, &in);
        bool igual = in.current_room == (uint32_t)(sala ? sala->id : 0) && in.pos_x == TO_FIX16(2) && in.pos_z == TO_FIX16(-3);
        printf("PS1ENGINE:SALVARTEST %s save=%d load=%d sala=%u igual=%d\n", ws == MEMCARD_STATUS_OK && rs == MEMCARD_STATUS_OK && igual ? "OK" : "FAIL",
               ws, rs, (unsigned)in.current_room, (int)igual);
    }

    /* MCABTEST (P32, 12/11/2026): o save à prova de desligamento. Duas gravações seguidas vão para as duas cópias; a mais
     * nova é estragada como uma gravação interrompida no meio; a carga volta a anterior e avisa o jogador; a gravação
     * seguinte vai para a cópia estragada e a carga fica com ela, sem aviso. */
    {
        GameSavePayload ab = out;
        ab.health = 11;
        int a1 = MemCard_SaveGame(MEMCARD_SLOT_0, &ab);
        ab.health = 22;
        int a2 = MemCard_SaveGame(MEMCARD_SLOT_0, &ab);
        GameSavePayload lido;
        int l2 = MemCard_LoadGame(MEMCARD_SLOT_0, &lido);
        bool nova = l2 == MEMCARD_STATUS_OK && lido.health == 22 && !MemCard_CopiaRecuperada();
        /* estraga a cópia que tem o 22 (a que a carga usou; a A ou a B, conforme o que o cartão já tinha de outras rodadas) */
        int e = MemCard_EstragarCopia(MEMCARD_SLOT_0, MemCard_CopiaCarregada());
        int l3 = MemCard_LoadGame(MEMCARD_SLOT_0, &lido);
        bool voltou = l3 == MEMCARD_STATUS_OK && lido.health == 11 && MemCard_CopiaRecuperada();
        ab.health = 33;
        int a4 = MemCard_SaveGame(MEMCARD_SLOT_0, &ab);
        int l4 = MemCard_LoadGame(MEMCARD_SLOT_0, &lido);
        bool refeito = l4 == MEMCARD_STATUS_OK && lido.health == 33 && !MemCard_CopiaRecuperada();
        MemCard_SaveGame(MEMCARD_SLOT_0, &out); /* o cartão fica com o save do MCTEST */
        if (a1 == MEMCARD_STATUS_OK && a2 == MEMCARD_STATUS_OK && e == MEMCARD_STATUS_OK && nova && voltou && a4 == MEMCARD_STATUS_OK &&
            refeito) {
            printf("PS1ENGINE:MCABTEST OK a copia interrompida volta a anterior com o aviso; a gravacao seguinte refaz a copia\n");
        } else {
            printf("PS1ENGINE:MCABTEST FAIL salvar=%d,%d,%d estragar=%d nova=%d voltou=%d refeito=%d\n", a1, a2, a4, e, (int)nova,
                   (int)voltou, (int)refeito);
        }
    }

    /* DT-57: firstfile/nextfile/erase da BIOS (B(42h)/B(43h)/B(45h)). Lista o cartão procurando o save,
     * cria um arquivo temporário de 1 bloco, apaga e confere que sumiu da listagem. */
    static struct DIRENTRY de;
    int files = 0, found = 0;
    MemCard_BiosBegin(); /* DT-423: o kernel no controle durante as chamadas de cartão */
    for (struct DIRENTRY *e = firstfile("bu00:*", &de); e; e = nextfile(&de)) {
        files++;
        if (strcmp(de.name, g_SaveMcFileName) == 0) found = 1;
    }
    int fd = open("bu00:PS1ENGTMP", 0x0200 | (1 << 16)); /* FCREAT, 1 bloco */
    if (fd >= 0) close(fd);
    int created = firstfile("bu00:PS1ENGTMP", &de) != NULL;
    int erased = erase("bu00:PS1ENGTMP");
    int gone = firstfile("bu00:PS1ENGTMP", &de) == NULL;
    MemCard_BiosEnd();
    if (found && created && erased == 1 && gone) {
        printf("PS1ENGINE:MCDIR OK arquivos=%d save_listado=1 erase=1\n", files);
    } else {
        printf("PS1ENGINE:MCDIR FAIL arquivos=%d save=%d criou=%d erase=%d sumiu=%d\n", files, found, created,
               erased, gone);
    }
}
#endif /* #ifdef PS1_SELFTEST_MC */

#ifdef PS1_SELFTEST_MC
/*
 * DIARIOTEST (25/10): o diário de testes no cartão. Anota um quadro acima do orçamento, o jogador fora da sala, uma morte
 * e uma linha com FAIL, grava, relê do cartão e confere o mesmo conteúdo e o checksum; o gate lê o .mcd com o leitor do PC
 * (tools/diario_cartao.py) e confere os mesmos eventos.
 */
static void Ps1_DiarioSelfTest(void) {
    static const int16_t mn[3] = { -1024, -2048, -1024 }, mx[3] = { 1024, 0, 1024 };
    Diario_Limpar();
    Diario_Evento(DIARIO_EV_SESSAO, 0, 1, 0);
    Diario_Quadro(1, 600, 526, 3, 0, 0, 0, mn, mx, false, 9000);
    for (int i = 0; i < 60; i++) Diario_Quadro(2u + (uint32_t)i, 200, 526, 3, 0, 0, 0, mn, mx, false, 9000);
    Diario_Quadro(70, 200, 526, 3, 5000, 0, 0, mn, mx, true, 9000);
    Diario_Texto("PS1ENGINE:XTEST FAIL o teste do diario\n");
    Diario_Texto("PS1ENGINE:XTEST OK isto nao entra\n");
    Diario_Texto("PS1ENGINE:ROBO sala=1 falhas=0 (nem isto)\n");
    int gr = Diario_Gravar();
    _Static_assert(sizeof(DiarioDados) <= sizeof(s_teste_area), "o diario cabe na area dos autotestes");
    DiarioDados *volta = (DiarioDados *)s_teste_area;
    bool leu = Diario_Ler(volta);
    const DiarioDados *d = Diario_Dados();
    bool igual = leu && memcmp(volta, d, sizeof(*volta)) == 0;
    /* E2: 62 quadros na sala 3 com os pés em (0, 0) e um em x = 5000: o mapa de calor tem 2 marcas (o quadro 30 e o 60,
     * DIARIO_CALOR_PASSO) na casa do meio (4, 4) da caixa de -1024 a 1024; a morte guarda x = 5000 */
    uint32_t meio = (DIARIO_CALOR / 2) * DIARIO_CALOR + DIARIO_CALOR / 2;
    bool conta = d->eventos_total == 5u && d->linhas_total == 1u && d->pior_linhas == 600u && d->salas[3].acima == 1u &&
                 d->eventos[1].tipo == DIARIO_EV_QUADRO_LENTO && d->eventos[2].tipo == DIARIO_EV_FORA_DA_SALA &&
                 d->eventos[3].tipo == DIARIO_EV_MORTE && d->eventos[4].tipo == DIARIO_EV_TEXTO &&
                 d->calor[3][meio] == 2u && d->eventos[3].a == 5000;
    if (gr == 0 && igual && conta) {
        printf("PS1ENGINE:DIARIOTEST OK %s: 5 eventos, 1 linha, gravado e relido igual\n", Diario_Nome());
    } else {
        printf("PS1ENGINE:DIARIOTEST FAIL gravou=%d leu=%d igual=%d conta=%d eventos=%u linhas=%u\n", gr, (int)leu, (int)igual,
               (int)conta, (unsigned)d->eventos_total, (unsigned)d->linhas_total);
    }
}
#endif /* #ifdef PS1_SELFTEST_MC */

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * VMTEST: a VM de scripts e a fila de eventos, com os "quando sinal 99/98" do eventos.ps1s do exemplo. Posta o sinal
 * 99 e roda a VM quadro a quadro: a flag 30 liga na hora, a 31 só depois do "esperar 3" (e só porque o "se_flag 30"
 * é verdade), e o "emitir 98" encadeia outro "quando" que liga a 29; a 28 (do "senao") nunca liga. Depois as flags
 * de teste são apagadas.
 */
static void Ps1_ScriptSelfTest(void) {
    if (g_ScriptHandlerCount == 0) {
        printf("PS1ENGINE:VMTEST SKIP o projeto nao tem eventos.ps1s\n");
        return;
    }
    uint32_t keep = Script_Flags();
    Script_SetFlags(keep & 0x0FFFFFFFu);
    Script_Post(SCRIPT_EV_SINAL, 99);
    Script_Update(1);
    bool f30_now = Script_Flag(30), f31_early = Script_Flag(31);
    uint32_t frames = 1;
    while (frames < 20u && !(Script_Flag(29) && Script_Running() == 0)) {
        Script_Update(1);
        frames++;
    }
    bool ok = f30_now && !f31_early && Script_Flag(31) && Script_Flag(29) && !Script_Flag(28) && frames >= 3u;
    printf(ok ? "PS1ENGINE:VMTEST OK sinal 99 -> flag 30 na hora, 31 depois de esperar, sinal 98 encadeado (flag 29) em %u quadros\n"
              : "PS1ENGINE:VMTEST FAIL f30=%d f31_cedo=%d f31=%d f29=%d f28=%d quadros=%u\n",
           (unsigned)frames, (int)f30_now, (int)f31_early, (int)Script_Flag(31), (int)Script_Flag(29), (int)Script_Flag(28), (unsigned)frames);
    Script_SetFlags(keep & 0x0FFFFFFFu);
}

/*
 * NAVTEST: a grade da sala (pilares e paredes bloqueados pela mesma conta da colisão) e o caminho até o jogador. Um
 * "inimigo" começa atrás do pilar esquerdo do hall (o jogador na frente do pilar: a linha reta passa por dentro dele) e
 * segue Nav_Direction em passos de 0,25 m: chega à célula do jogador, nunca pisa numa célula bloqueada, e o número de
 * passos fica perto do tamanho do caminho da busca (sem andar em círculos).
 */
static void Ps1_NavSelfTest(const RoomDefinition *room) {
    if (Nav_Width() == 0 || Nav_BlockedCount() == 0) {
        printf("PS1ENGINE:NAVTEST SKIP a sala nao tem grade com obstaculos\n");
        printf("PS1ENGINE:NAVTOTEST SKIP sem o NAVTEST\n");
        return;
    }
    /* o pilar mais perto do meio da sala: o jogador na frente dele, o inimigo atrás (dos dois lados em Z). 30/10: pelo
     * meio de verdade (antes, o de menor Z: um objeto na borda de um mapa aberto deixava a chegada fora da sala) e só um
     * pilar com as duas pontas, a 1,5 m de cada lado, ligadas pela grade (a chegada alcançável e a partida com caminho) */
    const RoomCollider *pil = NULL;
    uint32_t pil_d = 0xFFFFFFFFu;
    for (uint32_t i = 0; i < room->collider_count; i++) {
        const RoomCollider *c = &room->colliders[i];
        int32_t w = c->x1 - c->x0, d = c->z1 - c->z0;
        if (!(w > 256 && w < 2048 && d > 256 && d < 2048)) continue;
        int32_t cx = (c->x0 + c->x1) / 2, cz = (c->z0 + c->z1) / 2;
        uint32_t dist = (uint32_t)(cx < 0 ? -cx : cx) + (uint32_t)(cz < 0 ? -cz : cz);
        if (dist >= pil_d) continue;
        Nav_SetGoal(cx, 0, c->z0 - 1536);
        if (Nav_DistanceAt(cx, 0, c->z0 - 1536) != 0 || Nav_DistanceAt(cx, 0, c->z1 + 1536) == NAV_FAR) continue;
        pil = c;
        pil_d = dist;
    }
    if (!pil) {
        printf("PS1ENGINE:NAVTEST SKIP sem pilar na sala\n");
        printf("PS1ENGINE:NAVTOTEST SKIP sem o NAVTEST\n");
        return;
    }
    int32_t mx = (pil->x0 + pil->x1) / 2;
    int32_t gx = mx, gz = pil->z0 - 1536, sx = mx, sz = pil->z1 + 1536;
    Nav_SetGoal(gx, 0, gz);
    uint16_t start_dist = Nav_DistanceAt(sx, 0, sz);
    int32_t x = sx, z = sz;
    uint32_t steps = 0;
    bool stepped_blocked = false;
    while (Nav_DistanceAt(x, 0, z) > 0 && steps < 400u) {
        int32_t dx, dz;
        if (!Nav_Direction(x, 0, z, &dx, &dz)) break;
        x += dx / 16; /* 0,25 m */
        z += dz / 16;
        if (Nav_DistanceAt(x, 0, z) == NAV_FAR) stepped_blocked = true;
        steps++;
    }
    bool reached = Nav_DistanceAt(x, 0, z) == 0;
    bool straight_blocked = false; /* a linha reta passa pelo pilar? (prova que o caminho precisou contornar) */
    for (int k = 0; k <= 32; k++) {
        int32_t lx = sx + (gx - sx) * k / 32, lz = sz + (gz - sz) * k / 32;
        if (Nav_DistanceAt(lx, 0, lz) == NAV_FAR) straight_blocked = true;
    }
    bool ok = reached && !stepped_blocked && straight_blocked && start_dist != NAV_FAR && steps <= (uint32_t)start_dist * 4u + 8u;
    /* item 7: o caminho até um alvo qualquer (de volta para trás do pilar), com o campo do jogador intacto; parte de onde
     * o primeiro andar chegou (uma célula livre: o alvo do jogador pode cair numa célula bloqueada, colado na parede) */
    uint16_t to_start = Nav_DistanceTo(x, 0, z, sx, 0, sz);
    int32_t ax = x, az = z;
    uint32_t to_steps = 0;
    while (Nav_DistanceTo(ax, 0, az, sx, 0, sz) > 0 && to_steps < 400u) {
        int32_t dx, dz;
        if (!Nav_DirectionTo(ax, 0, az, sx, 0, sz, &dx, &dz)) break;
        ax += dx / 16;
        az += dz / 16;
        if (Nav_DistanceTo(ax, 0, az, sx, 0, sz) == NAV_FAR) stepped_blocked = true;
        to_steps++;
    }
    bool to_ok = Nav_DistanceTo(ax, 0, az, sx, 0, sz) == 0 && to_start != NAV_FAR && to_steps <= (uint32_t)to_start * 4u + 8u &&
                 Nav_DistanceAt(sx, 0, sz) == start_dist && !stepped_blocked;
    printf(to_ok ? "PS1ENGINE:NAVTOTEST OK voltou ao alvo em %u passos (caminho de %u celulas), campo do jogador intacto\n"
                 : "PS1ENGINE:NAVTOTEST FAIL passos=%u caminho=%u\n", (unsigned)to_steps, (unsigned)to_start);
    printf(ok ? "PS1ENGINE:NAVTEST OK grade %dx%d (%u bloqueadas), contornou o pilar em %u passos (caminho de %u celulas)\n"
              : "PS1ENGINE:NAVTEST FAIL grade %dx%d (%u bloqueadas) passos=%u caminho=%u chegou=%d pisou_bloqueada=%d reta_bloqueada=%d\n",
           Nav_Width(), Nav_Height(), (unsigned)Nav_BlockedCount(), (unsigned)steps, (unsigned)start_dist, (int)reached,
           (int)stepped_blocked, (int)straight_blocked);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_JumpAnimSelfTest(void) {
    if (!s_has_player_char) {
        printf("PS1ENGINE:JUMPANIMTEST SKIP o jogo nao tem personagem do jogador\n");
        return;
    }
    if (s_player_clips[CLIP_PULAR] < 0) {
        printf("PS1ENGINE:JUMPANIMTEST SKIP o personagem do jogador nao tem o clipe pular (Studio: Animacoes do modelo; ou ps1cli animacoes)\n");
        return;
    }
    CharInstance keep = s_player_char;
    int keep_force = s_force_clip;
    bool keep_air = s_in_air;
    s_force_clip = -1;
    s_in_air = s_jump_start = true;
    PlayerCharacter_Update(1);
    bool plays = s_player_clips[CLIP_PULAR] >= 0 && s_player_char.clip == s_player_clips[CLIP_PULAR] && s_player_char.frame <= 2;
    s_in_air = false;
    PlayerCharacter_Update(1);
    bool back = s_player_char.clip != s_player_clips[CLIP_PULAR];
    s_player_char = keep;
    s_force_clip = keep_force;
    s_in_air = keep_air;
    uint32_t walkers = 0, walkers_ok = 0, flyers = 0, flyers_ok = 0;
    for (uint32_t i = 0; i < Combat_EnemyCount(); i++) {
        const Enemy *e = Combat_GetEnemy(i);
        if (!e || !e->model) continue;
        if (e->model->profile.movement == CHAR_MOVE_VOO) {
            flyers++;
            flyers_ok += e->clip_jump < 0;
        } else {
            walkers++;
            walkers_ok += e->clip_jump >= 0;
        }
    }
    bool ok = plays && back && walkers_ok == walkers;
    if (ok) {
        printf("PS1ENGINE:JUMPANIMTEST OK o jogador toca 'pular' no ar e volta no chao; inimigos que andam %u/%u com 'pular', que voam %u/%u sem\n",
               (unsigned)walkers_ok, (unsigned)walkers, (unsigned)flyers_ok, (unsigned)flyers);
    } else {
        printf("PS1ENGINE:JUMPANIMTEST FAIL clipe_pular=%d toca=%d volta=%d andam=%u/%u voam=%u/%u\n", (int)s_player_clips[CLIP_PULAR], (int)plays,
               (int)back, (unsigned)walkers_ok, (unsigned)walkers, (unsigned)flyers_ok, (unsigned)flyers);
    }
}

/*
 * DORMETEST (item 41d): o inimigo fora da camera, parado e longe dorme (pensa a cada COMBAT_AI_SLEEP quadros); na tela
 * ou perseguindo, segue o ritmo pela distancia. Conta as atualizacoes de verdade em 16 quadros com o jogador a 40 m (P28:
 * com o limite de distancia desligado neste teste; o LONGETEST mede o limite).
 */
static void Ps1_SleepSelfTest(const RoomDefinition *room) {
    CombatEvent ev;
    bool pure = Combat_AiPeriodFor(0, 20 * 1024, 0, ENEMY_IDLE) == COMBAT_AI_SLEEP && Combat_AiPeriodFor(0, 20 * 1024, 1, ENEMY_IDLE) == 4u &&
                Combat_AiPeriodFor(0, 20 * 1024, 0, ENEMY_CHASE) == 4u && Combat_AiPeriodFor(0, 20 * 1024, 0, ENEMY_ATTACK) == 4u &&
                Combat_AiPeriodFor(0, 20 * 1024, 0, ENEMY_HIT) == 4u && Combat_AiPeriodFor(2048, 0, 0, ENEMY_IDLE) == 1u;
    if (Combat_EnemyCount() == 0) {
        printf("PS1ENGINE:DORMETEST SKIP a sala nao tem inimigos\n");
        return;
    }
    const Enemy *e0 = Combat_GetEnemy(0);
    int32_t ox = e0->x, oy = e0->y, oz = e0->z;
    static const int8_t cand[][2] = { { 0, 0 }, { 30, 0 }, { -30, 0 }, { 0, 30 }, { 0, -30 }, { 60, 60 }, { -60, -60 },
                                      { 60, -60 }, { -60, 60 }, { 8, 0 }, { -8, 0 }, { 0, 8 }, { 0, -8 } };
    int off = -1, on = -1;
    for (int k = 0; k < (int)(sizeof(cand) / sizeof(cand[0])); k++) {
        Combat_DebugPlaceEnemy(0, ox + cand[k][0] * 1024, oy, oz + cand[k][1] * 1024);
        Combat_RefreshOnScreen();
        if (Combat_EnemyOnScreen(0)) {
            if (on < 0) on = k;
        } else if (off < 0) {
            off = k;
        }
    }
    uint32_t n_off = 0, n_on = 0, slept = 0;
    Combat_DebugSetFarLimit(0); /* P28: o limite de distância fica para o LONGETEST */
    if (off >= 0) {
        int32_t x = ox + cand[off][0] * 1024, z = oz + cand[off][1] * 1024;
        Combat_DebugPlaceEnemy(0, x, oy, z);
        Combat_RefreshOnScreen();
        uint32_t a0 = Combat_AiUpdates(0);
        for (int f = 0; f < 16; f++) {
            Combat_Update(room, x + 40 * 1024, oy, z, 0, 4096, false, 1, 60);
            if (Combat_SleepingEnemies() > slept) slept = Combat_SleepingEnemies();
        }
        n_off = Combat_AiUpdates(0) - a0;
    }
    if (on >= 0) {
        int32_t x = ox + cand[on][0] * 1024, z = oz + cand[on][1] * 1024;
        Combat_DebugPlaceEnemy(0, x, oy, z);
        Combat_RefreshOnScreen();
        uint32_t b0 = Combat_AiUpdates(0);
        for (int f = 0; f < 16; f++) Combat_Update(room, x + 40 * 1024, oy, z, 0, 4096, false, 1, 60);
        n_on = Combat_AiUpdates(0) - b0;
    }
    Combat_DebugSetFarLimit(1);
    while (Combat_PopEvent(&ev)) {}
    Combat_EnterRoom(room); /* os inimigos de volta ao lugar */
    bool ok = pure && off >= 0 && on >= 0 && n_off == 16u / COMBAT_AI_SLEEP && n_on == 4u && slept >= 1u;
    if (ok) {
        printf("PS1ENGINE:DORMETEST OK fora da camera %u de 16 quadros (dormindo %u), na tela %u de 16, perseguindo nao dorme\n",
               (unsigned)n_off, (unsigned)slept, (unsigned)n_on);
    } else {
        printf("PS1ENGINE:DORMETEST FAIL fora=%u (2) na_tela=%u (4) dormindo=%u lugar_fora=%d lugar_na_tela=%d regras=%d\n",
               (unsigned)n_off, (unsigned)n_on, (unsigned)slept, off, on, (int)pure);
    }
}

/*
 * LONGETEST (P28): além de COMBAT_LONGE (24 m) o inimigo fica parado: nenhuma atualização em 16 quadros e contado como
 * longe; a 23 m (na folga de 2 m) segue parado; a 20 m volta ao ritmo da distância (a cada 4); e a conta pura com a folga.
 */
static void Ps1_FarSelfTest(const RoomDefinition *room) {
    CombatEvent ev;
    bool pure = Combat_Longe(0, 24 * 1024 + 1, 0) && !Combat_Longe(0, 24 * 1024, 0) && Combat_Longe(-23 * 1024, 0, 1) &&
                !Combat_Longe(-23 * 1024, 0, 0) && !Combat_Longe(0, 21 * 1024, 1);
    if (Combat_EnemyCount() == 0) {
        printf("PS1ENGINE:LONGETEST SKIP a sala nao tem inimigos (a conta pura: %s)\n", pure ? "certa" : "ERRADA");
        return;
    }
    int32_t ex, ez;
    Combat_EnemyPos(0, &ex, &ez);
    Combat_DebugSetOnScreen(0, 1);
    uint32_t a0 = Combat_AiUpdates(0), far = 0;
    for (int f = 0; f < 16; f++) {
        Combat_Update(room, ex + 30 * 1024, 0, ez, 0, 4096, false, 1, 60);
        if (Combat_FarEnemies() > far) far = Combat_FarEnemies();
    }
    uint32_t longe = Combat_AiUpdates(0) - a0, b0 = Combat_AiUpdates(0);
    for (int f = 0; f < 16; f++) Combat_Update(room, ex + 23 * 1024, 0, ez, 0, 4096, false, 1, 60);
    uint32_t folga = Combat_AiUpdates(0) - b0, c0 = Combat_AiUpdates(0);
    for (int f = 0; f < 16; f++) Combat_Update(room, ex + 20 * 1024, 0, ez, 0, 4096, false, 1, 60);
    uint32_t volta = Combat_AiUpdates(0) - c0;
    while (Combat_PopEvent(&ev)) {}
    Combat_EnterRoom(room); /* os inimigos de volta ao lugar */
    bool ok = pure && longe == 0u && far >= 1u && folga == 0u && volta == 4u;
    printf(ok ? "PS1ENGINE:LONGETEST OK a 30 m %u atualizacoes em 16 quadros (longe %u), a 23 m %u (na folga), a 20 m %u de 16\n"
              : "PS1ENGINE:LONGETEST FAIL a 30 m %u (0) longe %u (1+), a 23 m %u (0), a 20 m %u (4), conta pura %d\n",
           (unsigned)longe, (unsigned)far, (unsigned)folga, (unsigned)volta, (int)pure);
}

static void Ps1_AiPhysSelfTest(const RoomDefinition *room) {
    CombatEvent ev;
    bool period_ok = Combat_AiPeriod(0, 0) == 1u && Combat_AiPeriod(9 * 1024, 0) == 2u && Combat_AiPeriod(0, -20 * 1024) == 4u;
    if (Combat_EnemyCount() == 0) {
        printf("PS1ENGINE:AITEST SKIP a sala nao tem inimigos\n");
    } else {
        int32_t ex, ez;
        Combat_EnemyPos(0, &ex, &ez);
        Combat_DebugSetOnScreen(0, 1); /* na tela: o AITEST mede o ritmo pela distancia (o dormir e o DORMETEST) */
        uint32_t a0 = Combat_AiUpdates(0);
        /* (P28: o limite de distância desligado neste teste: ele mede o ritmo pela distância; o LONGETEST mede o limite) */
        Combat_DebugSetFarLimit(0);
        for (int f = 0; f < 8; f++) Combat_Update(room, ex + 40 * 1024, 0, ez, 0, 4096, false, 1, 60);
        uint32_t far = Combat_AiUpdates(0) - a0;
        uint32_t b0 = Combat_AiUpdates(0);
        for (int f = 0; f < 8; f++) Combat_Update(room, ex + 12 * 1024, 0, ez, 0, 4096, false, 1, 60);
        uint32_t mid = Combat_AiUpdates(0) - b0;
        uint32_t c0 = Combat_AiUpdates(0);
        Combat_Update(room, ex + 40 * 1024, 0, ez, 0, 4096, false, 60, 60); /* salto de 1 s: todos atualizam */
        uint32_t jump = Combat_AiUpdates(0) - c0;
        Combat_DebugSetFarLimit(1);
        while (Combat_PopEvent(&ev)) {}
        Combat_EnterRoom(room); /* os inimigos de volta ao lugar */
        bool ok = period_ok && far == 2u && mid == 4u && jump == 1u;
        printf(ok ? "PS1ENGINE:AITEST OK a 40 m %u de 8 quadros, a 12 m %u de 8, salto de 1 s %u\n"
                  : "PS1ENGINE:AITEST FAIL a 40 m %u (2), a 12 m %u (4), salto %u (1), periodos %d\n",
               (unsigned)far, (unsigned)mid, (unsigned)jump, (int)period_ok);
    }
    GameInput keep = s_input;
    memset(&s_input, 0, sizeof(s_input));
    s_input.connected = 1;
    s_input.move = 1;
    s_input.run = 1;
    s_input.forward = 4096;
    s_input.turn = 4096;
    fix16_t fx[3], fz[3];
    int16_t fr[3];
    static const uint32_t step[3] = { 1, 2, 4 };
    for (int k = 0; k < 3; k++) {
        fix16_t x = 0, z = 0;
        SVECTOR rot = { 0, 0, 0, 0 };
        for (uint32_t t = 0; t < 60u; t += step[k]) PlayerPhysics(NULL, &x, &z, 0, &rot, step[k]);
        fx[k] = x;
        fz[k] = z;
        fr[k] = rot.vy;
    }
    s_input = keep;
    s_in_move = s_in_run = s_in_aim = s_in_fire = false;
    bool same = fx[0] == fx[1] && fx[1] == fx[2] && fz[0] == fz[1] && fz[1] == fz[2] && fr[0] == fr[1] && fr[1] == fr[2];
    bool moved = fx[0] != 0 || fz[0] != 0;
    printf(same && moved ? "PS1ENGINE:PHYSTEST OK 60/30/15 laços por segundo: mesma posicao (%d, %d) e angulo %d\n"
                         : "PS1ENGINE:PHYSTEST FAIL x %d/%d/%d z %d/%d/%d angulo %d/%d/%d\n",
           (int)fx[0], (int)fz[0], (int)fr[0], (int)fx[1], (int)fx[2], (int)fz[0], (int)fz[1], (int)fz[2], (int)fr[0], (int)fr[1], (int)fr[2]);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

/*
 * FONTTEST: o estilo de conferência (g_FontCheck, calculado pelo Studio com a mesma conta da prévia): a largura que
 * o Text_Measure dá e a cor de um pixel do meio da letra "A" de "Ação", desenhada na tela sem dithering e lida de
 * volta (fundo preto, como a prévia). Antes da abertura: a tela ainda não mostra nada.
 */
static void Ps1_FontSelfTest(void) {
    const FontCheck *c = &g_FontCheck;
    if (c->style < 0) {
        printf("PS1ENGINE:FONTTEST SKIP o jogo nao tem fontes (fonts.json)\n");
        return;
    }
    if (!Text_StyleReady(c->style)) {
        printf("PS1ENGINE:FONTTEST FAIL a fonte do estilo %d nao carregou\n", (int)c->style);
        return;
    }
    TextStyle st = g_TextStyles[c->style];
    st.shadow = 0;
    st.align = TEXT_ALIGN_LEFT;
    int width = Text_Measure(c->style, c->text);
    static uint32_t ot[1];
    static uint8_t prims[16 * sizeof(POLY_GT4)] __attribute__((aligned(4)));
    uint32_t off = 0;
    ClearOTagR(ot, 1);
    const char *lines[1] = { c->text };
    int drawn = Text_DrawStyle(ot, prims, &off, sizeof(prims), &st, lines, 1, 40, 40, 0);
    DRAWENV env;
    SetDefDrawEnv(&env, 0, 0, 320, 240);
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    env.dtd = 0; /* sem dithering: a conta tem que sair igual à da prévia */
    DrawOTagEnv(ot, &env);
    DrawSync(0);
    static uint16_t px[2] __attribute__((aligned(4)));
    RECT r = { (int16_t)(40 + c->px), (int16_t)(40 + c->py), 2, 1 };
    StoreImage(&r, (uint32_t *)px);
    DrawSync(0);
    int got[3] = { (px[0] & 31) * 255 / 31, ((px[0] >> 5) & 31) * 255 / 31, ((px[0] >> 10) & 31) * 255 / 31 }, worst = 0;
    for (int k = 0; k < 3; k++) {
        int d = got[k] - c->rgb[k];
        if (d < 0) d = -d;
        if (d > worst) worst = d;
    }
    /* o texto todo, linha a linha: pixels acesos e a soma das cores (a prévia do Studio tem que dar o mesmo) */
    static uint16_t row[320] __attribute__((aligned(4)));
    uint32_t lit = 0, sum = 0;
    for (int y = 0; y < c->box_h; y++) {
        RECT rr = { 40, (int16_t)(40 + y), (int16_t)((c->box_w + 1) & ~1), 1 };
        StoreImage(&rr, (uint32_t *)row);
        DrawSync(0);
        for (int x = 0; x < c->box_w; x++) {
            uint16_t c15 = (uint16_t)(row[x] & 0x7FFF);
            if (c15) {
                lit++;
                sum += c15;
            }
        }
    }
    /* forma exata (os mesmos pixels acesos); cor: até 1 degrau de 5 bits por canal em cada pixel (o renderizador do
     * emulador arredonda textura x cor do vértice, a prévia trunca como o PS1 em software) */
    uint32_t dsum = sum > c->sum ? sum - c->sum : c->sum - sum;
    bool ok = width == c->width && drawn == 4 && worst <= 8 && lit == c->lit && dsum <= lit * (1u + 32u + 1024u);
    printf(ok ? "PS1ENGINE:FONTTEST OK estilo %d largura %d (Studio %d), %d letras, pixel %d,%d,%d (Studio %d,%d,%d), acesos %u soma %u (Studio %u, %u)\n"
              : "PS1ENGINE:FONTTEST FAIL estilo %d largura %d (Studio %d), %d letras, pixel %d,%d,%d (Studio %d,%d,%d), acesos %u soma %u (Studio %u, %u)\n",
           (int)c->style, width, (int)c->width, drawn, got[0], got[1], got[2], c->rgb[0], c->rgb[1], c->rgb[2],
           (unsigned)lit, (unsigned)sum, (unsigned)c->lit, (unsigned)c->sum);
}

/*
 * COVERTEST: a capa da faixa de conferência (g_CoverCheck) lida do CD, conferida no cabeçalho (TIM de 16 bits,
 * 96x96), copiada para a tela e lida de volta: a cor média 8x8 do centro tem de bater com a do Studio (até 8/255).
 */
static void Ps1_CoverSelfTest(void) {
    if (g_CoverCheck.track_index < 0 || (uint32_t)g_CoverCheck.track_index >= g_MusicTrackCount) {
        printf("PS1ENGINE:COVERTEST SKIP o jogo nao tem capas (music.json)\n");
        return;
    }
    const MusicTrack *t = &g_MusicTracks[g_CoverCheck.track_index];
    uint8_t *buf = SceneManager_ArenaBuffer(ARENA_A); /* livre: a 1ª sala ainda não carregou */
    int n = Assets_ReadCdFile(t->cover, buf, SCENE_ARENA_SIZE);
    const uint32_t *h = (const uint32_t *)buf;
    const int16_t *wh = (const int16_t *)(buf + 16);
    if (n < 20 + MUSIC_COVER_SIZE * MUSIC_COVER_SIZE * 2 || h[0] != 0x10 || (h[1] & 7) != 2 || wh[0] != MUSIC_COVER_SIZE || wh[1] != MUSIC_COVER_SIZE) {
        printf("PS1ENGINE:COVERTEST FAIL %s ilegivel (%d bytes)\n", t->cover, n);
        return;
    }
    RECT r = { 8, 8, MUSIC_COVER_SIZE, MUSIC_COVER_SIZE };
    DrawSync(0);
    LoadImage(&r, (const uint32_t *)(buf + 20));
    DrawSync(0);
    static uint16_t px[64] __attribute__((aligned(4)));
    RECT c = { 8 + MUSIC_COVER_SIZE / 2 - 4, 8 + MUSIC_COVER_SIZE / 2 - 4, 8, 8 };
    StoreImage(&c, (uint32_t *)px);
    DrawSync(0);
    uint32_t sr = 0, sg = 0, sb = 0;
    for (int i = 0; i < 64; i++) {
        sr += px[i] & 31;
        sg += (px[i] >> 5) & 31;
        sb += (px[i] >> 10) & 31;
    }
    int got[3] = { (int)(sr * 255 / (31 * 64)), (int)(sg * 255 / (31 * 64)), (int)(sb * 255 / (31 * 64)) }, worst = 0;
    for (int k = 0; k < 3; k++) {
        int d = got[k] - g_CoverCheck.rgb[k];
        if (d < 0) d = -d;
        if (d > worst) worst = d;
    }
    /* e as capas de todas as faixas, como a sala de som lê (todas têm capa: a do usuário ou a gerada) */
    uint32_t want = g_MusicTrackCount < 13u ? g_MusicTrackCount : 13u, loaded = SoundTest_LoadCovers();
    printf(worst <= 8 && loaded == want ? "PS1ENGINE:COVERTEST OK %s centro %d,%d,%d (Studio %d,%d,%d), %u de %u capas\n"
                                        : "PS1ENGINE:COVERTEST FAIL %s centro %d,%d,%d (Studio %d,%d,%d), %u de %u capas\n",
           t->cover, got[0], got[1], got[2], g_CoverCheck.rgb[0], g_CoverCheck.rgb[1], g_CoverCheck.rgb[2], (unsigned)loaded, (unsigned)want);
}

#ifdef PS1_SELFTEST_DISCO
/* um arquivo está no disco do leitor (CdSearchFile: o psxcd lê de novo o sistema de arquivos depois da troca) */
static bool NoDisco(const char *cd_path) {
    CdlFILE f;
    return cd_path && CdSearchFile(&f, cd_path) != NULL;
}

/* o arquivo próprio da sala: o TMD dela ou, com o carregamento por distância, o da 1ª célula */
static const char *ArquivoDaSala(const RoomDefinition *r) {
    if (r->tmd_asset_name) return r->tmd_asset_name;
    return r->cell_count > 0 && r->cells ? r->cells[0].tmd_asset : NULL;
}

/*
 * DISCTEST: o jogo em dois discos de verdade (o gate grava os discos com o build do Studio e dá o boot por cada um no
 * DuckStation). (1) O DISCO.ID diz o disco e o conteúdo bate: no disco 1 o arquivo de uma sala do disco 2 não existe, e
 * no 2 o da sala do disco 1 não existe. (2) O pedido do outro disco para o motor (o bit do motor some do status), mostra a
 * frase na tela (pixels claros no meio, lidos da VRAM) e o jogo NÃO segue sem a tampa abrir: 300 quadros esperando, o
 * disco do leitor continua o mesmo. Depois o autoteste desiste (Discos_Cancelar liga o motor de novo). A troca em si,
 * pela tampa, o emulador do gate não faz sozinho (DT-150).
 */
static void Ps1_DiscSelfTest(void) {
    const RoomDefinition *r1 = NULL, *r2 = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (!ArquivoDaSala(r)) continue;
        if (Discos_DaSala(r->id) == 1 && !r1) r1 = r;
        if (Discos_DaSala(r->id) == 2 && !r2) r2 = r;
    }
    if (Discos_Total() < 2 || !r1 || !r2) {
        printf("PS1ENGINE:DISCTEST SKIP o jogo tem %d disco(s)\n", Discos_Total());
        return;
    }
    int d = Discos_Atual();
    bool tem1 = NoDisco(ArquivoDaSala(r1)), tem2 = NoDisco(ArquivoDaSala(r2));
    bool conteudo = (d == 0 && tem1 && tem2) || (d == 1 && tem1 && !tem2) || (d == 2 && tem2 && !tem1);
    int outro = d == 1 ? 2 : 1;
    Discos_PedirTroca(outro);
    int st = CdStatus();
    bool motor_parado = !(st & CdlStatStandby);
    uint32_t esperando = 0, bright = 0;
    for (uint32_t f = 0; f < 300u; f++) {
        if (Discos_Atualizar() == DISCOS_ESPERANDO) esperando++;
        DesenharTelaDoDisco();
        if (f == 2u) {
            DrawSync(0);
            static uint16_t row[200] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
            const RECT *c = &s_draw_env[s_active_buf ^ 1].clip;
            for (int y = SCREEN_H / 2 - 20; y < SCREEN_H / 2 + 20; y++) {
                RECT r = { (int16_t)(c->x + SCREEN_W / 2 - 100), (int16_t)(c->y + y), 200, 1 };
                StoreImage(&r, (uint32_t *)row);
                DrawSync(0);
                for (int x = 0; x < 200; x++) {
                    uint16_t v = row[x];
                    if ((v & 31) >= 20 && ((v >> 5) & 31) >= 20 && ((v >> 10) & 31) >= 20) bright++;
                }
            }
        }
    }
    char frase[40];
    strncpy(frase, Discos_Mensagem(), sizeof(frase) - 1);
    frase[sizeof(frase) - 1] = 0;
    bool parado = esperando == 300u && Discos_Atual() == d && Discos_TampaAbriu() == 0u;
    Discos_Cancelar();
    bool volta = NoDisco(ArquivoDaSala(d == 2 ? r2 : r1)); /* o motor ligou de novo: o disco do leitor ainda se lê */
    bool ok = d >= 1 && conteudo && motor_parado && parado && bright > 50u && volta;
    printf("PS1ENGINE:DISCTEST %s disco=%d de %d sala%u=%d sala%u=%d pediu=%d motor_parado=%d esperou=%u/300 tela=\"%s\" (%u pixels) leu_de_novo=%d\n",
           ok ? "OK" : "FAIL", d, Discos_Total(), (unsigned)r1->id, (int)tem1, (unsigned)r2->id, (int)tem2, outro,
           (int)motor_parado, (unsigned)esperando, frase, (unsigned)bright, (int)volta);
}
#endif /* #ifdef PS1_SELFTEST_DISCO */

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * LOADTEST: lê do CD a maior sala (pelo cd_stream, como a troca de sala) desenhando a tela de carregamento a cada
 * quadro: a leitura termina, vieram bytes, a tela ficou pelo menos um quadro e o texto acendeu pixels claros no
 * meio da tela (lido da VRAM no segundo quadro). Depois o jogo segue (nada da sala atual mudou: a leitura vai para a
 * arena de reserva).
 */
static void Ps1_LoadingSelfTest(void) {
    const RoomDefinition *big = NULL;
    for (uint32_t i = 0; i < g_WorldRoomCount; i++) {
        const RoomDefinition *r = &g_WorldRooms[i];
        if (r->tmd_asset_name && (!big || r->chunk_count > big->chunk_count)) big = r;
    }
    if (!big) {
        printf("PS1ENGINE:LOADTEST SKIP nenhuma sala com TMD\n");
        return;
    }
    SceneArena *staging = SceneManager_GetStagingArena();
    if (!CdStream_StartRead(big->tmd_asset_name, staging->base_ptr, staging->capacity)) {
        printf("PS1ENGINE:LOADTEST FAIL nao comecou a ler %s\n", big->tmd_asset_name);
        return;
    }
    uint32_t frames = 0, bright = 0;
    while ((CdStream_IsBusy() || frames < g_GameFlow.loading_min_frames) && frames < 600u) {
        CdStream_Update();
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        LoadingScreen_Print(frames);
        DrawSync(0);
        VSync(0);
        PutDispEnv(&s_disp_env[s_active_buf]);
        setRGB0(&s_draw_env[s_active_buf], 0, 0, 0);
        Screen_PutDrawEnv(&s_draw_env[s_active_buf]);
        DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
        FntFlush(-1);
        if (frames == 1) {
            DrawSync(0);
            static uint16_t row[200] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
            const RECT *c = &s_draw_env[s_active_buf].clip;
            for (int y = SCREEN_H / 2 - 20; y < SCREEN_H / 2 + 20; y++) {
                RECT r = { (int16_t)(c->x + SCREEN_W / 2 - 100), (int16_t)(c->y + y), 200, 1 };
                StoreImage(&r, (uint32_t *)row);
                DrawSync(0);
                for (int x = 0; x < 200; x++) {
                    uint16_t v = row[x];
                    if ((v & 31) >= 20 && ((v >> 5) & 31) >= 20 && ((v >> 10) & 31) >= 20) bright++;
                }
            }
        }
        s_active_buf ^= 1;
        frames++;
    }
    uint32_t bytes = CdStream_GetBytesRead();
    bool ok = !CdStream_IsBusy() && bytes > 0 && frames >= 1u && frames >= g_GameFlow.loading_min_frames && bright > 50u;
    printf(ok ? "PS1ENGINE:LOADTEST OK %s: %u KB em %u quadros com a tela de carregamento (%u pixels de texto)\n"
              : "PS1ENGINE:LOADTEST FAIL %s: %u KB, %u quadros, %u pixels de texto\n",
           big->tmd_asset_name, (unsigned)(bytes / 1024u), (unsigned)frames, (unsigned)bright);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * OPTIONSTEST: as opções de verdade, no hardware do emulador.
 * - música 3/10: o volume do CD na SPU (1F801DB0h) é 3/10 do pedido;
 * - efeitos 5/10 e mono: um som do lado direito (lados diferentes em estéreo) fica com os dois lados iguais, metade
 *   da média (1F801C00h + 16 x voz);
 * - brilho: um quadrado cinza (16 em 5 bits) na VRAM, com o brilho -2 e +2 da tela de Opções, fica 14 e 18 (B-F, B+F);
 * - dificuldade: 10 de dano viram 20 no difícil e 5 no fácil;
 * - texto: a 30 letras/s, 100 ms mostram 3 letras; o 1º "Interagir" completa, o 2º fecha; "na hora" já abre completa;
 * - mira: olhando 40 graus para o lado de um inimigo a 1 m, vira para ele; de costas (180 graus), não;
 * - tela: Opções mostra os itens do roteiro + VOLTAR; o cartão abre a tela dele e volta para as Opções; VOLTAR, ao menu.
 */
static void Ps1_OptionsSelfTest(void) {
    Options keep = g_Options;
    GameFlowState st = s_game_state;

    /* música: o volume que o hardware recebe */
    int16_t l0, r0;
    CDAudio_GetVolume(&l0, &r0);
    g_Options.music = 3;
    Options_Apply();
    CDAudio_SetVolume(0x4000, 0x2000);
    uint16_t hw_l = SPU_CD_VOL_L, hw_r = SPU_CD_VOL_R;
    bool cd_ok = hw_l == (uint16_t)(0x4000 * 3 / 10) && hw_r == (uint16_t)(0x2000 * 3 / 10);
    CDAudio_SetVolume(l0, r0);

    /* efeitos: o mesmo som, do lado direito do ouvinte (lados diferentes), cheio em estéreo e a 5/10 em mono */
    g_Options = keep;
    g_Options.sfx = 10;
    g_Options.mono = 0;
    Sound_SetListener(0, 0, 0, 4096); /* ouvinte na origem olhando para +Z; o laço do jogo volta no próximo quadro */
    int v1 = Sound_PlayAt("MENUMV", 3000, 0);
    uint16_t full_l = v1 >= 0 ? SPU_CH_VOL_L(v1) : 0, full_r = v1 >= 0 ? SPU_CH_VOL_R(v1) : 0;
    g_Options.sfx = 5;
    g_Options.mono = 1;
    int v2 = Sound_PlayAt("MENUMV", 3000, 0);
    uint16_t half_l = v2 >= 0 ? SPU_CH_VOL_L(v2) : 0, half_r = v2 >= 0 ? SPU_CH_VOL_R(v2) : 0;
    int32_t want = ((int32_t)full_l + (int32_t)full_r) / 2 * 5 / 10, got = half_l;
    bool voice_ok = v1 >= 0 && v2 >= 0 && full_l != full_r && half_l == half_r && got >= want - 1 && got <= want + 1;
    g_Options = keep;
    Options_Apply();

    /* brilho: a GPU soma e subtrai num quadrado da área que acabou de ser desenhada */
    static uint32_t bot[1];
    static uint8_t bprims[64];
    static uint16_t px[16 * 16] PS1_ALIGNED4; /* o DMA (LoadImage) move palavras de 32 bits */
    const DRAWENV *de = &s_draw_env[s_active_buf ^ 1];
    RECT box;
    setRECT(&box, de->clip.x, de->clip.y, 16, 16);
    uint16_t bright[2];
    for (int k = 0; k < 2; k++) {
        DrawSync(0);
        for (uint32_t q = 0; q < 16u * 16u; q++) px[q] = 0x4210u; /* cinza: 16 em cada cor (5 bits) */
        LoadImage(&box, (const uint32_t *)px);
        ClearOTagR(bot, 1);
        uint32_t used = Options_BuildBrightness(k ? 2 : -2, bot, bprims, sizeof(bprims), 16, 16);
        DrawSync(0);
        if (used) DrawOTag(bot);
        DrawSync(0);
        StoreImage(&box, (uint32_t *)px);
        DrawSync(0);
        bright[k] = (uint16_t)(px[8 * 16 + 8] & 31u);
    }
    bool bright_ok = bright[0] == 14u && bright[1] == 18u && Options_BuildBrightness(0, bot, bprims, sizeof(bprims), 16, 16) == 0;
    /* custo: o retângulo da tela inteira (linhas de varredura até a GPU terminar; só no build de teste) */
    DrawSync(0);
    ClearOTagR(bot, 1);
    Options_BuildBrightness(-2, bot, bprims, sizeof(bprims), SCREEN_W, SCREEN_H);
    uint16_t bmark = Profiler_Mark();
    DrawOTag(bot);
    DrawSync(0);
    uint16_t bright_lines = Profiler_GetRasterScanlines(bmark);

    /* dificuldade */
    int32_t h0 = Combat_PlayerHealth();
    Combat_SetPlayerHealth(100);
    g_Options.difficulty = 2;
    Combat_DamagePlayer(10, false);
    int32_t h_hard = Combat_PlayerHealth();
    g_Options.difficulty = 0;
    Combat_DamagePlayer(10, false);
    int32_t h_easy = Combat_PlayerHealth();
    Combat_SetPlayerHealth(h0);
    g_Options = keep;
    bool dmg_ok = h_hard == 80 && h_easy == 75;

    /* texto */
    static const char *const tl[1] = { "ABCDEFGH" };
    g_Options.text_speed = 1;
    Interaction_ShowMessage(tl, 1);
    bool txt_ok = Interaction_MessageVisible(100) == 3 && !Interaction_MessageComplete();
    Interaction_Update(NULL, 0, 0, 0, true);
    txt_ok = txt_ok && Interaction_MessageOpen() && Interaction_MessageComplete();
    Interaction_Update(NULL, 0, 0, 0, true);
    txt_ok = txt_ok && !Interaction_MessageOpen();
    g_Options.text_speed = 3;
    Interaction_ShowMessage(tl, 1);
    txt_ok = txt_ok && Interaction_MessageComplete();
    Interaction_Update(NULL, 0, 0, 0, true);
    txt_ok = txt_ok && !Interaction_MessageOpen();
    /* DIALOGOTAGS (F42): a 30 letras/s (passo de 33 ms): "Oi" vermelho "X" ". " [pausa 300] "Fim [X]"; o ponto segura
     * VOZ_PAUSA_PONTO_MS (320) e a tag \p[300] 300 ms; \s[4] (120 letras/s) e a tag desconhecida, literal */
    {
        static const char *const tg[1] = { "Oi\\c[vermelho]X\\c[padrao]. \\p[300]Fim \\b[X]" };
        static const char *const tv[1] = { "\\s[4]abcdef" };
        static const char *const tl2[1] = { "\\c[roxo]a" };
        g_Options.text_speed = 1;
        Interaction_ShowMessage(tg, 1);
        uint32_t v[6] = { Interaction_MessageVisible(131), Interaction_MessageVisible(132), Interaction_MessageVisible(484),
                          Interaction_MessageVisible(485), Interaction_MessageVisible(817), Interaction_MessageVisible(818) };
        bool linha = strcmp(Interaction_MessageLine(0), "Oi\x02X\x01. \x12" "Fim [X]") == 0;
        Interaction_CloseMessage();
        Interaction_ShowMessage(tv, 1);
        uint32_t vel = Interaction_MessageVisible(16);
        Interaction_CloseMessage();
        Interaction_ShowMessage(tl2, 1);
        bool literal = strcmp(Interaction_MessageLine(0), "\\c[roxo]a") == 0;
        Interaction_CloseMessage();
        bool tags_ok = v[0] == 3 && v[1] == 4 && v[2] == 4 && v[3] == 5 && v[4] == 5 && v[5] == 6 && linha && vel == 2 && literal;
        printf("PS1ENGINE:DIALOGOTAGS %s letras=%u,%u,%u,%u,%u,%u linha=%d s4=%u literal=%d\n", tags_ok ? "OK" : "FAIL",
               (unsigned)v[0], (unsigned)v[1], (unsigned)v[2], (unsigned)v[3], (unsigned)v[4], (unsigned)v[5], linha, (unsigned)vel,
               literal);
    }
    g_Options = keep;

    /* mira: um inimigo vivo; o jogador 1 m ao sul dele (o inimigo fica bem à frente com vy = 0) */
    int aim_ok = -1, a1 = -9, a2 = -9;
    for (uint32_t i = 0; i < Combat_EnemyCount() && aim_ok < 0; i++) {
        const Enemy *e = Combat_GetEnemy(i);
        if (e->state == ENEMY_DEAD) continue;
        a1 = Combat_AutoAim(e->x, e->z - 1024, 455, 60);  /* olhando 40 graus para o lado */
        a2 = Combat_AutoAim(e->x, e->z - 1024, 2048, 60); /* de costas */
        aim_ok = (a1 >= 0 && (a1 <= 23 || a1 >= 4073) && a2 == -1) ? 1 : 0;
    }

    /* a tela: entrar, ir ao cartão e voltar, sair */
    EnterOptions();
    uint32_t want_items = 1;
    for (uint32_t i = 0; i < OPT_ITEM_COUNT; i++) {
        if ((1u << i) == OPT_ITEM_IDIOMA && g_LangEnCount == 0u) continue; /* E3: sem a tradução, sem o item */
        if ((1u << i) == OPT_ITEM_RESOLUCAO && SCREEN_WIDTH_COUNT < 2) continue;
        want_items += (g_GameFlow.opt_items >> i) & 1u;
    }
    bool scr_ok = s_game_state == GAME_STATE_OPTIONS && s_opt_count == want_items && s_opt_list[s_opt_count - 1u] == OPT_ITEM_COUNT;
    for (uint32_t i = 0; i < s_opt_count; i++) {
        if (s_opt_list[i] < OPT_ITEM_COUNT && (1u << s_opt_list[i]) == OPT_ITEM_CARTAO) {
            s_opt_sel = (int32_t)i;
            OptionsActivate();
            scr_ok = scr_ok && s_game_state == GAME_STATE_SAVEMC;
            LeaveSaveMc();
            scr_ok = scr_ok && s_game_state == GAME_STATE_OPTIONS && s_opt_sel == (int32_t)i;
        }
    }
    s_opt_sel = (int32_t)s_opt_count - 1;
    OptionsActivate(); /* VOLTAR */
    scr_ok = scr_ok && s_game_state == GAME_STATE_TITLE_MENU;
    s_game_state = st;
    g_Options = keep;
    Options_Apply();

    bool ok = cd_ok && voice_ok && bright_ok && dmg_ok && txt_ok && aim_ok != 0 && scr_ok;
    if (ok) {
        printf("PS1ENGINE:OPTIONSTEST OK cd=%u/%u voz=%u/%u->%u/%u brilho=%u/%u (tela inteira %u linhas) dano=%d/%d texto=1 mira=%d (%d/%d) tela=%u itens\n",
               (unsigned)hw_l, (unsigned)hw_r, (unsigned)full_l, (unsigned)full_r, (unsigned)half_l, (unsigned)half_r,
               (unsigned)bright[0], (unsigned)bright[1], (unsigned)bright_lines, (int)h_hard, (int)h_easy, aim_ok, (int)a1, (int)a2,
               (unsigned)want_items);
    } else {
        printf("PS1ENGINE:OPTIONSTEST FAIL cd=%d(%u/%u) voz=%d(%u/%u->%u/%u) brilho=%d(%u/%u) dano=%d(%d/%d) texto=%d mira=%d(%d/%d) tela=%d\n",
               (int)cd_ok, (unsigned)hw_l, (unsigned)hw_r, (int)voice_ok, (unsigned)full_l, (unsigned)full_r, (unsigned)half_l,
               (unsigned)half_r, (int)bright_ok, (unsigned)bright[0], (unsigned)bright[1], (int)dmg_ok, (int)h_hard, (int)h_easy,
               (int)txt_ok, aim_ok, (int)a1, (int)a2, (int)scr_ok);
    }
}

/*
 * TEXSUBTEST: a textura perto da câmera (RoomRender_SetTextureCorrection). A sala da tela é desenhada de novo no buffer
 * de trás (o próximo quadro limpa) com a correção desligada e ligada (8 px): desligada não divide nada; ligada divide
 * os triângulos cuja textura entortaria e desenha mais pedaços. Mede a CPU (montar) e a GPU (pintar) de cada um.
 */
static void Ps1_TextureSubdivSelfTest(void) {
    uint32_t splits[2], drawn[2], bytes[2];
    uint16_t cpu[2], gpu[2];
    for (int k = 0; k < 2; k++) {
        RoomRender_SetTextureCorrection(k ? 8 : 0);
        DrawSync(0);
        ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
        s_prim_offset[s_active_buf] = 0;
        uint16_t m = Profiler_Mark();
        drawn[k] = RoomRender_Draw(s_ot[s_active_buf], OT_LENGTH, s_prim_pool[s_active_buf], &s_prim_offset[s_active_buf], PRIM_POOL_SIZE);
        cpu[k] = Profiler_GetRasterScanlines(m);
        splits[k] = RoomRender_TextureSplits();
        bytes[k] = s_prim_offset[s_active_buf];
        m = Profiler_Mark();
        DrawOTag(s_ot[s_active_buf] + (OT_LENGTH - 1));
        DrawSync(0);
        gpu[k] = Profiler_GetRasterScanlines(m);
    }
    RoomRender_SetTextureCorrection(g_GameFlow.tex_error_px);
    ClearOTagR(s_ot[s_active_buf], OT_LENGTH);
    s_prim_offset[s_active_buf] = 0;
    if (splits[0] == 0u && splits[1] > 0u && drawn[1] > drawn[0]) {
        printf("PS1ENGINE:TEXSUBTEST OK sala %u: sem correcao %u tri (cpu %u, gpu %u linhas, %u bytes); com 8 px %u divisoes, %u tri (cpu %u, gpu %u linhas, %u bytes)\n",
               (unsigned)RoomRender_ActiveRoom()->id, (unsigned)drawn[0], (unsigned)cpu[0], (unsigned)gpu[0], (unsigned)bytes[0],
               (unsigned)splits[1], (unsigned)drawn[1], (unsigned)cpu[1], (unsigned)gpu[1], (unsigned)bytes[1]);
    } else {
        printf("PS1ENGINE:TEXSUBTEST FAIL divisoes %u/%u tri %u/%u\n", (unsigned)splits[0], (unsigned)splits[1], (unsigned)drawn[0],
               (unsigned)drawn[1]);
    }
}

/* uma função que usa 8 KB de pilha de verdade (escreve em tudo), para o STACKTEST. 04/12/2026: a rodada do editor de
 * personagem (o build de teste com o herói maior, sem folga de pilha) usa 4 KB; a folga do jogo final é a mesma conta */
#ifndef STACK_SONDA
#define STACK_SONDA 8192u
#endif
static __attribute__((noinline)) uint32_t Ps1_StackProbe8k(void) {
    volatile uint8_t buf[STACK_SONDA] PS1_ALIGNED4; /* o CD lê para o buffer por DMA */
    for (uint32_t i = 0; i < sizeof(buf); i++) buf[i] = (uint8_t)i;
    return (uint32_t)buf[100] + buf[STACK_SONDA - 192u];
}

/*
 * STACKTEST: a marca d'água da pilha é de verdade. A medição completa dá quanto o jogo usou até aqui; uma função que
 * escreve em 8 KB de pilha tem de baixar o fundo em pelo menos 8 KB abaixo de onde a pilha está agora; a medição
 * rápida (a do painel, a cada segundo) tem de concordar com a completa; e sobra pelo menos 16 KB.
 */
static void Ps1_StackSelfTest(void) {
    uint32_t game = Stack_UsedBytesFull();
    uint32_t sp;
    __asm__ volatile("move %0, $sp" : "=r"(sp));
    uint32_t probe_sum = Ps1_StackProbe8k();
    uint32_t after = Stack_UsedBytesFull();
    uint32_t quick = Stack_UsedBytes();
    uint32_t here = STACK_TOP - sp, free_b = Stack_FreeBytes();
    /* P4 (30/10): a folga mínima é 16 KB ou a que o jogo declarou (certificacao.json, "pilha_livre_kb") */
    uint32_t folga = (&g_OrcamentoPilhaKb && g_OrcamentoPilhaKb > 16u) ? (uint32_t)g_OrcamentoPilhaKb * 1024u : 16384u;
    /* 11/11/2026: a folga vale para o jogo que vai para o disco. O build de teste leva os autotestes (no Hollow, ~118 KB a mais
     * de código e dados, que comem a pilha): o gate emulator compila o jogo final antes, mede a pilha livre dele e a passa
     * em STACK_LIVRE_JOGO (o make FINAL=1); o build de teste precisa só rodar: o uso medido e mais 4 KB, e a sonda cabendo
     * (ela é a escrita artificial que confere a marca d'água, não uso do jogo). Sem a medida, a conta de antes. */
#ifdef STACK_LIVRE_JOGO
    uint32_t livre_jogo = (uint32_t)STACK_LIVRE_JOGO;
#else
    uint32_t livre_jogo = free_b;
#endif
    bool ok = game > 0 && after >= here + STACK_SONDA && quick == after && after + folga <= livre_jogo && game + 4096u <= free_b && after <= free_b &&
              livre_jogo >= free_b && probe_sum == 100u + ((STACK_SONDA - 192u) & 0xFFu);
    if (ok) {
        printf("PS1ENGINE:STACKTEST OK o jogo usou %u bytes de pilha ate o quadro 240 (de %u livres); a sonda de %u KB baixou o fundo para %u; no build de teste %u livres\n",
               (unsigned)game, (unsigned)livre_jogo, (unsigned)(STACK_SONDA / 1024u), (unsigned)after, (unsigned)free_b);
    } else {
        printf("PS1ENGINE:STACKTEST FAIL usada=%u depois=%u rapida=%u aqui=%u livre=%u livre_jogo=%u folga_minima=%u\n", (unsigned)game, (unsigned)after,
               (unsigned)quick, (unsigned)here, (unsigned)free_b, (unsigned)livre_jogo, (unsigned)folga);
    }
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
/* F60 (04/12/2026), o MEMBROTEST: a maior peça do jogador (fora a 1ª, o tronco) se solta no CHARDRAW; no quadro seguinte o
 * desenho manda uma peça a menos (os triângulos na tela variam com a animação e as faces de costas), e a peça volta */
static uint8_t s_membro_peca = 0xFF, s_membro_espera;
static uint32_t s_membro_antes, s_membro_pecas;

static void Ps1_MembroCheck(void) {
    if (s_membro_peca == 0xFF) return;
    if (s_membro_espera) { /* o CHARDRAW soltou a peça depois do desenho deste quadro: confere no próximo */
        s_membro_espera--;
        return;
    }
    uint32_t p = s_membro_peca, tri = s_player_char.model->parts[p].tri_count;
    int ok = s_player_drawn > 0 && s_player_pecas + 1u == s_membro_pecas && s_player_tampas == 1u;
    printf("PS1ENGINE:MEMBROTEST %s a peca %s (%u tri) solta: %u pecas antes, %u depois (%u e %u tri na tela), %u tampa de junta\n",
           ok ? "OK" : "FAIL", s_player_char.model->parts[p].name, (unsigned)tri, (unsigned)s_membro_pecas, (unsigned)s_player_pecas,
           (unsigned)s_membro_antes, (unsigned)s_player_drawn, (unsigned)s_player_tampas);
    s_player_char.soltas = 0;
    s_membro_peca = 0xFF;
}

/* F62 (08/12/2026), o FANTASMADESENHO: uma fita de 2 chaves 1,5 m ao lado do jogador tocada a partir do CHARDRAW; 2
 * quadros depois o boneco do fantasma tem de ter saído liso e somado (os triângulos do modo fantasma do room_render) */
static FantasmaChave s_fant_k[2];
static FantasmaFita s_fant_f;
static uint8_t s_fant_espera = 0xFF;
static uint8_t s_fant_tv, s_fant_tv_ok; /* F63: a fase da câmera de TV do autoteste (1 ligada, 2 desligada) */
static int32_t s_fant_h;
static int s_ped_i;      /* F60: o pedaço do TIROPECA */
static int s_quebra_ent, s_quebra_n; /* F59: a entidade do QUEBRATEST e os cacos que ela soltou */
static int32_t s_ped_y0;

static void Ps1_FantasmaCheck(void) {
    if (s_fant_espera == 0xFF) return;
    if (s_fant_espera) {
        s_fant_espera--;
        return;
    }
    uint32_t lisos = RoomRender_FantasmaTris();
    int ok = s_fant_drawn > 0 && lisos > 0 && lisos <= s_fant_drawn;
    if (s_fant_tv == 1) {
        /* F63: 3 quadros com a câmera de TV a 2 m do peito do fantasma: a vista dela e o H de 75 graus (209) */
        int32_t h = Atmosphere_CurrentH();
        int ok_tv = s_tv_owned && h == 209;
        Fantasma_Tocar(NULL);
        Fantasma_TvCameras(NULL, 0);
        s_fant_tv = 2;
        s_fant_espera = 2;
        s_fant_h = h;
        s_fant_tv_ok = (uint8_t)ok_tv;
        return;
    }
    if (s_fant_tv == 2) {
        /* e a fita parada: a câmera do jogo e o H do preset de volta */
        int ok_tv = s_fant_tv_ok && !s_tv_owned && Atmosphere_CurrentH() != 209;
        printf("PS1ENGINE:FANTASMATVJOGO %s a camera de TV a 2 m do fantasma: vista dela, H %d (209); parada a fita, H %d e a camera do jogo %s\n",
               ok_tv ? "OK" : "FAIL", (int)s_fant_h, (int)Atmosphere_CurrentH(), s_tv_owned ? "NAO" : "sim");
        /* F51: a tela dividida, a 2ª câmera 3 m ao lado do jogador e 1 m acima, olhando para o peito dele */
        int32_t olho[3] = { s_jog_t.vx + 3072, s_jog_t.vy - 1792, s_jog_t.vz }, alvo[3] = { s_jog_t.vx, s_jog_t.vy - 768, s_jog_t.vz };
        s_div_quadros = 0;
        Tela_Dividida(1, olho, alvo);
        s_fant_tv = 3;
        s_fant_espera = 3;
        return;
    }
    if (s_fant_tv == 3) {
        /* 3 quadros divididos, a sala na metade de baixo e o jogador na de cima; desligada, a tela inteira de volta */
        uint32_t q = s_div_quadros, tris = s_div_tris;
        Tela_Dividida(0, NULL, NULL);
        int ok_div = q >= 2 && tris > 0 && s_room_drawn > 0 && s_player_drawn > 0;
        printf("PS1ENGINE:DIVIDIDAJOGO %s %u quadros divididos; a metade de baixo com %u tri da sala, a de cima com %u (o jogador %u)\n",
               ok_div ? "OK" : "FAIL", (unsigned)q, (unsigned)tris, (unsigned)s_room_drawn, (unsigned)s_player_drawn);
        /* F60: a 1ª peça do jogador solta 1 m à frente e 1 m acima, jogada em +x */
        s_ped_i = Pedacos_SoltarPeca(s_player_char.model, 0, s_jog_t.vx + 1024, s_jog_t.vy - 1024, s_jog_t.vz, 4096, 0);
        s_ped_y0 = g_Pedacos.p[s_ped_i].y;
        s_fant_tv = 4;
        s_fant_espera = 3;
        return;
    }
    if (s_fant_tv == 4) {
        /* 3 quadros depois: o pedaço andou (subiu e começa a cair), foi desenhado; e o tiro sem peça atingida não solta nada */
        const Pedaco *p = &g_Pedacos.p[s_ped_i];
        int sem = Combat_SoltarPeca(-1, -1);
        int ok_p = p->ativo && p->y != s_ped_y0 && s_ped_tris > 0 && sem == -1;
        printf("PS1ENGINE:TIROPECA %s a peca solta: ativa %d, andou %d (1/16 un), %u tri; sem inimigo %d (-1)\n", ok_p ? "OK" : "FAIL",
               (int)p->ativo, (int)(p->y - s_ped_y0), (unsigned)s_ped_tris, sem);
        Pedacos_LimparJogo();
        /* F59: a 1ª entidade com modelo da sala quebra (some e vira cacos) */
        s_quebra_ent = -1;
        s_quebra_n = 0;
        for (uint32_t e = 0; e < 64u && s_quebra_ent < 0; e++) {
            int32_t c[3], raio;
            uint8_t rgb[3];
            const RoomDefinition *room = SceneManager_GetActiveRoom();
            if (room && !RoomState_Hidden(room->id, e) && RoomRender_EntityBola(e, c, &raio, rgb)) s_quebra_ent = (int)e;
        }
        if (s_quebra_ent < 0) {
            printf("PS1ENGINE:QUEBRATEST SKIP a sala sem entidade com modelo\n");
            s_fant_tv = 0;
            s_fant_espera = 0xFF;
            return;
        }
        s_quebra_n = Objeto_Quebrar((uint32_t)s_quebra_ent, 0);
        s_fant_tv = 5;
        s_fant_espera = 3;
        return;
    }
    if (s_fant_tv == 5) {
        /* 3 quadros depois: a entidade escondida (fora do desenho e da colisão), os 6 cacos ativos e desenhados; a 2ª
         * quebra da mesma não solta nada */
        const RoomDefinition *room = SceneManager_GetActiveRoom();
        int escondida = room && RoomState_Hidden(room->id, (uint32_t)s_quebra_ent);
        int ativos = Pedacos_Ativos(&g_Pedacos), de_novo = Objeto_Quebrar((uint32_t)s_quebra_ent, 0);
        int ok_q = s_quebra_n == PEDACOS_CACOS && escondida && ativos == PEDACOS_CACOS && s_ped_tris > 0 && de_novo == 0;
        printf("PS1ENGINE:QUEBRATEST %s a entidade %d quebrou em %d cacos (%d ativos, %u tri), escondida %d, a 2a quebra %d\n",
               ok_q ? "OK" : "FAIL", s_quebra_ent, s_quebra_n, ativos, (unsigned)s_ped_tris, escondida, de_novo);
        if (room) RoomState_SetHidden(room->id, (uint32_t)s_quebra_ent, 0);
        Pedacos_LimparJogo();
        s_fant_tv = 0;
        s_fant_espera = 0xFF;
        return;
    }
    printf("PS1ENGINE:FANTASMADESENHO %s o boneco do fantasma a 1,5 m do jogador: %u tri (%u lisos somados), o jogador %u tri\n",
           ok ? "OK" : "FAIL", (unsigned)s_fant_drawn, (unsigned)lisos, (unsigned)s_player_drawn);
    /* F63: a fita de novo, agora com uma câmera de TV a 2 m do peito do fantasma */
    static int32_t tv[1][3];
    tv[0][0] = s_fant_pos[0] + 2048;
    tv[0][1] = s_fant_pos[1];
    tv[0][2] = s_fant_pos[2];
    Fantasma_TvCameras((const int32_t(*)[3])tv, 1);
    Fantasma_Tocar(&s_fant_f);
    s_fant_tv = 1;
    s_fant_espera = 3;
}

static void Ps1_FantasmaComecar(void) {
    Fantasma_Limpar(&s_fant_f, s_fant_k, 2);
    for (uint32_t q = 0; q <= FANTASMA_PASSO; q += FANTASMA_PASSO)
        Fantasma_Gravar(&s_fant_f, q, s_jog_t.vx + 1536, s_jog_t.vy, s_jog_t.vz, 0);
    Fantasma_Tocar(&s_fant_f);
    s_fant_espera = 2;
}

static void Ps1_CharDrawSelfTest(void) {
    if (!s_has_player_char) {
        printf("PS1ENGINE:CHARDRAW SKIP sem personagem\n");
        printf("PS1ENGINE:MEMBROTEST SKIP sem personagem\n");
    } else if (s_player_drawn > 0 && s_player_char.clip == s_player_clips[CLIP_ANDAR]) {
        printf("PS1ENGINE:CHARDRAW OK clipe=%s quadro=%u tri na tela=%u de %u\n",
               s_player_char.model->clips[s_player_char.clip].name, (unsigned)s_player_char.frame,
               (unsigned)s_player_drawn, (unsigned)Character_TriangleCount(s_player_char.model));
        Ps1_FantasmaComecar(); /* F62 */
        uint32_t maior = 0;
        for (uint32_t p = 1; p < s_player_char.model->part_count && p < 16u; p++)
            if (s_player_char.model->parts[p].tri_count > s_player_char.model->parts[maior].tri_count || maior == 0) maior = p;
        if (maior > 0) {
            s_membro_peca = (uint8_t)maior;
            s_membro_espera = 1;
            s_membro_antes = s_player_drawn;
            s_membro_pecas = s_player_pecas;
            s_player_char.soltas = (uint16_t)(1u << maior);
        } else {
            printf("PS1ENGINE:MEMBROTEST SKIP o jogador tem uma peca so\n");
        }
    } else {
        printf("PS1ENGINE:CHARDRAW FAIL tri=%u clipe=%d\n", (unsigned)s_player_drawn, (int)s_player_char.clip);
    }
}

static void Ps1_DrawSelfTests(uint32_t frame) {
    Ps1_ProbeFramebuffer(&s_draw_env[s_active_buf ^ 1], frame);
    if (s_game_state == GAME_STATE_PLAYING && s_room_drawn > 0) {
        printf("PS1ENGINE:ROOMDRAW OK sala=%u tri na tela=%u de %u descartados=%u\n", (unsigned)RoomRender_ActiveRoom()->id,
               (unsigned)s_room_drawn, (unsigned)RoomRender_LoadedTriangles(), (unsigned)RoomRender_RejectedTriangles());
    } else {
        printf("PS1ENGINE:ROOMDRAW FAIL estado=%d tri=%u\n", (int)s_game_state, (unsigned)s_room_drawn);
    }
    /*
     * LODTEST: a primeira entidade da sala com níveis de detalhe (a mesa do hall): cada nível tem menos
     * triângulos que o anterior (um nível sem arquivo repete o anterior), a escolha pela profundidade segue as
     * distâncias do Studio, e no desenho deste quadro a entidade saiu no nível da distância dela.
     */
    if (s_game_state == GAME_STATE_PLAYING && RoomRender_ActiveRoom()) {
        const RoomDefinition *lr = RoomRender_ActiveRoom();
        int li = -1;
        for (uint32_t i = 0; i < RoomRender_EntityCount() && li < 0; i++) {
            if (lr->entities[i].lod_dist[0] > 0) li = (int)i;
        }
        if (li < 0) {
            printf("PS1ENGINE:LODTEST SKIP a sala %u nao tem entidade com LOD\n", (unsigned)lr->id);
        } else {
            const int32_t *d = lr->entities[li].lod_dist;
            uint32_t t0 = RoomRender_EntityLodTriangles((uint32_t)li, 0), t1 = RoomRender_EntityLodTriangles((uint32_t)li, 1);
            uint32_t t2 = RoomRender_EntityLodTriangles((uint32_t)li, 2), t3 = RoomRender_EntityLodTriangles((uint32_t)li, 3);
            bool fewer = t0 > t1 && t1 >= t2 && t2 >= t3 && t3 > 0 && t3 < t0;
            bool pick = RoomRender_EntityLodFor((uint32_t)li, d[0] - 1) == 0 && RoomRender_EntityLodFor((uint32_t)li, d[0]) == 1 &&
                        RoomRender_EntityLodFor((uint32_t)li, d[1] + 10) == 2 && RoomRender_EntityLodFor((uint32_t)li, d[2] * 2) == 3;
            uint32_t drawn_lod = RoomRender_LodDrawn(0) + RoomRender_LodDrawn(1) + RoomRender_LodDrawn(2) + RoomRender_LodDrawn(3);
            bool used = drawn_lod > 0 && RoomRender_LodDrawn(1) + RoomRender_LodDrawn(2) + RoomRender_LodDrawn(3) > 0;
            printf(fewer && pick && used ? "PS1ENGINE:LODTEST OK entidade %d: %u/%u/%u/%u tri, niveis a %d/%d/%d u, no quadro: %u/%u/%u/%u\n"
                                         : "PS1ENGINE:LODTEST FAIL entidade %d: %u/%u/%u/%u tri, niveis a %d/%d/%d u, no quadro: %u/%u/%u/%u\n",
                   li, (unsigned)t0, (unsigned)t1, (unsigned)t2, (unsigned)t3, (int)d[0], (int)d[1], (int)d[2],
                   (unsigned)RoomRender_LodDrawn(0), (unsigned)RoomRender_LodDrawn(1), (unsigned)RoomRender_LodDrawn(2), (unsigned)RoomRender_LodDrawn(3));
        }
    }
    if (s_game_state == GAME_STATE_PLAYING) {
        Ps1_ScriptSelfTest();
        Ps1_NavSelfTest(SceneManager_GetActiveRoom());
        Ps1_AiPhysSelfTest(SceneManager_GetActiveRoom());
        Ps1_SleepSelfTest(SceneManager_GetActiveRoom());
        Ps1_FarSelfTest(SceneManager_GetActiveRoom()); /* P28: longe do jogador, parado */
        /* DT-404: com uma cena tocando (a do "Início do jogo"), a cena manda no clipe do jogador: o teste do pulo fica
         * para o 1º quadro depois dela (no laço, junto do quadro 240) */
        if (Cutscene_Active()) s_jump_pendente = true;
        else Ps1_JumpAnimSelfTest();
    }
    /* TEXDRAW: as texturas da sala foram para a VRAM e triângulos com textura (POLY_FT3) estão na tela */
    if (s_game_state == GAME_STATE_PLAYING && RoomRender_ActiveRoom() && RoomRender_ActiveRoom()->texture_count > 0) {
        const RoomDefinition *tr = RoomRender_ActiveRoom();
        bool tex_ok = RoomRender_TexturesLoaded() == tr->texture_count && RoomRender_TexturedDrawn() > 0;
        printf(tex_ok ? "PS1ENGINE:TEXDRAW OK sala=%u texturas=%u tri com textura na tela=%u de %u\n"
                      : "PS1ENGINE:TEXDRAW FAIL sala=%u texturas=%u tri com textura=%u de %u\n",
               (unsigned)tr->id, (unsigned)RoomRender_TexturesLoaded(), (unsigned)RoomRender_TexturedDrawn(), (unsigned)s_room_drawn);
    } else {
        printf("PS1ENGINE:TEXDRAW SKIP sala sem texturas\n");
    }
    /* DT-404: com uma cena tocando ou o INPUTPLAY ainda andando, o jogador não está no clipe "andar" fixo: o CHARDRAW
     * fica para o 1º quadro depois (junto do pulo) */
    if (Cutscene_Active() || s_play_phase != 3) s_chardraw_pendente = true;
    else Ps1_CharDrawSelfTest();
    if (Combat_EnemyCount() == 0) {
        printf("PS1ENGINE:ENEMYDRAW SKIP sala sem inimigos\n");
    } else if (s_enemies_drawn > 0) {
        const Enemy *e0 = Combat_GetEnemy(0);
        printf("PS1ENGINE:ENEMYDRAW OK inimigos=%u tri na tela=%u primeiro=%s estado=%u vida do jogador=%d\n",
               (unsigned)Combat_EnemyCount(), (unsigned)s_enemies_drawn, e0->model->name, (unsigned)e0->state,
               (int)Combat_PlayerHealth());
    } else {
        printf("PS1ENGINE:ENEMYDRAW FAIL inimigos=%u tri=0\n", (unsigned)Combat_EnemyCount());
    }
    if (s_game_state == GAME_STATE_PLAYING) Ps1_OptionsSelfTest();
    Ps1_StackSelfTest();
    if (s_game_state == GAME_STATE_PLAYING && RoomRender_ActiveRoom()) Ps1_TextureSubdivSelfTest();
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
/*
 * MENUTEST: "Continuar" sem save. Lê o cartão da porta 2 (nos testes, vazia): o botão fica apagado, o cursor pula
 * por cima dele e a ação não muda nada (nem a tela, nem a posição, nem a leitura do cartão). Depois volta à porta 1.
 */
static void Ps1_MenuSelfTest(fix16_t *pos_x, fix16_t *pos_y, fix16_t *pos_z) {
    int32_t k = -1;
    for (uint32_t i = 0; i < g_TitleMenuButtonCount && k < 0; i++) {
        if (g_TitleMenuButtons[i].action == TITLE_MENU_ACTION_LOAD_GAME) k = (int32_t)i;
    }
    if (k < 0) {
        printf("PS1ENGINE:MENUTEST SKIP o menu nao tem Continuar\n");
        return;
    }
    s_menu_save_slot = MEMCARD_SLOT_1;
    s_menu_save_checked = false;
    TitleMenu_CheckSave();
    if (s_menu_has_save) {
        printf("PS1ENGINE:MENUTEST SKIP a porta 2 tem um save do jogo (o teste precisa dela sem save)\n");
    } else {
        int32_t sel = s_menu_selection;
        fix16_t x = *pos_x, y = *pos_y, z = *pos_z;
        GameFlowState st = s_game_state;
        int32_t n = (int32_t)g_TitleMenuButtonCount;
        s_menu_selection = (k + n - 1) % n; /* o botão antes do Continuar: um passo para baixo pula ele */
        TitleMenu_Step(1);
        bool skipped = n < 2 || s_menu_selection != k;
        ProcessTitleMenuAction(TITLE_MENU_ACTION_LOAD_GAME, pos_x, pos_y, pos_z);
        bool nothing = s_game_state == st && *pos_x == x && *pos_y == y && *pos_z == z && s_menu_save_checked;
        bool off = !TitleMenu_Enabled((uint32_t)k);
        if (skipped && nothing && off) {
            printf("PS1ENGINE:MENUTEST OK continuar apagado sem save (cartao=%d), o cursor pula (foi ao botao %d) e apertar nao faz nada\n",
                   s_menu_save_status, (int)s_menu_selection);
        } else {
            printf("PS1ENGINE:MENUTEST FAIL apagado=%d pulou=%d nada=%d (cartao=%d)\n", (int)off, (int)skipped, (int)nothing, s_menu_save_status);
        }
        s_menu_selection = sel;
    }
    s_menu_save_slot = MEMCARD_SLOT_0;
    s_menu_save_checked = false;
    TitleMenu_CheckSave();
}

/* STARTROOMTEST: o Novo jogo começou na sala inicial do roteiro (sem sala inicial, na primeira do rooms.json) */
static void Ps1_StartRoomSelfTest(void) {
    const RoomDefinition *r = SceneManager_GetActiveRoom();
    uint32_t want = g_GameFlow.start_room != 0 ? g_GameFlow.start_room : FirstRoomId();
    if (r && r->id == want && s_game_state == GAME_STATE_PLAYING) {
        printf("PS1ENGINE:STARTROOMTEST OK novo jogo na sala=%u (roteiro: %u; primeira da lista: %u)\n", (unsigned)r->id,
               (unsigned)g_GameFlow.start_room, (unsigned)FirstRoomId());
    } else {
        printf("PS1ENGINE:STARTROOMTEST FAIL sala=%u esperada=%u estado=%d\n", r ? (unsigned)r->id : 0u, (unsigned)want, (int)s_game_state);
    }
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#if defined(PS1_SELFTEST_GAMEPLAY) && SCREEN_WIDTH_COUNT > 1
/*
 * RESTEST: a resolução escolhida no jogo (Opções). No quadro 260 troca para a maior largura liberada (como a tela de
 * Opções faz); no 264 confere no hardware: o modo da GPU (GPUSTAT bits 16..18: 256=0, 320=1, 512=2, 640=3; 368 = bit
 * 16), os ambientes de vídeo com a largura nova e a tela pintada até a borda da direita (x = largura - 4). A foto da
 * tela sai com o nome "resolucao". Depois volta para a largura do roteiro.
 */
static uint32_t s_res_frame;

static void Ps1_ResolutionSelfTest(uint32_t frame) {
    if (frame == 260u && s_game_state == GAME_STATE_PLAYING) {
        g_Options.width = (uint8_t)(SCREEN_WIDTH_COUNT - 1);
        Options_Apply();
        s_res_frame = frame + 4u;
        FlowShot(s_res_frame, "resolucao");
        return;
    }
    if (s_res_frame == 0u || frame != s_res_frame) return;
    int32_t w = SCREEN_W;
    uint32_t stat = GPU_GP1;
    uint32_t h1 = (stat >> 17) & 3u, h2 = (stat >> 16) & 1u;
    bool mode = (w == 256 && h2 == 0 && h1 == 0) || (w == 320 && h2 == 0 && h1 == 1) || (w == 368 && h2 == 1) ||
                (w == 512 && h2 == 0 && h1 == 2) || (w == 640 && h2 == 0 && h1 == 3);
    const DRAWENV *de = &s_draw_env[s_active_buf ^ 1];
    static uint16_t edge[2] PS1_ALIGNED4; /* o DMA (StoreImage) move palavras de 32 bits */
    RECT r;
    setRECT(&r, (int16_t)(de->clip.x + w - 4), (int16_t)(de->clip.y + 120), 2, 1);
    DrawSync(0);
    StoreImage(&r, (uint32_t *)edge);
    DrawSync(0);
    bool envs = s_disp_env[0].disp.w == w && s_disp_env[1].disp.w == w && de->clip.w == w;
    bool painted = (edge[0] & 0x7FFFu) != 0u;
    if (mode && envs && painted && w == SCREEN_W_MAX) {
        printf("PS1ENGINE:RESTEST OK tela %dx%d no jogo: GPU no modo %u/%u, ambientes com %d, pintada ate x=%d (cor %04X)\n", (int)w,
               (int)SCREEN_H, (unsigned)h1, (unsigned)h2, (int)w, (int)(w - 4), (unsigned)edge[0]);
    } else {
        printf("PS1ENGINE:RESTEST FAIL largura=%d modo=%d (%u/%u) ambientes=%d pintada=%d (cor %04X)\n", (int)w, (int)mode, (unsigned)h1,
               (unsigned)h2, (int)envs, (int)painted, (unsigned)edge[0]);
    }
    g_Options.width = 0;
    Options_Apply();
    s_res_frame = 0u;
}
#endif /* #if defined(PS1_SELFTEST_GAMEPLAY) && SCREEN_WIDTH_COUNT > 1 */

#ifdef PS1_SELFTEST_GAMEPLAY
/* C2: trocar os botões: o CORRER pega o botão do EXAMINAR (os dois trocam), o controle com esse botão corre, o START é
 * recusado, e o que vai para o cartão volta igual */
static void Ps1_RemapSelfTest(void) {
    Input_ResetBindings();
    uint16_t correr = Input_Binding(ACT_CORRER), exam = Input_Binding(ACT_INTERAGIR);
    if (!correr || !exam || (correr & (correr - 1u)) || (exam & (exam - 1u)) || !Input_Rebind(ACT_CORRER, exam)) {
        printf("PS1ENGINE:REMAPTEST SKIP o projeto nao tem CORRER e EXAMINAR com um botao cada (ou nao podem trocar)\n");
        Input_ResetBindings();
        return;
    }
    bool troca = Input_Binding(ACT_CORRER) == exam && Input_Binding(ACT_INTERAGIR) == correr;
    GameInput in;
    memset(&in, 0, sizeof(in));
    PADTYPE pad;
    memset(&pad, 0, sizeof(pad));
    pad.type = PAD_ID_DIGITAL;
    pad.btn = (uint16_t)~exam;
    Input_Update(&in, &pad);
    bool corre = Input_Held(&in, ACT_CORRER) && !Input_Held(&in, ACT_INTERAGIR);
    bool recusa = !Input_Rebind(ACT_CORRER, PAD_START);
    uint16_t sv[INPUT_REMAP_COUNT];
    Input_GetRemap(sv);
    Input_ResetBindings();
    bool volta = Input_Binding(ACT_CORRER) == correr;
    bool cartao = Input_SetRemap(sv) && Input_Binding(ACT_CORRER) == exam;
    Input_ResetBindings();
    bool ok = troca && corre && recusa && volta && cartao;
    printf("PS1ENGINE:REMAPTEST %s troca=%d corre=%d recusa_start=%d padrao=%d cartao=%d (CORRER %s)\n", ok ? "OK" : "FAIL", (int)troca,
           (int)corre, (int)recusa, (int)volta, (int)cartao, Input_ButtonName(ACT_CORRER));
}

/* EF62: o reset pelo controle (L1+L2+R1+R2+START+SELECT) pede a volta ao título (o ACT_TITULO, START+SELECT de fábrica);
 * o START sozinho, não */
static void Ps1_ResetSelfTest(void) {
    Input_ResetBindings();
    GameInput in;
    PADTYPE pad;
    memset(&pad, 0, sizeof(pad));
    pad.type = PAD_ID_DIGITAL;
    memset(&in, 0, sizeof(in));
    pad.btn = (uint16_t)~(PAD_L1 | PAD_L2 | PAD_R1 | PAD_R2 | PAD_START | PAD_SELECT);
    Input_Update(&in, &pad);
    bool combinacao = Input_Held(&in, ACT_TITULO) != 0;
    memset(&in, 0, sizeof(in));
    pad.btn = (uint16_t)~PAD_START;
    Input_Update(&in, &pad);
    bool so_start = Input_Held(&in, ACT_TITULO) != 0;
    printf("PS1ENGINE:RESETTEST %s combinacao=%d so_start=%d (TITULO %s)\n", combinacao && !so_start ? "OK" : "FAIL",
           (int)combinacao, (int)so_start, Input_ButtonName(ACT_TITULO));
}

/* G5: a granulação: desligada não põe nada; na força 50 põe os pontos (metade de GRAIN_MAX) com os 2 modos de mistura e
 * cabe no buffer; o custo da GPU medido na tela inteira */
static void Ps1_GrainSelfTest(void) {
    static uint32_t ot[2];
    static uint8_t pool[(GRAIN_MAX + 4) * (sizeof(TILE) + sizeof(DR_TPAGE))] __attribute__((aligned(4)));
    uint8_t antes = ScreenFx_GrainStrength();
    uint32_t off = 0;
    ClearOTagR(ot, 2);
    ScreenFx_Grain(0);
    uint32_t nada = ScreenFx_GrainDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H);
    ScreenFx_Grain(50);
    off = 0;
    uint32_t meio = ScreenFx_GrainDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H);
    ScreenFx_Grain(antes);
    /* 24 pontos e os 2 modos (2 DR_TPAGE), mais o risco e o tremor quando calham */
    bool ok = nada == 0 && meio >= GRAIN_MAX / 2 + 2 && meio <= GRAIN_MAX / 2 + 5 && off <= sizeof(pool);
    printf("PS1ENGINE:GRAINTEST %s desligada=%u forca50=%u primitivas (%u bytes); a forca do roteiro %u\n", ok ? "OK" : "FAIL",
           (unsigned)nada, (unsigned)meio, (unsigned)off, (unsigned)antes);
}

/* C1: a vibração: ligada, a leitura própria pelo SIO0 destrava os motores (o 4Dh responde F3h 5Ah), grava o buffer do
 * controle igual ao leitor da BIOS (estado 0, id 41h digital ou 73h analógico), o tremor vale a força pedida e acaba no
 * tempo; desligada, o leitor da BIOS volta */
static void Ps1_VibraSelfTest(void) {
    Vibra_Ligar(true);
    for (int i = 0; i < 4; i++) VSync(0);
    uint8_t id = Vibra_UltimoId();
    bool destravou = Vibra_Destravou();
    bool leitura = s_pad_buff[0][0] == 0 && (s_pad_buff[0][1] == 0x41 || s_pad_buff[0][1] == 0x73);
    Vibra_Pulso(200, 100, true);
    uint8_t forca = Vibra_MotorGrande();
    for (int i = 0; i < 12; i++) VSync(0);
    uint8_t depois = Vibra_MotorGrande();
    Vibra_Ligar(false);
    s_pad_buff[0][0] = 0xFF;
    for (int i = 0; i < 3; i++) VSync(0);
    bool bios = s_pad_buff[0][0] == 0 && !Vibra_Ligada();
    bool ok = destravou && leitura && forca == 200 && depois == 0 && bios;
    printf("PS1ENGINE:VIBRATEST %s id=%02X destravou=%d leitura=%d forca=%u depois=%u bios=%d\n", ok ? "OK" : "FAIL", (unsigned)id,
           (int)destravou, (int)leitura, (unsigned)forca, (unsigned)depois, (int)bios);
}

/* G2: o escurecer da troca de câmera: começa no preto (255), cai em linha reta e apaga no tempo pedido; apagado, nada
 * é desenhado */
static void Ps1_CamCutSelfTest(void) {
    static uint32_t ot[2];
    static uint8_t pool[sizeof(TILE) + sizeof(DR_TPAGE)] __attribute__((aligned(4)));
    uint32_t off = 0;
    ClearOTagR(ot, 2);
    ScreenFx_CutDark(10);
    uint8_t l0 = ScreenFx_CutLevel();
    uint32_t p0 = ScreenFx_CutDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H, 5);
    uint8_t l5 = ScreenFx_CutLevel();
    off = 0;
    ScreenFx_CutDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H, 5);
    uint8_t l10 = ScreenFx_CutLevel();
    off = 0;
    uint32_t p10 = ScreenFx_CutDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H, 1);
    bool ok = l0 == 255 && p0 == 2 && l5 == 127 && l10 == 0 && p10 == 0;
    printf("PS1ENGINE:CAMCUTTEST %s nivel %u -> %u -> %u, primitivas %u e %u; o roteiro: %s\n", ok ? "OK" : "FAIL", (unsigned)l0, (unsigned)l5,
           (unsigned)l10, (unsigned)p0, (unsigned)p10, g_GameFlow.camera_cut ? "escurecer" : "corte seco");
}

/* F3 (28/11/2026): o arame e a VRAM do menu de depuração, desenhados de verdade numa área de 32 x 32 fora da tela (a mesma
 * do TJUNCTEST) e lidos de volta (StoreImage). O arame: uma caixa de 10 cm a 2 m na frente de uma câmera parada; as
 * linhas verdes acendem pixels e o meio da caixa fica vazio. A VRAM: a página do canto (0, 0), onde fica a tela, reduzida
 * para 32 x 32, mostra mais de uma cor. */
#ifdef PS1_SELFTEST_GAMEPLAY
static void Ps1_DebugVisSelfTest(void) {
    /* tudo na s_teste_area (sem BSS novo: com 19 KB a mais o build de teste do herói editado quebrava no boot): a tabela
     * de ordem (1024; a caixa fica em z/4 < 600), as primitivas e a leitura da VRAM */
    enum { DBGV_OT = 1024, DBGV_POOL = 64 * sizeof(LINE_F2) + 8 * sizeof(POLY_FT4) };
    uint32_t *ot = s_teste_area;
    uint8_t *pool = (uint8_t *)(s_teste_area + DBGV_OT);
    uint32_t *rb = s_teste_area + DBGV_OT + DBGV_POOL / 4;
    /* a caixa de 10 cm (x e y de -5 a 5 cm) de 1,8 a 2,2 m na frente da câmera (x0 z0 x1 z1 y0 y1): uns 14 px na tela,
     * dentro da área de 32 x 32 (a de 40 cm passava de 50 px e caía toda fora) */
    static const RoomCollider caixa = { -51, 1843, 51, 2253, -51, 51, 0, 0 };
    RoomDefinition sala;
    memset(&sala, 0, sizeof sala);
    sala.colliders = &caixa;
    sala.collider_count = 1;
    MATRIX v = { { { 4096, 0, 0 }, { 0, 4096, 0 }, { 0, 0, 4096 } }, { 0, 0, 0 } }; /* a câmera na origem, olhando +z */
    DRAWENV env;
    SetDefDrawEnv(&env, 736, 320, 32, 32);
    SetGeomOffset(16, 16); /* o meio da imagem no meio da área (como no TJUNCTEST); volta no fim */
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    PutDrawEnv(&env);
    DrawSync(0);
    ClearOTagR(ot, DBGV_OT);
    uint32_t off = 0, linhas = Dbg_Arame(&sala, &v, ot, DBGV_OT, pool, &off, DBGV_POOL);
    const LINE_F2 *l0 = (const LINE_F2 *)pool; /* a 1ª linha, para o relato */
    int16_t lx = l0->x0, ly = l0->y0;
    DrawOTag(ot + DBGV_OT - 1);
    DrawSync(0);
    RECT rr = { 736, 320, 32, 32 };
    StoreImage(&rr, rb);
    DrawSync(0);
    const uint16_t *px = (const uint16_t *)rb;
    uint32_t verdes = 0;
    for (int i = 0; i < 32 * 32; i++) verdes += (px[i] & 0x7FFF) != 0 && ((px[i] >> 5) & 31) > ((px[i] >> 10) & 31);
    bool meio_vazio = (px[16 * 32 + 16] & 0x7FFF) == 0;
    /* a VRAM reduzida: a página (0, 0) em 32 x 32 */
    SetDefDrawEnv(&env, 736, 320, 32, 32);
    env.isbg = 1;
    setRGB0(&env, 0, 0, 0);
    PutDrawEnv(&env);
    DrawSync(0);
    ClearOTagR(ot, DBGV_OT);
    off = 0;
    Dbg_Vram(ot, pool, &off, DBGV_POOL, 0, 0, 32);
    DrawOTag(ot + DBGV_OT - 1);
    DrawSync(0);
    StoreImage(&rr, rb);
    DrawSync(0);
    uint16_t primeira = px[0] & 0x7FFF;
    uint32_t outras = 0;
    for (int i = 0; i < 32 * 32; i++) outras += (px[i] & 0x7FFF) != primeira;
    SetGeomOffset(SCREEN_W / 2, SCREEN_H / 2);
    Screen_PutDrawEnv(&s_draw_env[s_active_buf]); /* volta o desenho do jogo */
    bool ok = linhas == 12 && verdes >= 20 && meio_vazio && outras > 0;
    printf("PS1ENGINE:DEBUGVISTEST %s arame: %u linhas (a 1a em %d,%d), %u pixels verdes, o meio %s; VRAM: %u pixels de outra cor na pagina 0\n",
           ok ? "OK" : "FAIL", (unsigned)linhas, (int)lx, (int)ly, (unsigned)verdes, meio_vazio ? "vazio" : "ACESO", (unsigned)outras);
}
#endif

/* EF57 (28/11/2026): o tempo de jogo do save, que gravava sempre 0. Do quadro 240 ao 300, jogando, o s_tempo_vbl soma
 * os vblanks (a pausa não conta, então nunca passa dos vblanks do relógio); o save leva TempoJogoSegundos(), o mesmo
 * das duas gravações, e a volta do save (segundos x VideoHz) não passa do tempo de verdade. */
static void Ps1_TempoSelfTest(uint32_t frame) {
    static uint32_t t0, v0;
    static bool jogando0;
    if (frame == 240u) {
        t0 = s_tempo_vbl;
        v0 = (uint32_t)VSync(-1);
        jogando0 = s_game_state == GAME_STATE_PLAYING;
        return;
    }
    if (!jogando0 || s_game_state != GAME_STATE_PLAYING) {
        printf("PS1ENGINE:TEMPOTEST SKIP o jogo nao estava jogando do quadro 240 ao 300\n");
        return;
    }
    uint32_t dt = s_tempo_vbl - t0, dv = (uint32_t)VSync(-1) - v0, seg = TempoJogoSegundos();
    bool ok = s_tempo_vbl > 0u && dt > 0u && dt <= dv && seg == s_tempo_vbl / VideoHz() && seg * VideoHz() <= s_tempo_vbl;
    printf("PS1ENGINE:TEMPOTEST %s o tempo jogado subiu %u vblanks em %u do relogio; o save grava %u s (de %u vblanks a %u Hz)\n",
           ok ? "OK" : "FAIL", (unsigned)dt, (unsigned)dv, (unsigned)seg, (unsigned)s_tempo_vbl, (unsigned)VideoHz());
}

/* G7: a legenda na cor de quem fala (o vermelho domina a 1ª letra) e o tremor (a mesma letra em outro lugar 60 ms
 * depois) */
static void Ps1_CutTextSelfTest(void) {
    static uint32_t ot[2];
    static uint8_t pool[48 * sizeof(POLY_GT4)] __attribute__((aligned(4)));
    static const char *const linhas[2] = { "OTIS:", "SAIA DAQUI" };
    CutText t;
    memset(&t, 0, sizeof(t));
    t.flags = CUT_TEXT_COLOR;
    t.rgb[0] = 200, t.rgb[1] = 40, t.rgb[2] = 40;
    uint32_t off = 0;
    ClearOTagR(ot, 2);
    if (!Cutscene_DrawText(ot, pool, &off, sizeof(pool), &t, linhas, 2, 1000)) {
        printf("PS1ENGINE:CUTTEXTTEST OK o projeto sem o estilo Legenda (a fonte da BIOS, sem cor)\n");
        return;
    }
    const POLY_GT4 *p = (const POLY_GT4 *)pool;
    bool cor = off > 0 && p->r0 > 2u * p->g0 && p->r0 > 2u * p->b0;
    uint8_t r = p->r0, g = p->g0;
    t.flags = CUT_TEXT_SHAKE;
    off = 0;
    Cutscene_DrawText(ot, pool, &off, sizeof(pool), &t, linhas, 2, 0);
    int16_t x0 = p->x0, y0 = p->y0;
    off = 0;
    Cutscene_DrawText(ot, pool, &off, sizeof(pool), &t, linhas, 2, 60);
    bool treme = off > 0 && (p->x0 != x0 || p->y0 != y0);
    bool ok = cor && treme;
    printf("PS1ENGINE:CUTTEXTTEST %s cor=%d (r %u g %u) treme=%d (%d,%d -> %d,%d)\n", ok ? "OK" : "FAIL", (int)cor, (unsigned)r, (unsigned)g,
           (int)treme, x0, y0, p->x0, p->y0);
}

/* G6: as partículas de impacto: o tiro que acerta espirra sangue, cada tipo nasce na quantidade dele, aparece na tela
 * (desenhadas pela câmera da sala), cai e some no tempo; a sala nova começa sem nenhuma */
static void Ps1_ImpactSelfTest(void) {
    uint32_t *ot = s_teste_area; /* a área dos autotestes (o HUDTEST já terminou) */
    static uint8_t pool[IMPACT_MAX * (sizeof(TILE) + sizeof(DR_TPAGE))] __attribute__((aligned(4)));
    Impact_Clear();
    /* 2 m à frente da câmera da sala, na altura do peito */
    const MATRIX *v = RoomRender_View();
    const int32_t cx = -(((int32_t)v->m[0][0] * v->t[0] + (int32_t)v->m[1][0] * v->t[1] + (int32_t)v->m[2][0] * v->t[2]) >> 12);
    const int32_t cy = -(((int32_t)v->m[0][1] * v->t[0] + (int32_t)v->m[1][1] * v->t[1] + (int32_t)v->m[2][1] * v->t[2]) >> 12);
    const int32_t cz = -(((int32_t)v->m[0][2] * v->t[0] + (int32_t)v->m[1][2] * v->t[1] + (int32_t)v->m[2][2] * v->t[2]) >> 12);
    int32_t x = cx + ((v->m[2][0] * 2048) >> 12), y = cy + ((v->m[2][1] * 2048) >> 12), z = cz + ((v->m[2][2] * 2048) >> 12);
    if (y > -200) y = -200; /* acima do chão */
    Impact_Spawn(IMPACT_SANGUE, x, y, z);
    uint32_t sangue = Impact_Alive();
    Impact_Spawn(IMPACT_FAISCA, x, y, z);
    Impact_Spawn(IMPACT_POEIRA, x, y, z);
    uint32_t todos = Impact_Alive();
    uint32_t off = 0;
    ClearOTagR(ot, OT_LENGTH);
    uint32_t prims = Impact_Draw(v, ot, OT_LENGTH, pool, &off, sizeof(pool), 1);
    for (int i = 0; i < 30; i++) Impact_Draw(NULL, NULL, 0, NULL, NULL, 0, 4); /* 2 s */
    uint32_t depois = Impact_Alive();
    Impact_Clear();
    bool ok = sangue == 8u && todos == 18u && prims >= 8u && off <= sizeof(pool) && depois == 0u && Impact_Alive() == 0u;
    printf("PS1ENGINE:IMPACTTEST %s sangue=%u todos=%u primitivas=%u (%u bytes) depois_de_2s=%u\n", ok ? "OK" : "FAIL", (unsigned)sangue,
           (unsigned)todos, (unsigned)prims, (unsigned)off, (unsigned)depois);
    /* Itens 12-15/15 (modernizacao PS1 Q12, zero float, zero malloc) */
    {
        char m[128];
        int f_ok = Feel_SelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:FEELTEST %s %s\n", f_ok ? "OK" : "FAIL", m);
        int a_ok = Atmosphere_VisualSelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:ATMOVISUALTEST %s %s\n", a_ok ? "OK" : "FAIL", m);
        int u_ok = ScreenFx_UiSelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:SFXUIFXTEST %s %s\n", u_ok ? "OK" : "FAIL", m);
        int v_ok = Impact_VfxSelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:VFXTEST %s %s\n", v_ok ? "OK" : "FAIL", m);
        int q_ok = Ps1AnimQ15_SelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:ANIMQ15TEST %s %s\n", q_ok ? "OK" : "FAIL", m);
        int da_ok = Decal_AtlasSelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:DECALATLASTEST %s %s\n", da_ok ? "OK" : "FAIL", m);
        int rz_ok = SPU_ReverbZoneSelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:REVERBZONETEST %s %s\n", rz_ok ? "OK" : "FAIL", m);
        int ob_ok = Ps1Obb_SelfTest(m, (int)sizeof(m));
        printf("PS1ENGINE:OBBTEST %s %s\n", ob_ok ? "OK" : "FAIL", m);
    }
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
#ifdef PS1_SELFTEST_GAMEPLAY
/* PERFBARTEST (30/10): a barra do painel: 1 quadro de CPU = meia barra, 2 quadros de GPU = a barra inteira, mais que
 * isso não passa do alto; 5 retângulos (o fundo, as 2 barras e as 2 marcas) */
static void Ps1_PerfBarSelfTest(void) {
    uint16_t c0 = s_dbg_cpu, g0 = s_dbg_gpu;
    uint32_t lines = VideoHz() == 50u ? PROFILER_LINES_PER_FRAME_PAL : PROFILER_LINES_PER_FRAME_NTSC;
    uint32_t *ot = s_teste_area;
    uint8_t *pool = (uint8_t *)(s_teste_area + 4);
    uint32_t off = 0;
    int hc = 0, hg = 0, hc2 = 0, hg2 = 0;
    ClearOTagR(ot, 4);
    s_dbg_cpu = (uint16_t)lines;
    s_dbg_gpu = (uint16_t)(2u * lines);
    DebugOverlay_Bars(ot, pool, &off, 1024, &hc, &hg);
    uint32_t prims = off / sizeof(TILE);
    s_dbg_cpu = 0;
    s_dbg_gpu = 9000; /* um quadro muito lento: a barra para no alto */
    uint32_t off2 = 0;
    DebugOverlay_Bars(ot, pool, &off2, 1024, &hc2, &hg2);
    s_dbg_cpu = c0;
    s_dbg_gpu = g0;
    int alt = SY(BARRA_Y1) - SY(BARRA_Y0);
    bool ok = hc == alt / 2 && hg == alt && hc2 == 0 && hg2 == alt && prims == 5u;
    printf(ok ? "PS1ENGINE:PERFBARTEST OK 1 quadro de CPU = %d de %d pixels, 2 de GPU = %d (a barra inteira), o lento %d/%d (para no alto); %u retangulos\n"
              : "PS1ENGINE:PERFBARTEST FAIL cpu=%d de %d gpu=%d lento=%d/%d retangulos=%u\n",
           hc, alt, hg, hc2, hg2, (unsigned)prims);
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

#ifdef PS1_SELFTEST_GAMEPLAY
/* G9: o caderno: a sala visitada conta uma vez, a nota lida entra uma vez, um save de outro jogo é recusado e a tela
 * folheia e fecha */
static void Ps1_CadernoSelfTest(void) {
    CadernoDados copia = *Caderno_Dados();
    Caderno_NovoJogo();
    Caderno_Sala(&g_WorldRooms[0]);
    Caderno_Sala(&g_WorldRooms[0]);
    bool sala = Caderno_SalasVistas() == 1u;
    /* a 1ª mensagem de sala do jogo */
    int32_t rs = -1, is = -1;
    for (uint32_t r = 0; r < g_WorldRoomCount && rs < 0; r++) {
        for (uint32_t i = 0; i < g_WorldRooms[r].interaction_count && i < 16u; i++) {
            if (g_WorldRooms[r].interactions[i].kind == 0) {
                rs = (int32_t)r, is = (int32_t)i;
                break;
            }
        }
    }
    bool nota = true;
    if (rs >= 0) {
        Caderno_Nota(&g_WorldRooms[rs], (uint32_t)is);
        Caderno_Nota(&g_WorldRooms[rs], (uint32_t)is);
        nota = Caderno_Dados()->notas_n == 1u && Caderno_Dados()->notas[0] == (uint16_t)(rs * 16 + is);
    }
    CadernoDados ruim = *Caderno_Dados();
    ruim.notas[0] = (uint16_t)(g_WorldRoomCount * 16u + 3u);
    ruim.notas_n = 1;
    bool recusa = !Caderno_Carregar(&ruim);
    Caderno_Abrir(true);
    Caderno_Botoes(PAD_RIGHT);
    uint32_t pagina = Caderno_Pagina();
    Caderno_Botoes(PAD_CROSS);
    bool tela = pagina == 1u && !Caderno_Aberto(); /* 30/10: a página 1 é o mapa; a direita vai para a das salas */
    /* MAPA (30/10): o mapa da sala ativa num OT de 4 e no resto da área de teste: o piso, o fundo e a seta; virado para o
     * +Z (yaw 0) a ponta fica acima da base, virado para o +X (1024) fica à direita */
    const RoomDefinition *ms = SceneManager_GetActiveRoom();
    uint32_t mot = 0, mprims = 0;
    int32_t tx = 0, ty = 0, bx = 0, by = 0, tx2 = 0, ty2 = 0, bx2 = 0, by2 = 0;
    if (ms) {
        uint32_t *mo = s_teste_area;
        ClearOTagR(mo, 4);
        int32_t mx = ms->aabbs && ms->aabb_count ? (ms->aabbs[0].min.vx + ms->aabbs[0].max.vx) / 2 : 0;
        int32_t mz = ms->aabbs && ms->aabb_count ? (ms->aabbs[0].min.vz + ms->aabbs[0].max.vz) / 2 : 0;
        mprims = Caderno_DesenharMapa(mo, (uint8_t *)(s_teste_area + 4), &mot, sizeof(s_teste_area) - 16u, ms, mx, mz, 0);
        Caderno_MapaSeta(&tx, &ty, &bx, &by);
        uint32_t mot2 = 0;
        Caderno_DesenharMapa(mo, (uint8_t *)(s_teste_area + 4), &mot2, sizeof(s_teste_area) - 16u, ms, mx, mz, 1024);
        Caderno_MapaSeta(&tx2, &ty2, &bx2, &by2);
    }
    bool mapa = !ms || (mprims >= 3u && ty < by && tx == bx && tx2 > bx2 && ty2 == by2 && tx >= SX(MAPA_X0) && tx <= SX(MAPA_X0 + MAPA_W));
    printf("PS1ENGINE:MAPATEST %s sala %u: %u primitivas (%u bytes), seta norte (%d,%d)->(%d,%d), leste (%d,%d)->(%d,%d)\n", mapa ? "OK" : "FAIL",
           ms ? (unsigned)ms->id : 0u, (unsigned)mprims, (unsigned)mot, (int)bx, (int)by, (int)tx, (int)ty, (int)bx2, (int)by2, (int)tx2, (int)ty2);
    Caderno_NovoJogo();
    Caderno_Carregar(&copia);
    bool ok = sala && nota && recusa && tela;
    printf("PS1ENGINE:CADERNOTEST %s sala=%d nota=%d (sala %d, interacao %d) recusa=%d tela=%d\n", ok ? "OK" : "FAIL", (int)sala, (int)nota, (int)rs,
           (int)is, (int)recusa, (int)tela);
}

/* G8: o esconderijo: escondido, o golpe não pega; fora, pega; a vista tem as 4 faixas pretas e deixa as 3 frestas */
static void Ps1_HideSelfTest(void) {
    static uint32_t ot[2];
    static uint8_t pool[4 * sizeof(TILE)] __attribute__((aligned(4)));
    int32_t vida = Combat_PlayerHealth();
    Combat_SetHidden(true);
    bool salvo = !Combat_DamagePlayer(10, false) && Combat_PlayerHealth() == vida;
    Combat_SetHidden(false);
    bool pega = Combat_DamagePlayer(10, false) && Combat_PlayerHealth() == vida - Options_ScaleDamage(10);
    Combat_SetPlayerHealth(vida);
    uint32_t off = 0;
    ClearOTagR(ot, 2);
    uint32_t n = ScreenFx_SlitsDraw(ot, pool, &off, sizeof(pool), (int16_t)SCREEN_W, (int16_t)SCREEN_H);
    const TILE *t = (const TILE *)pool;
    int32_t preto = 0;
    for (uint32_t i = 0; i < n; i++) preto += t[i].h;
    int32_t frestas = (int32_t)SCREEN_H - preto;
    bool vista = n == 4u && frestas >= 6 && frestas <= (int32_t)SCREEN_H / 6;
    bool ok = salvo && pega && vista;
    printf("PS1ENGINE:HIDETEST %s escondido_salvo=%d fora_pega=%d faixas=%u frestas=%d linhas\n", ok ? "OK" : "FAIL", (int)salvo, (int)pega,
           (unsigned)n, (int)frestas);
}

/* G10: a mira: o tiro reto pega a caixa à frente na distância certa e erra a de lado e a de cima; a cabeça pega com a
 * mira alta e não com a do peito */
static void Ps1_AimSelfTest(void) {
    RoomAABB b;
    b.min.vx = 1000, b.max.vx = 2000, b.min.vz = -500, b.max.vz = 500, b.min.vy = -3000, b.max.vy = 0;
    int32_t frente = Combat_RayBox(&b, 0, -1382, 0, 4096, 0);
    int32_t lado = Combat_RayBox(&b, 0, -1382, 0, 0, 4096);
    int32_t alto = Combat_RayBox(&b, 0, -4000, 0, 4096, 0);
    int32_t diag = Combat_RayBox(&b, 0, -1382, 0, 2896, 2896); /* 45 graus: entra pelo lado de x = 1000 em z = 1000? não: z passa de 500 */
    /* um inimigo de 1,8 m (meia altura 922) com raio 300: a mira alta (1,66 m) pega a cabeça, a do peito não */
    bool cabeca = Combat_IsHeadshot(0, 922, 300, -1700), peito = Combat_IsHeadshot(0, 922, 300, -1382);
    bool ok = frente == 1000 && lado == -1 && alto == -1 && diag == -1 && cabeca && !peito;
    printf("PS1ENGINE:AIMTEST %s frente=%d lado=%d alto=%d diagonal=%d cabeca=%d peito=%d\n", ok ? "OK" : "FAIL", (int)frente, (int)lado, (int)alto,
           (int)diag, (int)cabeca, (int)peito);
}

/* Bloco 4 (29/10): os sensores e as ações novas da IA. (1) A cobertura: o ponto atrás da caixa de pé, do outro lado do
 * jogador; o piso baixo e a parede grande não contam. (2) O tiro de longe: 90% de perto, 60% na metade da visão, 30% no
 * fim. (3) O barulho: o tiro se ouve a 10 m e não a 20 m; correndo, a 5 m e não a 7 m; andando, a 2 m e não a 3 m;
 * parado, nada. (4) O perseguidor: o jogador sai da sala com ele no encalço; na sala nova ele entra pela porta 3 s
 * depois (com o jogador já longe dela) com a vida que tinha. */
static void Ps1_AiSenseSelfTest(void) {
    static RoomCollider boxes[3];
    static RoomDefinition room;
    memset(&room, 0, sizeof(room));
    memset(boxes, 0, sizeof(boxes));
    boxes[0] = (RoomCollider){ 2560, -512, 3584, 512, -1229, 0, 0, 0 };     /* o caixote de 1 x 1 m, 1,2 m de altura */
    boxes[1] = (RoomCollider){ -1024, -1024, 1024, 1024, -102, 0, 0, 0 };   /* um degrau de 10 cm: não esconde */
    boxes[2] = (RoomCollider){ -9000, 6000, 9000, 6400, -3000, 0, 0, 0 };   /* a parede de 18 m: não é cobertura */
    room.colliders = boxes;
    room.collider_count = 3;
    int32_t cx = 0, cz = 0;
    int32_t cd = Combat_CoverPoint(&room, 0, 0, -3000, 0, &cx, &cz);
    bool cobre = cd > 2900 && cd < 3200 && cx > 3584 && cx < 4100 && cz > -100 && cz < 100;
    bool chance = Combat_ShootChance(0, 8192) == 90 && Combat_ShootChance(4096, 8192) == 60 && Combat_ShootChance(9000, 8192) == 30;
    /* (3) */
    Combat_Init(100);
    Combat_Update(NULL, 0, 0, 0, 0, 4096, true, 1, 60);
    bool tiro = Combat_HeardAt(10240) == 2 && Combat_HeardAt(20480) == 0;
    for (int f = 0; f < 60; f++) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60); /* o tiro passa */
    int32_t x = 0;
    for (int f = 0; f < 5; f++) Combat_Update(NULL, x += 100, 0, 0, 0, 4096, false, 1, 60); /* 6 m/s */
    bool corre = Combat_HeardAt(5120) == 1 && Combat_HeardAt(7168) == 0;
    for (int f = 0; f < 5; f++) Combat_Update(NULL, x += 15, 0, 0, 0, 4096, false, 1, 60); /* 0,9 m/s */
    bool anda = Combat_HeardAt(2048) == 1 && Combat_HeardAt(3072) == 0;
    Combat_Update(NULL, x, 0, 0, 0, 4096, false, 1, 60);
    bool quieto = Combat_HeardAt(512) == 0;
    /* (4) */
    bool segue = false;
    const CharModel *enemy = NULL;
    for (uint32_t i = 0; i < g_CharacterCount && !enemy; i++)
        if (g_Characters[i].profile.role == CHAR_ROLE_INIMIGO) enemy = &g_Characters[i];
    if (enemy) {
        Combat_Init(100);
        int k = Combat_SpawnEnemy(enemy, 0, 0, 2048, 0, -4096);
        Combat_DebugSetEnemyHealth((uint32_t)k, 37);
        Combat_DebugSetStalk((uint32_t)k);
        static RoomDefinition nova;
        memset(&nova, 0, sizeof(nova));
        Combat_EnterRoom(&nova);
        uint32_t espera = 0;
        bool pendente = Combat_StalkerPending(&espera) == enemy && espera == COMBAT_PERSEGUE_MS;
        Combat_Update(&nova, 1000, 0, 1000, 0, 4096, false, 1, 60);              /* chegou pela porta (1 m, 1 m) */
        for (int f = 0; f < 120; f++) Combat_Update(&nova, 1000, 0, 1000 + f * 30, 0, 4096, false, 1, 60);
        bool cedo = Combat_EnemyCount() == 0u;                                     /* 2 s: ainda não */
        /* até ele entrar: o lugar dele no quadro em que entra (já anda um passo atrás do jogador no mesmo quadro) */
        int32_t ex = 0, ez = 0;
        for (int f = 0; f < 90 && Combat_EnemyCount() == 0u; f++) {
            Combat_Update(&nova, 1000, 0, 4600, 0, 4096, false, 1, 60);
            if (Combat_EnemyCount() == 1u) {
                ex = Combat_GetEnemy(0)->x;
                ez = Combat_GetEnemy(0)->z;
            }
        }
        const Enemy *e = Combat_GetEnemy(0);
        int32_t ddx = ex - 1000, ddz = ez - 1000;
        segue = pendente && cedo && Combat_EnemyCount() == 1u && e && e->model == enemy && e->health == 37 && ddx * ddx + ddz * ddz < 200 * 200 &&
                Combat_StalkerPending(NULL) == NULL;
        Combat_Init(100);
    }
    bool ok = cobre && chance && tiro && corre && anda && quieto && (segue || !enemy);
    printf("PS1ENGINE:AISENSETEST %s cobertura=%d (%d,%d) chance=%d tiro=%d correndo=%d andando=%d parado=%d perseguidor=%d%s\n", ok ? "OK" : "FAIL",
           (int)cd, (int)cx, (int)cz, (int)chance, (int)tiro, (int)corre, (int)anda, (int)quieto, (int)segue, enemy ? "" : " (sem inimigo)");
}

/* Bloco 3 (29/10): os NPCs. (1) O parado não sai do lugar em 10 s; o da caixa anda e nunca sai dela. (2) A cabeça vira
 * para o jogador a 1,8 m (o ângulo dele), fica no limite de 70 graus com ele atrás e volta para a frente com ele longe.
 * (3) "Interagir" de frente a 1 m: o NPC vira para o jogador e fala com o timbre dele; de costas ou longe, não; o NPC
 * sem fala não fala. */
/*
 * NPCSOLIDOTEST (DT-439, 30/10): o jogador que entra no corpo de um NPC sai para fora dele (pelo lado de onde veio, e
 * pela frente do NPC se estava bem em cima), o que está longe não se mexe, e o NPC da caixa para de andar com o
 * jogador encostado.
 */
static void Ps1_NpcSolidSelfTest(void) {
    if (g_CharacterCount == 0) {
        printf("PS1ENGINE:NPCSOLIDOTEST SKIP nenhum personagem em characters_data.c\n");
        return;
    }
    static RoomNpc defs[2];
    memset(defs, 0, sizeof(defs));
    defs[0].character = g_Characters[0].name;
    defs[0].facing_z = 4096;
    defs[1].character = g_Characters[0].name;
    defs[1].position.vx = 8192;
    defs[1].facing_z = 4096;
    defs[1].half_w = 1024;
    defs[1].half_d = 1024;
    Npc_Reset();
    Npc_Spawn(defs, 2);
    const Npc *a = Npc_Get(0), *b = Npc_Get(1);
    int32_t r = a && a->anim.model && a->anim.model->profile.hit_radius > 0 ? a->anim.model->profile.hit_radius : NPC_RAIO;
    int32_t min = r + COLLISION_RADIUS;
    /* (1) 10 cm à direita do NPC: sai para a direita, até a soma dos raios */
    int32_t x = 100, z = 0;
    int empurrou = Npc_PushOut(&x, &z, COLLISION_RADIUS);
    bool lado = empurrou && z == 0 && x >= min - 2 && x <= min + 2;
    /* (2) bem em cima: sai pela frente do NPC (+Z) */
    x = 0;
    z = 0;
    Npc_PushOut(&x, &z, COLLISION_RADIUS);
    bool frente = x == 0 && z >= min - 2;
    /* (3) longe: não mexe */
    x = 3000;
    z = 3000;
    bool longe = !Npc_PushOut(&x, &z, COLLISION_RADIUS) && x == 3000 && z == 3000;
    /* (4) o da caixa andando para quando o jogador encosta */
    bool parou = false;
    for (int f = 0; f < 600 && b && !parou; f++) {
        Npc_Update(NULL, 20 * 1024, 20 * 1024, 1, 60);
        if (b->andando) {
            Npc_Update(NULL, b->x + 200, b->z, 1, 60);
            parou = !b->andando;
        }
    }
    bool ok = a && b && lado && frente && longe && parou;
    printf(ok ? "PS1ENGINE:NPCSOLIDOTEST OK o jogador sai do corpo do NPC (raio %d + %d), pela frente se estava em cima; longe nada; o NPC que anda para com o jogador encostado\n"
              : "PS1ENGINE:NPCSOLIDOTEST FAIL raio=%d+%d lado=%d frente=%d longe=%d parou=%d\n",
           (int)r, (int)COLLISION_RADIUS, lado, frente, longe, parou);
    Npc_Reset();
}

static void Ps1_NpcSelfTest(void) {
    if (!g_CharacterCount) {
        printf("PS1ENGINE:NPCTEST SKIP nenhum personagem em characters_data.c\n");
        return;
    }
    static const char *const fala[2] = { "BOA NOITE.", "VOCE VIU O FAROL?" };
    static RoomNpc defs[2];
    memset(defs, 0, sizeof(defs));
    defs[0].character = g_Characters[0].name;
    defs[0].facing_z = 4096;
    defs[0].timbre = VOZ_IDOSO;
    defs[0].line_count = 2;
    defs[0].lines = fala;
    defs[1].character = g_Characters[0].name;
    defs[1].position.vx = 4096;
    defs[1].position.vz = 4096;
    defs[1].facing_z = 4096;
    defs[1].half_w = 1024;
    defs[1].half_d = 768;
    defs[1].timbre = VOZ_HOMEM;
    Npc_Reset();
    Npc_Spawn(defs, 2);
    bool dois = Npc_Count() == 2u;
    const Npc *a = Npc_Get(0), *b = Npc_Get(1);
    bool parado = true, dentro = true;
    uint32_t andou = 0;
    int32_t bx = b ? b->x : 0, bz = b ? b->z : 0;
    for (int f = 0; f < 600 && a && b; f++) {
        Npc_Update(NULL, 20 * 1024, 20 * 1024, 1, 60);
        if (a->x != 0 || a->z != 0) parado = false;
        if (b->x < 4096 - 1024 || b->x > 4096 + 1024 || b->z < 4096 - 768 || b->z > 4096 + 768) dentro = false;
        if (b->x != bx || b->z != bz) andou++;
        bx = b->x;
        bz = b->z;
    }
    /* (2) */
    for (int f = 0; f < 90; f++) Npc_Update(NULL, 1000, 1500, 1, 60);
    int32_t perto = a ? a->olhar : 0;
    int32_t certo = Combat_Atan2Deg(1000, 1500) * 4096 / 360;
    for (int f = 0; f < 90; f++) Npc_Update(NULL, 0, -2000, 1, 60);
    int32_t atras = a ? a->olhar : 0;
    for (int f = 0; f < 120; f++) Npc_Update(NULL, 0, 6000, 1, 60);
    int32_t longe = a ? a->olhar : 0;
    bool olha = perto > certo - 12 && perto < certo + 12 && (atras > NPC_OLHA_MAX - 12 || atras < -NPC_OLHA_MAX + 12) && longe > -12 && longe < 12;
    /* (3) */
    bool costas = !Npc_TryTalk(0, 1000, 0, 4096);
    bool longe_f = !Npc_TryTalk(0, 3000, 0, -4096);
    bool caixa = !Npc_TryTalk(b ? b->x : 0, b ? b->z - 900 : 0, 0, 4096); /* o da caixa não tem fala */
    bool falou = Npc_TryTalk(0, 1000, 0, -4096) && Interaction_MessageOpen() && Interaction_MessageVoice() == VOZ_IDOSO &&
                 Voz_Falante() == a->anim.model && a->fz > 4000;
    Interaction_CloseMessage();
    Npc_Reset();
    bool ok = dois && parado && dentro && andou > 30u && olha && costas && longe_f && caixa && falou;
    printf("PS1ENGINE:NPCTEST %s npcs=%d parado=%d caixa_dentro=%d andou=%u olhar=%d (certo %d) atras=%d longe=%d de_costas=%d longe=%d sem_fala=%d falou=%d\n",
           ok ? "OK" : "FAIL", (int)dois, (int)parado, (int)dentro, (unsigned)andou, (int)perto, (int)certo, (int)atras, (int)longe,
           (int)costas, (int)longe_f, (int)caixa, (int)falou);
}

/* NPCSEGUETEST (02/11, o Arthur do Hollow Creek): (1) o NPC com NPC_SEGUIR vai atrás do jogador que se afasta 5 m e para
 * entre NPC_SEGUE_PERTO e NPC_SEGUE_LONGE dele, com o corpo virado para ele; (2) com o jogador perto, fica parado;
 * (3) a flag que tira (pad[1]) ligada: o NPC fica fora (não fala, não empurra); desligada, volta. Sem sala: sem a grade e
 * sem as caixas (a conta de andar é a mesma; a colisão é a do Collision_Resolve, já provada no COLLISIONTEST). */
static void Ps1_NpcSegueSelfTest(void) {
    if (!g_CharacterCount) {
        printf("PS1ENGINE:NPCSEGUETEST SKIP nenhum personagem em characters_data.c\n");
        return;
    }
    static const char *const fala[1] = { "VAMOS." };
    static RoomNpc defs[1];
    memset(defs, 0, sizeof(defs));
    defs[0].character = g_Characters[0].name;
    defs[0].facing_z = 4096;
    defs[0].timbre = (uint8_t)(VOZ_HOMEM | NPC_SEGUIR);
    defs[0].line_count = 1;
    defs[0].lines = fala;
    defs[0].pad[1] = 32; /* a flag 32 tira */
    uint32_t flags_antes = Script_Flags();
    Script_SetFlags(flags_antes & ~(1u << 31));
    Npc_Reset();
    Npc_Spawn(defs, 1);
    const Npc *n = Npc_Get(0);
    bool ok = n != NULL;
    int32_t px = 5 * 1024, pz = 0;
    for (int f = 0; f < 300 && n; f++) Npc_Update(NULL, px, pz, 1, 60);
    int32_t dx = n ? px - n->x : 0, dz = n ? pz - n->z : 0;
    uint32_t dist = Combat_Isqrt((uint32_t)(dx * dx + dz * dz));
    bool chegou = dist >= NPC_SEGUE_PERTO - 64 && dist <= NPC_SEGUE_LONGE && n && n->fx > 3500;
    /* (2) perto: parado */
    int32_t x0 = n ? n->x : 0, z0 = n ? n->z : 0;
    for (int f = 0; f < 60 && n; f++) Npc_Update(NULL, x0 + 1024, z0, 1, 60);
    bool parado = n && n->x == x0 && n->z == z0;
    /* (3) a flag que tira */
    Script_SetFlags(flags_antes | (1u << 31));
    Npc_Update(NULL, x0 + 1024, z0, 1, 60);
    int32_t ex = x0 + 400, ez = z0;
    bool fora = n && n->fora && !Npc_TryTalk(x0 + 1000, z0, -4096, 0) && !Npc_PushOut(&ex, &ez, 256);
    Script_SetFlags(flags_antes & ~(1u << 31));
    Npc_Update(NULL, x0 + 1024, z0, 1, 60);
    bool voltou = n && !n->fora && Npc_TryTalk(x0 + 1000, z0, -4096, 0);
    Interaction_CloseMessage();
    /* NPCFLAGTEST (M1): a flag que mostra (pad[0]): desligada, o NPC fica fora; ligada, aparece */
    defs[0].pad[0] = 31;
    defs[0].pad[1] = 0;
    Script_SetFlags(flags_antes & ~(1u << 30));
    Npc_Update(NULL, x0 + 1024, z0, 1, 60);
    bool sem_flag = n && n->fora;
    Script_SetFlags(flags_antes | (1u << 30));
    Npc_Update(NULL, x0 + 1024, z0, 1, 60);
    bool com_flag = n && !n->fora;
    printf("PS1ENGINE:NPCFLAGTEST %s sem_a_flag_fora=%d com_a_flag_aparece=%d\n", sem_flag && com_flag ? "OK" : "FAIL",
           (int)sem_flag, (int)com_flag);
    /* (4) a troca de sala: o que acompanha nasce a 1 m do jogador (no meio da sala), não no lugar dele na cena */
    const RoomDefinition *sr = NULL;
    for (uint32_t r = 0; r < g_WorldRoomCount && !sr; r++)
        for (uint32_t k = 0; k < g_WorldRooms[r].npc_count; k++)
            if (g_WorldRooms[r].npcs[k].timbre & NPC_SEGUIR) sr = &g_WorldRooms[r];
    int32_t junto = -1;
    if (sr) {
        Npc_Reset();
        Script_SetFlags(0);
        int32_t mx = (sr->aabbs[0].min.vx + sr->aabbs[0].max.vx) / 2, mz = (sr->aabbs[0].min.vz + sr->aabbs[0].max.vz) / 2;
        Npc_Update(sr, mx, mz, 0, 60);
        for (uint32_t i = 0; i < Npc_Count(); i++) {
            const Npc *s = Npc_Get(i);
            if (!(s->def->timbre & NPC_SEGUIR)) continue;
            int32_t sx = s->x - mx, sz = s->z - mz;
            junto = (int32_t)Combat_Isqrt((uint32_t)(sx * sx + sz * sz));
        }
    }
    Script_SetFlags(flags_antes);
    Npc_Reset();
    ok = ok && chegou && parado && fora && voltou && sem_flag && com_flag && (!sr || (junto >= 0 && junto <= 1024 + 256));
    printf("PS1ENGINE:NPCSEGUETEST troca_de_sala=%d (sala %d; -1 = sem NPC que acompanha)\n", (int)junto, sr ? (int)sr->id : -1);
    printf("PS1ENGINE:NPCSEGUETEST %s distancia=%u (de %d a %d) olha=%d parado=%d fora_pela_flag=%d voltou=%d\n",
           ok ? "OK" : "FAIL", (unsigned)dist, NPC_SEGUE_PERTO, NPC_SEGUE_LONGE, n ? (int)n->fx : 0, (int)parado,
           (int)fora, (int)voltou);
}

/* Bloco 3 (29/10): a voz por fonema. (1) As letras do português viram o fonema certo (os acentos, o "ch", o "c" antes
 * do e, o "lh", o h mudo, a pontuação). (2) O tom: o homem em 819 (105 Hz x 84 amostras), a mulher mais aguda, o monstro
 * mais grave, o "i" +40, a pergunta +320 na última letra, o chiado no tom cheio. (3) A fala numa mensagem: a vírgula
 * segura o texto, cada letra com som toca o pedaço dela do banco (o endereço e o pitch na voz da SPU), a pergunta sobe
 * no fim, a boca abre e fecha, a voz solta no fim. */
static void Ps1_VozSelfTest(void) {
    bool t1 = Voz_Fonema('A', 0) == VOZ_FN_A && Voz_Fonema(0xE7u, 0) == VOZ_FN_S && Voz_Fonema(0xE3u, 0) == VOZ_FN_A &&
              Voz_Fonema(0xC9u, 0) == VOZ_FN_E && Voz_Fonema('c', 'h') == VOZ_FN_X && Voz_Fonema('c', 'e') == VOZ_FN_S &&
              Voz_Fonema('c', 'a') == VOZ_FN_K && Voz_Fonema('l', 'h') == VOZ_FN_I && Voz_Fonema('h', 'a') == VOZ_SILENCIO &&
              Voz_Fonema(' ', 'a') == VOZ_SILENCIO && Voz_Fonema('?', 0) == VOZ_PAUSA && Voz_Fonema('J', 0) == VOZ_FN_X &&
              Voz_Fonema('g', 'e') == VOZ_FN_X && Voz_Fonema('g', 'a') == VOZ_FN_K && Voz_Fonema('m', 0) == VOZ_FN_M;
    uint16_t h = Voz_Pitch(VOZ_HOMEM, VOZ_FN_A, -1, 0), m = Voz_Pitch(VOZ_MULHER, VOZ_FN_A, -1, 0);
    bool t2 = h == 819 && m > h && Voz_Pitch(VOZ_MONSTRO, VOZ_FN_A, -1, 0) < h && Voz_Pitch(VOZ_HOMEM, VOZ_FN_I, -1, 0) == h + 40 &&
              Voz_Pitch(VOZ_HOMEM, VOZ_FN_A, 0, 0) == h + VOZ_PERGUNTA_SOBE && Voz_Pitch(VOZ_MULHER, VOZ_FN_S, -1, 0) == 0x1000 &&
              Voz_Pitch(VOZ_HOMEM, VOZ_FN_A, -1, 10) == h - 20;
    /* (3) */
    const CharModel *quem = g_CharacterCount ? &g_Characters[0] : NULL;
    static const char *const fala[1] = { "OLA, TUDO BEM?" };
    int banco = SoundBank_Find("FONEMA");
    uint32_t base = banco >= 0 ? SoundBank_Address(banco) : 0;
    uint32_t per = Options_VisibleChars(1000u);
    uint32_t passo = per ? 1000u / per : 0u;
    Interaction_ShowMessageVoice(fala, 1, VOZ_MULHER, quem);
    /* a vírgula (a 4ª letra) segura a 5ª: sem a pausa ela apareceria em 5 passos */
    bool pausa = per && per < 1000u && Interaction_MessageVisible(4u * passo + 5u) == 4u && Interaction_MessageVisible(5u * passo + 5u) == 4u &&
                 Interaction_MessageVisible(5u * passo + VOZ_PAUSA_VIRGULA_MS + 5u) == 5u;
    uint32_t antes = Voz_Tocados();
    int32_t boca_max = 0;
    uint16_t pitch_m = 0;
    bool spu_ok = true;
    uint32_t t0 = (uint32_t)VSync(-1);
    for (uint32_t f = 0; f < 300u; f++) {
        VSync(0);
        Interaction_VoiceTick();
        int32_t b = Voz_MandibulaFor(quem);
        if (b > boca_max) boca_max = b;
        int c = Voz_Canal();
        if (c >= 0 && base) {
            const SpuVoiceState *st = SPU_GetVoiceState(c);
            if (!st || st->spu_addr != base + (uint32_t)Voz_UltimoFonema() * VOZ_FN_BYTES || st->pitch != Voz_UltimoPitch()) spu_ok = false;
        }
        if (Interaction_MessageComplete() && Voz_Canal() < 0 && f > 10u) break;
    }
    uint32_t tocados = Voz_Tocados() - antes, quadros = (uint32_t)VSync(-1) - t0;
    pitch_m = Voz_UltimoPitch(); /* o tom da última letra com voz (o M, antes do "?"; o "?" e o espaço não mudam o tom) */
    bool fechou = Voz_Canal() < 0 && Voz_MandibulaFor(quem) == 0;
    /* a pergunta: o M (a última letra antes do "?") acima da mulher sem pergunta */
    bool sobe = pitch_m > Voz_Pitch(VOZ_MULHER, VOZ_FN_M, -1, 0);
    Interaction_CloseMessage();
    bool som = base ? tocados == 10u && spu_ok : tocados == 0u;
    bool ok = t1 && t2 && pausa && som && fechou && sobe && (!quem || LipSync_JawPart(quem) < 0 || boca_max > 0);
    printf("PS1ENGINE:VOZTEST %s letras=%d tom=%d homem=%u mulher=%u pausa=%d tocados=%u%s spu=%d pergunta=%u boca=%d fechou=%d quadros=%u\n",
           ok ? "OK" : "FAIL", (int)t1, (int)t2, (unsigned)h, (unsigned)m, (int)pausa, (unsigned)tocados, base ? "" : " (sem o FONEMA no banco)",
           (int)spu_ok, (unsigned)pitch_m, (int)boca_max, (int)fechou, (unsigned)quadros);
}

/* Bloco 2 (29/10): as ações sincronizadas. (1) A finalização: um inimigo atordoado a 1,2 m à frente, o tiro vira a
 * finalização: em 4 quadros ele está preso na distância da ação, o golpe no quadro 20 e ele cai (o comum). (2) O
 * agarrão com escape: apertando sem parar, escapa antes do golpe e a vida não cai. (3) Sem apertar: leva o dobro. */
static void Ps1_SyncSelfTest(void) {
    const CharModel *enemy = NULL;
    for (uint32_t i = 0; i < g_CharacterCount && !enemy; i++)
        if (g_Characters[i].profile.role == CHAR_ROLE_INIMIGO) enemy = &g_Characters[i];
    if (!enemy) {
        printf("PS1ENGINE:SYNCTEST SKIP nenhum inimigo em characters_data.c\n");
        return;
    }
    Combat_Init(100);
    int idx = Combat_SpawnEnemy(enemy, 0, 0, 1229, 0, -4096); /* 1,2 m à frente, olhando para o jogador */
    Combat_DebugSetEnemyHealth((uint32_t)idx, 50);
    Combat_SetAim(true, COMBAT_POSTURE_LEVEL);
    Combat_ForceEnemyHit((uint32_t)idx); /* atordoado */
    Combat_Update(NULL, 0, 0, 0, 0, 4096, true, 1, 60);
    bool fin = Combat_SyncType() == SYNC_FINISHER;
    for (int f = 0; f < 5; f++) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
    int32_t perto = Combat_SyncDistance();
    for (int f = 0; f < 60 && Combat_SyncActive(); f++) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
    const Enemy *e = Combat_GetEnemy((uint32_t)idx);
    bool caiu = fin && Combat_SyncLastResult() == 3 && e && e->state == ENEMY_DEAD && perto > 700 && perto < 1300;
    Combat_SetAim(false, COMBAT_POSTURE_LEVEL);
    /* (2) agarrão com escape */
    Combat_Init(100);
    idx = Combat_SpawnEnemy(enemy, 0, 0, 2048, 0, -4096);
    bool agarrou = Combat_SyncStart(SYNC_GRAPPLE, idx, 0, 0);
    for (int f = 0; f < 130 && Combat_SyncActive(); f++) {
        if (f % 3 == 0) Combat_SyncMash();
        Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
    }
    bool escapou = agarrou && Combat_SyncLastResult() == 1 && Combat_PlayerHealth() == 100;
    /* (3) sem apertar: o golpe no quadro 90 tira o dobro */
    Combat_Init(100);
    idx = Combat_SpawnEnemy(enemy, 0, 0, 2048, 0, -4096);
    Combat_SyncStart(SYNC_GRAPPLE, idx, 0, 0);
    for (int f = 0; f < 130 && Combat_SyncActive(); f++) Combat_Update(NULL, 0, 0, 0, 0, 4096, false, 1, 60);
    int32_t vida = Combat_PlayerHealth();
    bool levou = Combat_SyncLastResult() == 2 && vida == 100 - Options_ScaleDamage((int32_t)enemy->profile.attack_damage * 2);
    Combat_Init(100);
    bool ok = caiu && escapou && levou;
    printf("PS1ENGINE:SYNCTEST %s finalizacao=%d distancia=%d caiu=%d agarrao_escapou=%d sem_escape_vida=%d\n", ok ? "OK" : "FAIL",
           (int)fin, (int)perto, (int)caiu, (int)escapou, (int)vida);
}

/* Bloco 1 (29/10): a mira por parte do corpo: os nomes das peças dão as zonas, o dano de cada zona, as três alturas da
 * mira e o raio contra a esfera (a cabeça a 2 m, 1,56 m de altura, raio 20 cm: só a mira alta pega; atrás nunca) */
static void Ps1_ZoneSelfTest(void) {
    bool nomes = Combat_ZoneOfPart("Cabe\xc3\xa7" "a") == HIT_ZONE_HEAD && Combat_ZoneOfPart("Tronco") == HIT_ZONE_TORSO &&
                 Combat_ZoneOfPart("Quadril") == HIT_ZONE_TORSO && Combat_ZoneOfPart("Bra\xc3\xa7" "oE") == HIT_ZONE_ARM &&
                 Combat_ZoneOfPart("Arma") == HIT_ZONE_ARM && Combat_ZoneOfPart("CanelaD") == HIT_ZONE_LEG &&
                 Combat_ZoneOfPart("Asa") == HIT_ZONE_NONE;
    int32_t dc = Combat_ZoneDamage(HIT_ZONE_HEAD, 25), dt = Combat_ZoneDamage(HIT_ZONE_TORSO, 25), db = Combat_ZoneDamage(HIT_ZONE_ARM, 25),
            dp = Combat_ZoneDamage(HIT_ZONE_LEG, 25);
    bool dano = dc == 63 && dt == 25 && db == 17 && dp == 20;
    int32_t alta = Combat_RaySphere(0, -Combat_AimHeight(COMBAT_POSTURE_HIGH), 0, 4096, 0, 2048, -1600, 0, 205);
    int32_t reta = Combat_RaySphere(0, -Combat_AimHeight(COMBAT_POSTURE_LEVEL), 0, 4096, 0, 2048, -1600, 0, 205);
    int32_t baixa = Combat_RaySphere(0, -Combat_AimHeight(COMBAT_POSTURE_LOW), 0, 4096, 0, 2048, -1600, 0, 205);
    int32_t atras = Combat_RaySphere(0, -1600, 0, 4096, 0, -2048, -1600, 0, 205);
    int32_t perna = Combat_RaySphere(0, -Combat_AimHeight(COMBAT_POSTURE_LOW), 0, 0, 4096, 100, -600, 3000, 160);
    bool raio = alta == 2048 && reta == -1 && baixa == -1 && atras == -1 && perna == 3000;
    bool ok = nomes && dano && raio;
    printf("PS1ENGINE:ZONETEST %s nomes=%d dano=%d/%d/%d/%d alta=%d reta=%d baixa=%d atras=%d perna=%d\n", ok ? "OK" : "FAIL", (int)nomes,
           (int)dc, (int)dt, (int)db, (int)dp, (int)alta, (int)reta, (int)baixa, (int)atras, (int)perna);
}

/* G3 + G4: o menu de depuração: o invencível não perde vida, o relato entra no diário e é gravado no cartão, e a ida para
 * uma sala que não existe é recusada */
static void Ps1_DebugMenuSelfTest(void) {
    int32_t antes = Combat_PlayerHealth();
    Combat_SetGod(true);
    Combat_DamagePlayer(10, false);
    bool deus = Combat_PlayerHealth() == antes;
    Combat_SetGod(false);
    uint32_t ev0 = Diario_Dados()->eventos_total;
    int gr = Dbg_Relato(1234, -567);
    const DiarioDados *dd = Diario_Dados();
    const DiarioEvento *e = &dd->eventos[(dd->eventos_total - 1u) % DIARIO_EVENTOS];
    bool relato = dd->eventos_total > ev0 && e->tipo == DIARIO_EV_RELATO && e->a == 1234 && e->b == -567;
    bool recusa = !Dbg_Warp(0xFFFFu);
    bool ok = deus && relato && gr == 0 && recusa;
    printf("PS1ENGINE:DEBUGMENUTEST %s invencivel=%d relato=%d gravou=%d recusa=%d\n", ok ? "OK" : "FAIL", (int)deus, (int)relato, gr, (int)recusa);
}

/* E3: os idiomas: em inglês, o "VOLTAR" da engine sai "BACK" (a busca pelo hash do Studio acha) e o texto que não está na
 * tabela sai como está; em português, nada muda; um texto do jogo traduzido sai traduzido */
static void Ps1_LangSelfTest(void) {
    if (g_LangEnCount == 0u) {
        printf("PS1ENGINE:LANGTEST SKIP o jogo nao tem traducao (traducao_en.json)\n");
        return;
    }
    bool ordem = true;
    for (uint32_t i = 1; i < g_LangEnCount; i++) ordem = ordem && g_LangEn[i - 1u].hash < g_LangEn[i].hash;
    uint8_t antes = g_Lang;
    g_Lang = LANG_EN;
    const char *en = Lang_Text("VOLTAR"), *nao = Lang_Text("TEXTO QUE NAO EXISTE NA TABELA");
    const char *titulo = Lang_Text(g_GameFlow.title);
    g_Lang = LANG_PT;
    const char *pt = Lang_Text("VOLTAR");
    g_Lang = antes;
    bool ok = ordem && strcmp(en, "BACK") == 0 && strcmp(nao, "TEXTO QUE NAO EXISTE NA TABELA") == 0 && strcmp(pt, "VOLTAR") == 0;
    printf("PS1ENGINE:LANGTEST %s %u textos em ingles; VOLTAR -> %s; o titulo \"%s\" -> \"%s\"\n", ok ? "OK" : "FAIL",
           (unsigned)g_LangEnCount, en, g_GameFlow.title, titulo);
}

/* D1: a camada de tensão: a conta da distância e o laço que liga perto e desliga na perseguição */
static void Ps1_TensionSelfTest(void) {
    int32_t meio = MUSIC_TENSION_NEAR + (MUSIC_TENSION_FAR - MUSIC_TENSION_NEAR) / 2;
    uint32_t a = Music_TensionLevel(-1), b = Music_TensionLevel(20 * 1024), c = Music_TensionLevel(meio), d = Music_TensionLevel(1024);
    bool conta = a == 0 && b == 0 && c == 50 && d == 100;
    if (SoundBank_Find("TENSAO") < 0) {
        printf("PS1ENGINE:TENSIONTEST SKIP o projeto nao tem o som TENSAO (a conta %s)\n", conta ? "certa" : "ERRADA");
        return;
    }
    Music_ResetChase();
    for (int i = 0; i < 12; i++) Music_Tension(2 * 1024, false, 100); /* 1,2 s a 2 m do inimigo */
    uint32_t perto = Music_TensionNow();
    int voz = Music_TensionVoice();
    for (int i = 0; i < 12; i++) Music_Tension(2 * 1024, true, 100); /* a perseguição manda: a camada desce */
    uint32_t caca = Music_TensionNow();
    int voz2 = Music_TensionVoice();
    bool ok = conta && perto == 100 && voz >= 0 && caca == 0 && voz2 < 0;
    printf("PS1ENGINE:TENSIONTEST %s a conta 0/0/%u/%u, perto %u (voz %d), na perseguicao %u (voz %d)\n", ok ? "OK" : "FAIL",
           (unsigned)c, (unsigned)d, (unsigned)perto, voz, (unsigned)caca, voz2);
    Music_ResetChase();
}
#endif /* #ifdef PS1_SELFTEST_GAMEPLAY */

