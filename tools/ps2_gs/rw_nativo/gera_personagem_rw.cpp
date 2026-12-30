// Monta o personagem de teste (o personagem_teste.glb, passado como texto pelo gera_referencias_rw.py) num .dff RenderWare
// com skin e hierarquia (HAnim) e um .anm por clipe, pelo librw (MIT, Documents/RW-OpenSpec-ref/librw, plataforma NULL:
// nada da Sony nem do RenderWare original). É a referência independente do leitor do Studio (RwPersonagem.cs, DT-109).
//
// Depois relê o .dff e os .anm pelo próprio librw e calcula os vértices animados como o renderizador de skin dele
// (o uploadSkinMatrices do gl3skin.cpp: a matriz inversa de ligação vezes a matriz do osso na hierarquia, com as chaves
// interpoladas pelo interpolador do HAnim): as posições vão para personagem_vertices.txt.
//
// Uso: gera_personagem_rw <entrada.txt> <pasta de saída>
//      gera_personagem_rw confere <modelo.dff> <saída.txt> <clipe.anm>... (os vértices animados de um .dff qualquer)
#include <rw.h>
#include <algorithm>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <map>
#include <string>
#include <vector>

using namespace rw;

struct Osso {
    int pai;
    std::string nome;
    float t[3], r[4], inv[16];
};
struct Vert {
    float p[3];
    int j[4];
    float w[4];
};
struct Trilha {
    int osso;
    std::string caminho;
    std::vector<std::vector<float>> chaves; // tempo e valores
};
struct Clipe {
    std::string nome;
    std::vector<Trilha> trilhas;
};

static std::vector<Osso> ossos;
static std::vector<Vert> verts;
static std::vector<Clipe> clipes;

static bool LerEntrada(const char *arq)
{
    FILE *f = std::fopen(arq, "r");
    if (!f) return false;
    char tipo[32];
    while (std::fscanf(f, "%31s", tipo) == 1) {
        std::string t = tipo;
        int n;
        if (t == "ossos" || t == "vertices") { if (std::fscanf(f, "%d", &n) != 1) return false; }
        else if (t == "osso") {
            Osso o;
            char nome[64];
            int k;
            if (std::fscanf(f, "%d %d %63s", &k, &o.pai, nome) != 3) return false;
            o.nome = nome;
            for (float &v : o.t) std::fscanf(f, "%f", &v);
            for (float &v : o.r) std::fscanf(f, "%f", &v);
            for (float &v : o.inv) std::fscanf(f, "%f", &v);
            ossos.push_back(o);
        } else if (t == "v") {
            Vert v;
            for (float &x : v.p) std::fscanf(f, "%f", &x);
            for (int &x : v.j) std::fscanf(f, "%d", &x);
            for (float &x : v.w) std::fscanf(f, "%f", &x);
            verts.push_back(v);
        } else if (t == "clipe") {
            Clipe c;
            char nome[64];
            if (std::fscanf(f, "%63s %d", nome, &n) != 2) return false;
            c.nome = nome;
            clipes.push_back(c);
        } else if (t == "trilha") {
            Trilha tr;
            char cam[32];
            if (std::fscanf(f, "%d %31s %d", &tr.osso, cam, &n) != 3) return false;
            tr.caminho = cam;
            int comp = tr.caminho == "rotation" ? 4 : 3;
            for (int i = 0; i < n; i++) {
                char k[4];
                std::fscanf(f, "%3s", k);
                std::vector<float> ch(1 + comp);
                for (float &x : ch) std::fscanf(f, "%f", &x);
                tr.chaves.push_back(ch);
            }
            clipes.back().trilhas.push_back(tr);
        } else return false;
    }
    std::fclose(f);
    return true;
}

