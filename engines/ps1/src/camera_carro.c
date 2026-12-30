#include "camera_carro.h"
#include <stdio.h>
#include <string.h>

void CameraCarro_Comecar(CameraCarro *c) {
    memset(c, 0, sizeof *c);
    c->distancia = 5120; /* 5 m */
    c->altura = 1843;    /* 1,8 m */
    c->adiante = 6144;   /* 6 m */
    c->mola = 492;       /* 12% por quadro */
}

static int32_t Anda(int32_t de, int32_t para, int32_t mola) { return de + (int32_t)((int64_t)(para - de) * mola >> 12); }

void CameraCarro_Passo(CameraCarro *c, const Carro *carro, int32_t y_chao) {
    int32_t s = Carro_Sen(carro->rumo), co = Carro_Cos(carro->rumo);
    /* o lugar dela: atrás do carro (contra a frente (sen, cos)) e acima */
    int32_t qx = carro->x - (int32_t)((int64_t)c->distancia * s >> 12);
    int32_t qz = carro->z - (int32_t)((int64_t)c->distancia * co >> 12);
    int32_t qy = y_chao + c->altura;
    int32_t ax = carro->x + (int32_t)((int64_t)c->adiante * s >> 12);
    int32_t az = carro->z + (int32_t)((int64_t)c->adiante * co >> 12);
    if (!c->pronta) {
        c->x = qx, c->y = qy, c->z = qz;
        c->alvo_x = ax, c->alvo_y = y_chao, c->alvo_z = az;
        c->pronta = 1;
        return;
    }
    c->x = Anda(c->x, qx, c->mola);
    c->y = Anda(c->y, qy, c->mola);
    c->z = Anda(c->z, qz, c->mola);
    /* o olhar anda mais rápido que o corpo (o dobro da mola): a câmera vira para a curva antes de chegar nela */
    int32_t m2 = c->mola * 2 > 4096 ? 4096 : c->mola * 2;
    c->alvo_x = Anda(c->alvo_x, ax, m2);
    c->alvo_y = Anda(c->alvo_y, y_chao, m2);
    c->alvo_z = Anda(c->alvo_z, az, m2);
}

/* ------------------------------------------------------------------ o autoteste (KC5) */

static const CarroParams s_cc = {
    .massa = 1200, .inercia = 1600, .cg_frente = 1200, .cg_tras = 1400, .rigidez_f = 70000, .rigidez_t = 80000,
    .aderencia = 4096, .tracao_max = 6000, .freio_max = 12000, .arrasto = 1638, .rolamento = 150, .volante_max = 2458,
};

static int32_t Dist(int32_t x1, int32_t z1, int32_t x2, int32_t z2) {
    int64_t dx = x1 - x2, dz = z1 - z2;
    uint64_t n = (uint64_t)(dx * dx + dz * dz), r = 0, bit = 1ULL << 62;
    while (bit > n) bit >>= 2;
    while (bit) {
        if (n >= r + bit) {
            n -= r + bit;
            r = (r >> 1) + bit;
        } else {
            r >>= 1;
        }
        bit >>= 2;
    }
    return (int32_t)r;
}

