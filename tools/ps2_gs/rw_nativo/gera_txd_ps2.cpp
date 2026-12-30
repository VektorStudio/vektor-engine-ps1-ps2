// Grava .txd nativos de PS2 de referência pelo librw (MIT, Documents/RW-OpenSpec-ref/librw, compilado na plataforma
// NULL: só a parte portátil, sem nada da Sony nem do RenderWare original) e lê de volta pelo próprio librw. É a
// referência independente do leitor do Studio (RwTxdPs2.cs, DT-106): o que o librw grava e lê, o Studio tem de ler igual.
//
// Para cada caso: uma imagem de teste (padrão calculado aqui) em 4, 8, 16 ou 32 bits, com ou sem mipmaps, numa versão do
// RenderWare (a 3.1 não arruma os texels de 4 bits; as novas, sim). Cada nível de mipmap recebe um padrão próprio.
// Depois o .txd é relido pelo librw e cada nível é destravado (o lock desfaz o arranjo do GS e a ordem CSM1 da paleta):
// os texels viram RGBA e vão para o arquivo .esperado (o que o Studio tem de devolver).
//
// Uso: gera_txd_ps2 <pasta de saída>
#include <rw.h>
#include <cstdio>
#include <cstring>
#include <string>
#include <vector>

using namespace rw;

struct Caso {
    const char *nome;
    int w, h, bits;
    bool mip;
    uint32 versao;
};

// os casos: tamanhos pequenos e grandes, quadrados e não, com e sem mipmaps, as duas versões dos 4 bits
static const Caso casos[] = {
    { "pal4_32x32", 32, 32, 4, false, 0x36003 },
    { "pal4_128x64_mip", 128, 64, 4, true, 0x36003 },
    { "pal4_64x64_mip_v31", 64, 64, 4, true, 0x31000 },
    { "pal4_256x256_mip", 256, 256, 4, true, 0x36003 },
    { "pal8_16x16", 16, 16, 8, false, 0x36003 },
    { "pal8_64x64", 64, 64, 8, false, 0x36003 },
    { "pal8_256x128_mip", 256, 128, 8, true, 0x36003 },
    { "pal8_32x128_mip", 32, 128, 8, true, 0x36003 },
    { "c16_32x32", 32, 32, 16, false, 0x36003 },
    { "c32_64x32_mip", 64, 32, 32, true, 0x36003 },
    { "c32_128x128", 128, 128, 32, false, 0x36003 },
    // grande demais para um pacote DMA: o arranjo antigo (sem os cabeçalhos GIF, versão 1 nos 8 bits)
    { "pal8_1024x512_antigo", 1024, 512, 8, false, 0x36003 },
};

// o padrão de cada nível (o índice ou a cor de cada texel)
static uint32 Padrao(int x, int y, int nivel, int bits)
{
    uint32 v = (uint32)(x * 7 + y * 13 + nivel * 29 + ((x / 4) ^ (y / 2)) * 3);
    if (bits == 4) return v & 0xF;
    if (bits == 8) return v & 0xFF;
    return v * 2654435761u;
}

// a largura mínima da transferência (o transferMinSize do ps2raster.cpp): 8 texels; 16 nos 8 bits arrumados e 32 nos 4
// bits arrumados
static int LinhaMinima(Raster *r, int bits, int w)
{
    int flags = GETPS2RASTEREXT(r)->flags;
    int minw = 8;
    if (bits == 8 && (flags & ps2::Ps2Raster::SWIZZLED8)) minw = 16;
    if (bits == 4 && (flags & ps2::Ps2Raster::SWIZZLED4)) minw = 32;
    return w < minw ? minw : w;
}

static void Escrever32(FILE *f, int32 v) { fwrite(&v, 4, 1, f); }