// a rotação do glTF (v' = q v q*): o eixo X, Y e Z girados (as linhas da matriz do RenderWare, que usa vetor-linha)
static V3d Girar(const float q[4], V3d v)
{
    float x = q[0], y = q[1], z = q[2], w = q[3];
    // v + 2w (q x v) + 2 q x (q x v)
    V3d u = { y * v.z - z * v.y, z * v.x - x * v.z, x * v.y - y * v.x };
    V3d uu = { y * u.z - z * u.y, z * u.x - x * u.z, x * u.y - y * u.x };
    return { v.x + 2 * (w * u.x + uu.x), v.y + 2 * (w * u.y + uu.y), v.z + 2 * (w * u.z + uu.z) };
}

static void MatrizLocal(Matrix *m, const float t[3], const float q[4])
{
    m->setIdentity();
    m->right = Girar(q, { 1, 0, 0 });
    m->up = Girar(q, { 0, 1, 0 });
    m->at = Girar(q, { 0, 0, 1 });
    m->pos = { t[0], t[1], t[2] };
    m->update();
}

// o quatérnio que o librw usa (o hanimApplyCB faz m->rotate(q)) para a mesma rotação do glTF: o próprio q ou o
// conjugado, decidido pelo librw com um quatérnio de prova
static bool conjugar;
static void DecidirConvencao(void)
{
    float q[4] = { 0.2f, -0.5f, 0.3f, 0.787401f };
    float n = std::sqrt(q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3]);
    for (float &x : q) x /= n;
    Matrix m;
    m.setIdentity();
    m.rotate(makeQuat(q[3], q[0], q[1], q[2]), COMBINEREPLACE);
    V3d e = Girar(q, { 1, 0, 0 });
    conjugar = std::fabs(m.right.x - e.x) + std::fabs(m.right.y - e.y) + std::fabs(m.right.z - e.z) > 1e-4f;
    std::printf("quaternio do librw: %s do glTF\n", conjugar ? "o conjugado" : "o mesmo");
}

static Quat QuatRw(const float q[4])
{
    return conjugar ? makeQuat(q[3], -q[0], -q[1], -q[2]) : makeQuat(q[3], q[0], q[1], q[2]);
}

// o valor de uma trilha no tempo t (linear; a rotação pelo slerp do glTF, pelo caminho mais curto)
static std::vector<float> Amostrar(const Trilha &tr, float t)
{
    const auto &k = tr.chaves;
    size_t c = k[0].size() - 1;
    if (t <= k[0][0]) return std::vector<float>(k[0].begin() + 1, k[0].end());
    if (t >= k.back()[0]) return std::vector<float>(k.back().begin() + 1, k.back().end());
    size_t i = 0;
    while (k[i + 1][0] < t) i++;
    float a = (t - k[i][0]) / (k[i + 1][0] - k[i][0]);
    std::vector<float> r(c);
    if (c == 4) {
        Quat q0 = makeQuat(k[i][4], k[i][1], k[i][2], k[i][3]), q1 = makeQuat(k[i + 1][4], k[i + 1][1], k[i + 1][2], k[i + 1][3]);
        Quat s = slerp(q0, q1, a);
        r = { s.x, s.y, s.z, s.w };
    } else
        for (size_t j = 0; j < c; j++) r[j] = k[i][1 + j] + (k[i + 1][1 + j] - k[i][1 + j]) * a;
    return r;
}