int CameraCarro_Teste(char *msg, int max) {
    CameraCarro cam;
    CameraCarro_Comecar(&cam);
    Carro c;
    memset(&c, 0, sizeof c);
    /* 1. parado: o 1º quadro já põe atrás, a 5 m, e fica */
    CameraCarro_Passo(&cam, &c, 0);
    for (int i = 0; i < 60; i++) CameraCarro_Passo(&cam, &c, 0);
    int32_t d0 = Dist(cam.x, cam.z, c.x, c.z);
    int ok1 = d0 == cam.distancia && cam.z < c.z && cam.y == cam.altura;
    /* 2. arrancando e fazendo a curva: a câmera fica atrás (mais perto que 5 m não chega; longe, até 2x) e acima */
    int32_t dmin = 1 << 30, dmax = 0;
    for (int i = 0; i < 300; i++) {
        Carro_Passo(&c, &s_cc, 4096, 0, i > 120 ? 1200 : 0);
        CameraCarro_Passo(&cam, &c, 0);
        int32_t d = Dist(cam.x, cam.z, c.x, c.z);
        if (i > 30) {
            if (d < dmin) dmin = d;
            if (d > dmax) dmax = d;
        }
    }
    /* atrás: a câmera está do lado de trás do carro (o produto com a frente é negativo) */
    int64_t atras = (int64_t)(cam.x - c.x) * Carro_Sen(c.rumo) + (int64_t)(cam.z - c.z) * Carro_Cos(c.rumo);
    int ok2 = dmin > 4000 && dmax < 2 * 5120 + 4096 && atras < 0;
    snprintf(msg, (size_t)max, "parado: a %d mm atras (%s); correndo e na curva: de %d a %d mm, atras %s (%s)",
             (int)(d0 * 1000 / 1024), ok1 ? "ok" : "NAO", (int)(dmin * 1000 / 1024), (int)(dmax * 1000 / 1024), atras < 0 ? "sim" : "NAO",
             ok2 ? "ok" : "NAO");
    return ok1 && ok2;
}

/* ------------------------------------------------------------------ a câmera de dentro e a de TV (KC5, 28/11) */

void CameraCarro_Dentro(CameraCarro *c, const Carro *carro, int32_t y_chao) {
    int32_t s = Carro_Sen(carro->rumo), co = Carro_Cos(carro->rumo);
    c->x = carro->x - (int32_t)((int64_t)307 * s >> 12); /* 0,3 m atrás do centro */
    c->z = carro->z - (int32_t)((int64_t)307 * co >> 12);
    c->y = y_chao + 1126;                                /* 1,1 m: os olhos do piloto */
    c->alvo_x = carro->x + (int32_t)((int64_t)20480 * s >> 12);
    c->alvo_z = carro->z + (int32_t)((int64_t)20480 * co >> 12);
    c->alvo_y = c->y;
    c->pronta = 0; /* ao voltar para a de perseguição, ela começa no lugar */
}

void CameraCarro_Tv(CameraCarro *c, const Carro *carro, int32_t y_chao, const int32_t (*postes)[3], int32_t n, int32_t *poste) {
    if (n <= 0) return;
    int32_t melhor = 0, dmelhor = Dist(postes[0][0], postes[0][2], carro->x, carro->z);
    for (int32_t i = 1; i < n; i++) {
        int32_t d = Dist(postes[i][0], postes[i][2], carro->x, carro->z);
        if (d < dmelhor) {
            dmelhor = d;
            melhor = i;
        }
    }
    /* troca só se o novo estiver 20% mais perto que o de agora (dois postes na mesma distância não ficam pulando) */
    if (*poste < 0 || *poste >= n || (melhor != *poste && dmelhor * 5 < Dist(postes[*poste][0], postes[*poste][2], carro->x, carro->z) * 4))
        *poste = melhor;
    c->x = postes[*poste][0];
    c->y = y_chao + postes[*poste][1];
    c->z = postes[*poste][2];
    c->alvo_x = carro->x;
    c->alvo_y = y_chao + 512; /* o meio do carro */
    c->alvo_z = carro->z;
    c->pronta = 0;
    /* F63: o zoom pela distância do poste ao carro (perto de 4 m, longe de 40 m) */
    c->foco = CameraTv_Foco(Dist(c->x, c->z, carro->x, carro->z), 4096, 40960, NULL);
}

/* (08/12/2026: o CameraTv_Foco foi para o fantasma.c, que entra em todo jogo: a câmera de TV do replay usa o mesmo) */

