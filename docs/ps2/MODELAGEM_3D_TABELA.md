# A aba 🧱 Modelagem 3D: a tabela final (item 38)

| Ferramenta | Já existia? | Decisão |
|---|---|---|
| OpenStreetMap (.osm) → prédios e ruas | não | **Integrado** (`Modelagem/Osm.cs`, ODbL com a atribuição nos créditos) |
| Print do openstreetmap.org com o recorte ajustável (38h) | não | **Integrado** (`CapturaMapaWindow`, um print por vez) |
| Relevo GeoTIFF (Copernicus GLO-30, SRTM) → terreno | o terreno por imagem (`Ps2Terreno`) | **Integrado** (`Modelagem/GeoTiff.cs`, leitor próprio: sem compressão, LZW, Deflate, preditores 2 e 3) |
| Google Maps / Earth / Street View | — | **Ignorado (licença):** os termos proíbem extrair e guardar |
| Planta baixa → 3D | não | **Integrado** (`Modelagem/Planta.cs`, sem IA) |
| Imagem → 3D (TripoSR) | sim (Produção IA) | **Só ligado** (a aba aponta para a Produção IA) |
| Direct3D-S2, LightFusion | — | **Ignorado:** precisam conferir o model card e de dependência pesada nova |
| Procedural (build123d, sdf, pyntcloud) | — | **Integrado com código próprio (2026-10-19):** `Modelagem/Procedural.cs`: as formas por distância (esfera, caixa, cilindro, cápsula, toro, cone; união, corte, interseção e a junção macia) numa receita JSON e a nuvem de pontos (.ply texto ou binário, .xyz) viram malha fechada pelo surface nets; `ps1cli ps2 modelagem procedural|nuvem` e a seção 🧩 da aba. Nenhum pacote novo |
| Rigging (mesh2motion) e retargeting (soma-retargeter) | o personagem por .glb; o rigging automático `IaRig` da Produção IA | **Retargeting integrado com código próprio (2026-10-19):** `Modelagem/Retarget.cs`: as animações de outro esqueleto (.bvh, .glb, .gltf, .fbx) entram no .glb do personagem (pares de ossos pelo nome e pelo papel, o giro dos eixos do mundo, a direção de cada osso, o passo pela altura do quadril); `ps1cli ps2 modelagem retarget` e a seção 🦴 da aba. Conferido com o mesmo andar gravado pelo Blender 5.0.1 em .bvh, .fbx e .glb. O mesh2motion continua sendo um app web externo (as animações dele entram pelo retargeting) |
| Otimização: redução quádrica, solda, memória | o agrupamento em grade (`MeshLod`) | **Integrado** (`Modelagem/Otimizacao.cs`) |
| LOD para o `lod.c` | sim (o jogo faz sozinho ao carregar) | **Só ligado** (a aba mostra a estimativa) |
| Quantização da textura em 8 bits | sim (`Ps2Paleta`, `TexturaDoObjeto`) | **Só ligado** |
| Editar no Blender / MeshLab | — | **Integrado** (só abre o programa instalado; nunca embutido) |
| A origem e a licença de cada asset | não | **Integrado** (`assets/ia/<nome>.origem.json`, as atribuições no `AVISOS.TXT` e no `ps2.creditos_avisos`) |
| InterMimic, ProtoMotions, En3D, AI4Animation, audiocraft | — | **Ignorado (licença):** não comerciais |

Provado: os testes de unidade (`Ps2ModelagemTests`: o prédio com o número certo de faces, a planta de um quadrado com 4
paredes, a redução que respeita o limite e a borda, os GeoTIFF de verdade gravados pela libtiff) e um projeto de teste com
a cidade, a sala e o relevo criados pela CLI rodando no Play! (MODELTEST com os 2 objetos, TERRENO e TERRENOJOGO OK).