// relê o .dff e os .anm pelo librw e grava os vértices animados como o renderizador de skin dele (o uploadSkinMatrices
// do gl3skin.cpp), um por canto de triângulo (na ordem v[0], v[1], v[2] de cada triângulo); todos = todos os quadros
static int Conferir(const std::string &dff, const std::vector<std::pair<std::string, std::string>> &anims, const std::string &saida, bool todos)
{
    StreamFile in;
    if (!in.open(dff.c_str(), "rb") || !findChunk(&in, ID_CLUMP, nullptr, nullptr)) return 7;
    Clump *lido = Clump::streamRead(&in);
    in.close();
    if (!lido) return 8;
    // todos os pedaços com skin, na ordem do arquivo (o librw guarda os atomics na ordem em que lê)
    std::vector<Atomic *> pedacos;
    FORLIST(lnk, lido->atomics) {
        Atomic *a = Atomic::fromClump(lnk);
        if (Skin::get(a->geometry)) pedacos.push_back(a);
    }
    HAnimHierarchy *lh = HAnimHierarchy::find(lido->getFrame());
    if (pedacos.empty() || !lh) { std::printf("o librw nao achou o skin ou a hierarquia no .dff\n"); return 9; }
    lh->attach();
    for (Atomic *a : pedacos) Skin::setHierarchy(a, lh);
    FILE *fv = std::fopen(saida.c_str(), "w");
    if (!fv) return 11;
    std::fprintf(fv, "# personagem <clipe> <quadro> <canto> x y z (o skin do librw, a 30 quadros por segundo)\n");
    for (const auto &an : anims) {
        StreamFile ain;
        if (!ain.open(an.second.c_str(), "rb") || !findChunk(&ain, ID_ANIMANIMATION, nullptr, nullptr)) return 10;
        Animation *anim = Animation::streamRead(&ain);
        ain.close();
        if (!anim) { std::printf("%s: o librw nao leu a animacao\n", an.second.c_str()); continue; }
        int quadros = (int)std::ceil(anim->duration * 30.0f) + 1;
        for (int f = 0; f < quadros; f++) {
            if (!todos && f % 5 != 0 && f != quadros - 1) continue;
            float t = std::fmin((float)f / 30.0f, anim->duration);
            lh->interpolator->setCurrentAnim(anim);
            lh->interpolator->addTime(t);
            lh->updateMatrices();
            int canto = 0;
            for (Atomic *la : pedacos) {
                Skin *ls = Skin::get(la->geometry);
                Matrix *inv = (Matrix *)ls->inverseMatrices;
                Matrix invAtm, tmp;
                std::vector<Matrix> m(lh->numNodes);
                Matrix::invert(&invAtm, la->getFrame()->getLTM());
                for (int b = 0; b < lh->numNodes; b++) {
                    inv[b].flags = 0;
                    Matrix::mult(&tmp, &lh->matrices[b], &invAtm);
                    Matrix::mult(&m[b], &inv[b], &tmp);
                }
                Geometry *g = la->geometry;
                V3d *vp = g->morphTargets[0].vertices;
                for (int tr = 0; tr < g->numTriangles; tr++)
                    for (int c = 0; c < 3; c++) {
                        int v = g->triangles[tr].v[c];
                        V3d r = { 0, 0, 0 };
                        for (int k = 0; k < 4; k++) {
                            float w = ls->weights[4 * v + k];
                            if (w == 0.0f) continue;
                            V3d p;
                            V3d::transformPoints(&p, &vp[v], 1, &m[ls->indices[4 * v + k]]);
                            r = add(r, scale(p, w));
                        }
                        V3d::transformPoints(&r, &r, 1, la->getFrame()->getLTM());
                        std::fprintf(fv, "personagem %s %d %d %.6f %.6f %.6f\n", an.first.c_str(), f, canto++, r.x, r.y, r.z);
                    }
            }
        }
        anim->destroy();
    }
    std::fclose(fv);
    return 0;
}