int CameraTv_FocoTeste(char *msg, int max) {
    int32_t f_longe, f_perto, f_meio, f_muito;
    int32_t h_longe = CameraTv_Foco(50000, 4096, 40960, &f_longe);  /* além do longe: 25° */
    int32_t h_perto = CameraTv_Foco(2048, 4096, 40960, &f_perto);   /* antes do perto: 75° */
    int32_t h_meio = CameraTv_Foco(22528, 4096, 40960, &f_meio);    /* no meio: 50° */
    int32_t h_muito = CameraTv_Foco(40000, 4096, 40960, &f_muito);  /* quase longe: pouco acima de 25° */
    /* a câmera de TV do carro guarda o foco do poste */
    CameraCarro cam;
    CameraCarro_Comecar(&cam);
    Carro c;
    memset(&c, 0, sizeof c);
    static const int32_t poste1[1][3] = { { 0, 4096, 0 } };
    int32_t poste = -1;
    c.x = 2048;
    CameraCarro_Tv(&cam, &c, 0, poste1, 1, &poste);
    int32_t foco_perto = cam.foco;
    c.x = 60000;
    CameraCarro_Tv(&cam, &c, 0, poste1, 1, &poste);
    int ok = f_longe == 250 && h_longe == 722 && f_perto == 750 && h_perto == 209 && f_meio >= 495 && f_meio <= 505 &&
             h_meio >= 337 && h_meio <= 350 && f_muito > 250 && f_muito < 270 && h_muito < 722 && h_muito > 597 &&
             foco_perto == 209 && cam.foco == 722;
    snprintf(msg, (size_t)max, "longe %d.%d graus H=%d; perto %d.%d H=%d; meio %d.%d H=%d; quase longe %d.%d H=%d; no poste %d e %d",
             (int)(f_longe / 10), (int)(f_longe % 10), (int)h_longe, (int)(f_perto / 10), (int)(f_perto % 10), (int)h_perto,
             (int)(f_meio / 10), (int)(f_meio % 10), (int)h_meio, (int)(f_muito / 10), (int)(f_muito % 10), (int)h_muito,
             (int)foco_perto, (int)cam.foco);
    return ok;
}

int CameraCarro_ModosTeste(char *msg, int max) {
    CameraCarro cam;
    CameraCarro_Comecar(&cam);
    Carro c;
    memset(&c, 0, sizeof c);
    c.rumo = 1024; /* virado para +x */
    CameraCarro_Dentro(&cam, &c, 0);
    /* de dentro: logo atrás do centro, na altura dos olhos, olhando para a frente do carro */
    int ok1 = cam.x < 0 && cam.x > -400 && cam.y == 1126 && cam.alvo_x > 20000 && cam.alvo_z == cam.z;
    int32_t atras_mm = -cam.x * 1000 / 1024, olhos_mm = cam.y * 1000 / 1024;
    /* de TV: 3 postes ao longo de x; o carro passa por eles e a câmera troca de poste na ordem, sem voltar */
    static const int32_t postes[3][3] = { { 0, 4096, 8192 }, { 40960, 4096, 8192 }, { 81920, 4096, 8192 } };
    int32_t poste = -1, trocas = 0, voltou = 0, ultimo = -1;
    for (int32_t x = 0; x <= 81920; x += 512) {
        c.x = x;
        CameraCarro_Tv(&cam, &c, 0, postes, 3, &poste);
        if (poste != ultimo) {
            trocas += ultimo >= 0;
            voltou |= poste < ultimo;
            ultimo = poste;
        }
    }
    /* no meio entre dois postes (a mesma distância) a câmera fica onde estava */
    c.x = 20480;
    poste = 1;
    CameraCarro_Tv(&cam, &c, 0, postes, 3, &poste);
    int fica = poste == 1;
    int ok2 = trocas == 2 && !voltou && ultimo == 2 && fica && cam.alvo_x == c.x;
    snprintf(msg, (size_t)max, "dentro: a %d mm atras, olhos a %d mm (%s); TV: %d trocas na ordem, %s, no meio fica no poste (%s)",
             (int)atras_mm, (int)olhos_mm, ok1 ? "ok" : "NAO", (int)trocas, voltou ? "VOLTOU" : "sem voltar", ok2 ? "ok" : "NAO");
    return ok1 && ok2;
}
