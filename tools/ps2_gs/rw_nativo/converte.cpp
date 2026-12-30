// Converte um .dff comum para o nativo de PS2 (a geometria já montada para a VU), pelo librw (MIT,
// Documents/RW-OpenSpec-ref/librw, compilado na plataforma NULL: só a parte portátil, sem o SDK da Sony). É a referência
// independente do leitor da engine (rw.c, item 23 da fila): o que o librw grava, a engine tem de ler igual.
// Uso: converte entrada.dff saida_ps2.dff
#include <rw.h>
#include <cstdio>

int main(int argc, char **argv)
{
    if (argc < 3) return 1;
    rw::platform = rw::PLATFORM_NULL;
    if (!rw::Engine::init()) return 2;
    rw::registerMeshPlugin();
    rw::registerNativeDataPlugin();
    /* na plataforma NULL o open não usa parâmetros */
    if (!rw::Engine::open(nullptr) || !rw::Engine::start()) return 3;
    std::printf("librw aberto\n");
    rw::StreamFile in;
    if (!in.open(argv[1], "rb")) return 4;
    rw::ChunkHeaderInfo h;
    if (!rw::readChunkHeaderInfo(&in, &h) || h.type != rw::ID_CLUMP) return 5;
    rw::Clump *c = rw::Clump::streamRead(&in);
    in.close();
    if (!c) return 6;
    std::printf("clump lido\n");
    rw::ObjPipeline *ps2 = rw::engine->driver[rw::PLATFORM_PS2]->defaultPipeline;
    if (ps2 == nullptr) {
        std::printf("o driver de PS2 do librw nao abriu\n");
        return 8;
    }
    int n = 0;
    FORLIST(lnk, c->atomics) {
        rw::Atomic *a = rw::Atomic::fromClump(lnk);
        rw::Geometry *g = a->geometry;
        /* sem o bloco de malhas no arquivo (binmesh), o librw monta a lista dos triângulos por material */
        if (g->meshHeader == nullptr) g->buildMeshes();
        std::printf("instanciando (%d malha(s))\n", g->meshHeader ? (int)g->meshHeader->numMeshes : -1);
        ps2->instance(a);
        /* no console o instanciamento marca a geometria como nativa (sem os vértices comuns no arquivo); na plataforma
         * NULL o librw não marca, então marca aqui: o arquivo sai como o de um jogo de PS2 */
        g->flags |= rw::Geometry::NATIVE;
        n++;
    }
    rw::StreamFile out;
    if (!out.open(argv[2], "wb")) return 7;
    c->streamWrite(&out);
    out.close();
    std::printf("%d atomic(s) instanciado(s) para PS2 em %s\n", n, argv[2]);
    return 0;
}