int main(int argc, char **argv)
{
    if (argc >= 4 && std::string(argv[1]) == "confere") {
        // confere <modelo.dff> <saida.txt> <clipe.anm>...: os vértices animados de um .dff qualquer (todos os quadros)
        rw::platform = PLATFORM_NULL;
        if (!Engine::init()) return 2;
        registerMeshPlugin();
        registerNativeDataPlugin();
        registerSkinPlugin();
        registerHAnimPlugin();
        if (!Engine::open(nullptr) || !Engine::start()) return 3;
        std::vector<std::pair<std::string, std::string>> anims;
        for (int i = 4; i < argc; i++) {
            std::string a = argv[i];
            size_t b = a.find_last_of("/\\"), e = a.rfind('.');
            size_t ini = b == std::string::npos ? 0 : b + 1;
            anims.push_back({ a.substr(ini, e - ini), a });
        }
        return Conferir(argv[2], anims, argv[3], true);
    }
    if (argc < 3 || !LerEntrada(argv[1])) { std::printf("entrada invalida\n"); return 1; }
    std::string pasta = argv[2];
    rw::platform = PLATFORM_NULL;
    if (!Engine::init()) return 2;
    registerMeshPlugin();
    registerNativeDataPlugin();
    registerSkinPlugin();
    registerHAnimPlugin();
    if (!Engine::open(nullptr) || !Engine::start()) return 3;
    rw::version = 0x36003;
    DecidirConvencao();
    int nb = (int)ossos.size(), nv = (int)verts.size();

    // os frames: a raiz do clump e um por osso (os ossos em pré-ordem: o pai antes dos filhos)
    Frame *raiz = Frame::create();
    std::vector<Frame *> fr(nb);
    for (int b = 0; b < nb; b++) {
        if (ossos[b].pai >= b) { std::printf("os ossos nao estao em pre-ordem\n"); return 4; }
        fr[b] = Frame::create();
        Matrix ml;
        MatrizLocal(&ml, ossos[b].t, ossos[b].r);
        fr[b]->transform(&ml, COMBINEREPLACE);
        (ossos[b].pai < 0 ? raiz : fr[ossos[b].pai])->addChild(fr[b]);
        HAnimData::get(fr[b])->id = 100 + b;
    }
    // a hierarquia no 1º osso: PUSH quando o osso tem um irmão depois dele, POP quando não tem filhos
    std::vector<int32> ids(nb), flags(nb);
    for (int b = 0; b < nb; b++) {
        ids[b] = 100 + b;
        bool filhos = false, irmao = false;
        for (int c = b + 1; c < nb; c++) {
            if (ossos[c].pai == b) filhos = true;
            if (ossos[c].pai == ossos[b].pai) irmao = true;
        }
        flags[b] = (filhos ? 0 : HAnimHierarchy::POP) | (irmao ? HAnimHierarchy::PUSH : 0);
    }
    HAnimHierarchy *hier = HAnimHierarchy::create(nb, flags.data(), ids.data(), 0, 36);
    hier->parentFrame = fr[0];
    HAnimData::get(fr[0])->hierarchy = hier;

    // a geometria: os triângulos soltos, um material, o skin
    Geometry *g = Geometry::create(nv, nv / 3, Geometry::POSITIONS);
    g->allocateData();
    V3d *pos = g->morphTargets[0].vertices;
    for (int v = 0; v < nv; v++) pos[v] = { verts[v].p[0], verts[v].p[1], verts[v].p[2] };
    for (int t = 0; t < nv / 3; t++) {
        g->triangles[t].v[0] = (uint16)(3 * t);
        g->triangles[t].v[1] = (uint16)(3 * t + 1);
        g->triangles[t].v[2] = (uint16)(3 * t + 2);
        g->triangles[t].matId = 0;
    }
    g->matList.appendMaterial(Material::create());
    g->calculateBoundingSphere();
    g->buildMeshes();
    Skin *skin = rwNewT(Skin, 1, MEMDUR_EVENT | ID_SKIN);
    skin->init(nb, nb, nv);
    for (int b = 0; b < nb; b++) {
        std::memcpy(&skin->inverseMatrices[16 * b], ossos[b].inv, 64); // o glTF guarda por coluna: as linhas do RenderWare
        skin->inverseMatrices[16 * b + 3] = 0;
        skin->inverseMatrices[16 * b + 7] = 0;
        skin->inverseMatrices[16 * b + 11] = 0;
        skin->inverseMatrices[16 * b + 15] = 1;
    }
    for (int v = 0; v < nv; v++)
        for (int k = 0; k < 4; k++) {
            skin->indices[4 * v + k] = (uint8)verts[v].j[k];
            skin->weights[4 * v + k] = verts[v].w[k];
        }
    skin->findNumWeights(nv);
    skin->findUsedBones(nv);
    Skin::set(g, skin);

    Clump *clump = Clump::create();
    clump->setFrame(raiz);
    Atomic *a = Atomic::create();
    a->setGeometry(g, 0);
    a->setFrame(raiz);
    clump->addAtomic(a);
    Skin::setHierarchy(a, hier);
    std::string dff = pasta + "/personagem.dff";
    {
        StreamFile out;
        if (!out.open(dff.c_str(), "wb")) return 5;
        clump->streamWrite(&out);
        out.close();
    }

    // os clipes: as chaves de cada osso nos tempos das trilhas dele (e no 0 e no fim); a ordem do librw: a 1ª chave de
    // todos os ossos, a 2ª de todos, e depois cada uma pelo tempo da chave anterior do mesmo osso
    for (const Clipe &c : clipes) {
        float dur = 0;
        for (const Trilha &tr : c.trilhas) dur = std::fmax(dur, tr.chaves.back()[0]);
        std::vector<std::vector<float>> tempos(nb);
        for (int b = 0; b < nb; b++) {
            std::vector<float> &ts = tempos[b];
            ts = { 0.0f, dur };
            for (const Trilha &tr : c.trilhas)
                if (tr.osso == b)
                    for (const auto &k : tr.chaves) ts.push_back(k[0]);
            std::sort(ts.begin(), ts.end());
            ts.erase(std::unique(ts.begin(), ts.end()), ts.end());
        }
        struct Chave { int osso, n; float t; };
        std::vector<Chave> ordem;
        for (int b = 0; b < nb; b++) ordem.push_back({ b, 0, tempos[b][0] });
        for (int b = 0; b < nb; b++) ordem.push_back({ b, 1, tempos[b][1] });
        std::vector<Chave> resto;
        for (int b = 0; b < nb; b++)
            for (size_t n = 2; n < tempos[b].size(); n++) resto.push_back({ b, (int)n, tempos[b][n] });
        std::stable_sort(resto.begin(), resto.end(), [&](const Chave &x, const Chave &y) {
            return tempos[x.osso][x.n - 1] < tempos[y.osso][y.n - 1];
        });
        ordem.insert(ordem.end(), resto.begin(), resto.end());
        Animation *anim = Animation::create(AnimInterpolatorInfo::find(1), (int32)ordem.size(), 0, dur);
        HAnimKeyFrame *kf = (HAnimKeyFrame *)anim->keyframes;
        std::map<std::pair<int, int>, int> onde;
        for (size_t i = 0; i < ordem.size(); i++) {
            const Chave &k = ordem[i];
            onde[{ k.osso, k.n }] = (int)i;
            float t[3] = { ossos[k.osso].t[0], ossos[k.osso].t[1], ossos[k.osso].t[2] };
            float q[4] = { ossos[k.osso].r[0], ossos[k.osso].r[1], ossos[k.osso].r[2], ossos[k.osso].r[3] };
            for (const Trilha &tr : c.trilhas) {
                if (tr.osso != k.osso) continue;
                std::vector<float> v = Amostrar(tr, k.t);
                if (tr.caminho == "translation") for (int j = 0; j < 3; j++) t[j] = v[j];
                else if (tr.caminho == "rotation") for (int j = 0; j < 4; j++) q[j] = v[j];
            }
            kf[i].time = k.t;
            kf[i].q = QuatRw(q);
            kf[i].t = { t[0], t[1], t[2] };
            kf[i].prev = k.n == 0 ? &kf[i] : &kf[onde[{ k.osso, k.n - 1 }]];
        }
        std::string arq = pasta + "/" + c.nome + ".anm";
        StreamFile out;
        if (!out.open(arq.c_str(), "wb")) return 6;
        anim->streamWrite(&out);
        out.close();
        anim->destroy();
        std::printf("%s: %d chaves, %.3f s\n", arq.c_str(), (int)ordem.size(), dur);
    }
    clump->destroy();

    // relê tudo pelo librw e calcula os vértices animados como o renderizador de skin dele
    std::vector<std::pair<std::string, std::string>> anims;
    for (const Clipe &c : clipes) anims.push_back({ c.nome, pasta + "/" + c.nome + ".anm" });
    int r = Conferir(dff, anims, pasta + "/personagem_vertices.txt", false);
    if (r != 0) return r;
    std::printf("%s: %d ossos, %d vertices, %d clipes\n", dff.c_str(), nb, nv, (int)clipes.size());
    return 0;
}