int main(int argc, char **argv)
{
    if (argc < 2) return 1;
    std::string pasta = argv[1];
    rw::platform = PLATFORM_NULL;
    if (!Engine::init()) return 2;
    if (!Engine::open(nullptr) || !Engine::start()) return 3;
    for (const Caso &c : casos) {
        rw::version = c.versao;
        int32 formato = Raster::TEXTURE | (c.mip ? Raster::MIPMAP : 0);
        if (c.bits == 4) formato |= Raster::PAL4 | Raster::C8888;
        else if (c.bits == 8) formato |= Raster::PAL8 | Raster::C8888;
        else if (c.bits == 16) formato |= Raster::C1555;
        else formato |= Raster::C8888;
        Raster *r = Raster::create(c.w, c.h, c.bits, formato, PLATFORM_PS2);
        if (r == nullptr) { std::printf("%s: o librw nao criou o raster\n", c.nome); return 4; }
        // a paleta: cores distintas e alguns alfas menores que o máximo (o PS2 vai de 0 a 128)
        if (c.bits <= 8) {
            int n = c.bits == 4 ? 16 : 256;
            uint8 *pal = r->lockPalette(Raster::LOCKWRITE | Raster::LOCKNOFETCH);
            for (int i = 0; i < n; i++) {
                pal[4 * i + 0] = (uint8)(i * 37 + 11);
                pal[4 * i + 1] = (uint8)(255 - i * 23);
                pal[4 * i + 2] = (uint8)(i * 91 + 5);
                pal[4 * i + 3] = (uint8)(i % 5 == 0 ? 64 : (i % 7 == 0 ? 0 : 128));
            }
            r->unlockPalette();
        }
        int niveis = r->getNumLevels();
        for (int l = 0; l < niveis; l++) {
            uint8 *px = r->lock(l, Raster::LOCKWRITE | Raster::LOCKNOFETCH);
            int w = r->width, h = r->height; // o lock deixa o tamanho do nível
            // a linha do nível: no mínimo a largura da transferência (o transferMinSize do librw; 4 bits: 2 texels por byte)
            int tw = LinhaMinima(r, c.bits, w);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) {
                    uint32 v = Padrao(x, y, l, c.bits);
                    if (c.bits == 4) {
                        int a = y * tw + x;
                        px[a >> 1] = (a & 1) ? (uint8)((px[a >> 1] & 0x0F) | (v << 4)) : (uint8)((px[a >> 1] & 0xF0) | v);
                    } else if (c.bits == 8) px[y * tw + x] = (uint8)v;
                    else if (c.bits == 16) { px[2 * (y * w + x)] = (uint8)v; px[2 * (y * w + x) + 1] = (uint8)(v >> 8); }
                    else {
                        px[4 * (y * w + x) + 0] = (uint8)v;
                        px[4 * (y * w + x) + 1] = (uint8)(v >> 8);
                        px[4 * (y * w + x) + 2] = (uint8)(v >> 16);
                        px[4 * (y * w + x) + 3] = (uint8)((v >> 24) % 129);
                    }
                }
            r->unlock(l);
        }
        Texture *t = Texture::create(r);
        t->setFilter(c.mip ? Texture::LINEARMIPLINEAR : Texture::LINEAR);
        std::strncpy(t->name, c.nome, 31);
        TexDictionary *txd = TexDictionary::create();
        txd->add(t);
        std::string arq = pasta + "/" + c.nome + ".txd";
        StreamFile out;
        if (!out.open(arq.c_str(), "wb")) return 5;
        txd->streamWrite(&out);
        out.close();
        txd->destroy();

        // relê pelo librw e destrava cada nível
        StreamFile in;
        if (!in.open(arq.c_str(), "rb")) return 6;
        if (!findChunk(&in, ID_TEXDICTIONARY, nullptr, nullptr)) return 7;
        TexDictionary *lido = TexDictionary::streamRead(&in);
        in.close();
        if (lido == nullptr) { std::printf("%s: o librw nao leu de volta\n", c.nome); return 8; }
        Texture *tl = Texture::fromDict(lido->textures.link.next);
        Raster *rl = tl->raster;
        std::string esp = pasta + "/" + c.nome + ".esperado";
        FILE *f = std::fopen(esp.c_str(), "wb");
        if (f == nullptr) return 9;
        int nl = rl->getNumLevels();
        Escrever32(f, nl);
        uint8 pal[256 * 4];
        if (c.bits <= 8) {
            uint8 *p = rl->lockPalette(Raster::LOCKREAD); // a ordem CSM1 desfeita (8 bits)
            std::memcpy(pal, p, (c.bits == 4 ? 16 : 256) * 4);
            rl->unlockPalette();
        }
        for (int l = 0; l < nl; l++) {
            uint8 *px = rl->lock(l, Raster::LOCKREAD); // desfaz o arranjo do GS
            int w = rl->width, h = rl->height;
            int tw = LinhaMinima(rl, c.bits, w);
            std::vector<uint8> rgba((size_t)w * h * 4);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) {
                    uint8 *o = &rgba[4 * ((size_t)y * w + x)];
                    if (c.bits <= 8) {
                        int i = c.bits == 4 ? ((px[(y * tw + x) >> 1] >> (((y * tw + x) & 1) * 4)) & 0xF) : px[y * tw + x];
                        o[0] = pal[4 * i]; o[1] = pal[4 * i + 1]; o[2] = pal[4 * i + 2];
                        o[3] = (uint8)(pal[4 * i + 3] * 255 / 128);
                    } else if (c.bits == 16) {
                        uint32 v = px[2 * (y * w + x)] | px[2 * (y * w + x) + 1] << 8;
                        uint32 cr = v & 31, cg = (v >> 5) & 31, cb = (v >> 10) & 31;
                        o[0] = (uint8)(cr << 3 | cr >> 2); o[1] = (uint8)(cg << 3 | cg >> 2); o[2] = (uint8)(cb << 3 | cb >> 2);
                        o[3] = (v & 0x8000) ? 255 : 0;
                    } else {
                        uint8 *q = &px[4 * (y * w + x)];
                        o[0] = q[0]; o[1] = q[1]; o[2] = q[2];
                        o[3] = (uint8)(q[3] * 255 / 128);
                    }
                }
            rl->unlock(l);
            Escrever32(f, w);
            Escrever32(f, h);
            fwrite(rgba.data(), 1, rgba.size(), f);
        }
        std::fclose(f);
        ps2::Ps2Raster *nat = GETPS2RASTEREXT(rl);
        std::printf("%s: %dx%d %d bits, %d nivel(is), flags %d, versao 0x%X\n", c.nome, c.w, c.h, c.bits, nl, nat->flags, c.versao);
        lido->destroy();
    }
    return 0;
}
