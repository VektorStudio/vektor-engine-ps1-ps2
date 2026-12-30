# UV e texturas (regras do PS1 e humanoide de teste)

## Regras de textura (o Studio confere: `TextureRules`, painel "UV DA FACE" do Inspetor)

| Regra | O que fazer | Nível |
|---|---|---|
| Formato | Modelo e cenário em **TIM de 4 bits (16 cores)** ou **8 bits (256 cores)** com paleta (CLUT). **16 bits só para imagem de tela** (fundo, abertura): não tem paleta e ocupa 4× a VRAM. | erro |
| Tamanho máximo | No máximo **256×256** (uma página de textura). | erro |
| Tamanho num objeto | Acima de **128** é aviso: 128 basta para quase tudo; 256 só para o personagem principal ou um atlas. | aviso |
| Potência de 2 | Lados **8, 16, 32, 64, 128 ou 256**: a repetição da UV (janela de textura) só funciona assim. | aviso |
| Qualidade | A imagem com mais cores que a paleta vira faixas: simplifique ou use 8 bits. Prefira 4 bits com paleta própria por textura (32 bytes de CLUT). | aviso |
| UV na página | A UV é **um byte por eixo (0..255) dentro da página**: fração 0..1 da textura. Fora disso o PS1 não repete. | erro |
| Meio texel de margem | A UV dos cantos fica no **centro do texel** (X + ½): no atlas, a UV no último texel "vaza" para a ilha vizinha. | aviso |
| UV sem área | Triângulo com UV de área zero pega um texel só. | aviso |

Custo de VRAM: `largura × altura × bits / 8` + paleta (32 bytes em 4 bits, 512 em 8 bits). A textura de teste (256×256, 4 bits) gasta 32 KB.

## UV própria por triângulo

Cada triângulo pode ter UV própria (`MeshTriangle.Uv`, fração 0..1, U para a direita e V para baixo como a TIM). Sem ela, a textura continua projetada pelo mundo (repetição em metros). A UV própria:
- é gravada na cena (`.ps1scene.json`, campo `Uvs` da malha);
- acompanha a edição da malha (virar troca os cantos; subdividir divide a UV pelo meio das arestas; paredes novas da extrusão ficam na projeção);
- vai para o console pela mesma conta da exportação (`TexturePlan.MapMesh`): cada triângulo inteiro, com o centro do texel X virando o byte X (+ o deslocamento da página na VRAM);
- aparece no Viewport (edição com perspectiva certa; Prévia PS1 afim, como o console).

## Humanoide de teste de UV

**Inspetor de Modelos → UV DA FACE → ➕ Humanoide de teste UV**: boneco em pose T (456 triângulos, 1,8 m, pés no chão, de frente para −Z, lado esquerdo em +X) com a textura **`uvck`** (`assets/textures/tex_uvck.tim`, criada se faltar): xadrez de 256×256 em 4 bits, 8×8 setores de 32 texels com o nome (coluna A–H, linha 1–8). Texto legível no modelo = ilha não espelhada; xadrez quadrado = sem esticar.

No Modo Edição (Tab, **3** = faces), clique numa face: o painel mostra a UV de cada canto em fração, em bytes do PS1 e o setor; a imagem mostra a UV do objeto (cinza) e as faces escolhidas (amarelo). **📋 Copiar tabela de UV** copia a tabela abaixo.

Ilhas (peça → setores): Cabeça A1–B2 · Tronco C1–E3 · Quadril F1–F2 · Pescoço F3 · Coxa E G1–G3 · Coxa D H1–H3 · Braço E A4–D4 · Braço D A5–D5 · Antebraço E E4–H4 · Antebraço D E5–H5 · Canela E A6–B7 · Canela D C6–D7 · Mão E E6 · Mão D F6 · Pé E E7–F7 · Pé D G7–H7. Linha 8 e G6–H6 livres.

### Tabela de coordenadas (gerada pelo código: `UvHumanoid.ToMarkdown`)

| Peça | Face | Setores | X, Y (texel) | L × A | U0 | V0 | U1 | V1 | bytes U0,V0 → U1,V1 |
|---|---|---|---|---|---|---|---|---|---|
| Cabeça | frente | A1 | 2, 2 | 17 × 18 | 0.0098 | 0.0098 | 0.0723 | 0.0762 | 2,2 → 18,19 |
| Cabeça | direita | A1–B1 | 21, 2 | 18 × 18 | 0.0840 | 0.0098 | 0.1504 | 0.0762 | 21,2 → 38,19 |
| Cabeça | costas | A1–A2 | 2, 22 | 17 × 18 | 0.0098 | 0.0879 | 0.0723 | 0.1543 | 2,22 → 18,39 |
| Cabeça | esquerda | A1–B2 | 21, 22 | 18 × 18 | 0.0840 | 0.0879 | 0.1504 | 0.1543 | 21,22 → 38,39 |
| Cabeça | topo | A2 | 2, 42 | 17 × 18 | 0.0098 | 0.1660 | 0.0723 | 0.2324 | 2,42 → 18,59 |
| Cabeça | base | A2–B2 | 21, 42 | 17 × 18 | 0.0840 | 0.1660 | 0.1465 | 0.2324 | 21,42 → 37,59 |
| Tronco | frente | C1–D2 | 66, 2 | 32 × 35 | 0.2598 | 0.0098 | 0.3809 | 0.1426 | 66,2 → 97,36 |
| Tronco | direita | D1–D2 | 100, 2 | 17 × 35 | 0.3926 | 0.0098 | 0.4551 | 0.1426 | 100,2 → 116,36 |
| Tronco | costas | C2–D3 | 66, 39 | 32 × 35 | 0.2598 | 0.1543 | 0.3809 | 0.2871 | 66,39 → 97,73 |
| Tronco | esquerda | D2–D3 | 100, 39 | 17 × 35 | 0.3926 | 0.1543 | 0.4551 | 0.2871 | 100,39 → 116,73 |
| Tronco | topo | C3–D3 | 66, 76 | 32 × 17 | 0.2598 | 0.2988 | 0.3809 | 0.3613 | 66,76 → 97,92 |
| Tronco | base | D3–E3 | 100, 76 | 32 × 17 | 0.3926 | 0.2988 | 0.5137 | 0.3613 | 100,76 → 131,92 |
| Quadril | frente | F1 | 162, 2 | 13 × 5 | 0.6348 | 0.0098 | 0.6816 | 0.0254 | 162,2 → 174,6 |
| Quadril | direita | F1 | 177, 2 | 7 × 5 | 0.6934 | 0.0098 | 0.7168 | 0.0254 | 177,2 → 183,6 |
| Quadril | costas | F1 | 162, 9 | 13 × 5 | 0.6348 | 0.0371 | 0.6816 | 0.0527 | 162,9 → 174,13 |
| Quadril | esquerda | F1 | 177, 9 | 7 × 5 | 0.6934 | 0.0371 | 0.7168 | 0.0527 | 177,9 → 183,13 |
| Quadril | topo | F1 | 162, 16 | 13 × 7 | 0.6348 | 0.0645 | 0.6816 | 0.0879 | 162,16 → 174,22 |
| Quadril | base | F1 | 177, 16 | 13 × 7 | 0.6934 | 0.0645 | 0.7402 | 0.0879 | 177,16 → 189,22 |
| Pescoço | frente | F3 | 162, 66 | 9 × 7 | 0.6348 | 0.2598 | 0.6660 | 0.2832 | 162,66 → 170,72 |
| Pescoço | direita | F3 | 173, 66 | 9 × 7 | 0.6777 | 0.2598 | 0.7090 | 0.2832 | 173,66 → 181,72 |
| Pescoço | costas | F3 | 162, 75 | 9 × 7 | 0.6348 | 0.2949 | 0.6660 | 0.3184 | 162,75 → 170,81 |
| Pescoço | esquerda | F3 | 173, 75 | 9 × 7 | 0.6777 | 0.2949 | 0.7090 | 0.3184 | 173,75 → 181,81 |
| Pescoço | topo | F3 | 162, 84 | 9 × 9 | 0.6348 | 0.3301 | 0.6660 | 0.3613 | 162,84 → 170,92 |
| Pescoço | base | F3 | 173, 84 | 9 × 9 | 0.6777 | 0.3301 | 0.7090 | 0.3613 | 173,84 → 181,92 |
| Coxa E | frente | G1–G2 | 194, 2 | 13 × 35 | 0.7598 | 0.0098 | 0.8066 | 0.1426 | 194,2 → 206,36 |
| Coxa E | direita | G1–G2 | 209, 2 | 13 × 35 | 0.8184 | 0.0098 | 0.8652 | 0.1426 | 209,2 → 221,36 |
| Coxa E | costas | G2–G3 | 194, 39 | 13 × 35 | 0.7598 | 0.1543 | 0.8066 | 0.2871 | 194,39 → 206,73 |
| Coxa E | esquerda | G2–G3 | 209, 39 | 13 × 35 | 0.8184 | 0.1543 | 0.8652 | 0.2871 | 209,39 → 221,73 |
| Coxa E | topo | G3 | 194, 76 | 13 × 13 | 0.7598 | 0.2988 | 0.8066 | 0.3457 | 194,76 → 206,88 |
| Coxa E | base | G3 | 209, 76 | 13 × 13 | 0.8184 | 0.2988 | 0.8652 | 0.3457 | 209,76 → 221,88 |
| Coxa D | frente | H1–H2 | 226, 2 | 13 × 35 | 0.8848 | 0.0098 | 0.9316 | 0.1426 | 226,2 → 238,36 |
| Coxa D | direita | H1–H2 | 241, 2 | 13 × 35 | 0.9434 | 0.0098 | 0.9902 | 0.1426 | 241,2 → 253,36 |
| Coxa D | costas | H2–H3 | 226, 39 | 13 × 35 | 0.8848 | 0.1543 | 0.9316 | 0.2871 | 226,39 → 238,73 |
| Coxa D | esquerda | H2–H3 | 241, 39 | 13 × 35 | 0.9434 | 0.1543 | 0.9902 | 0.2871 | 241,39 → 253,73 |
| Coxa D | topo | H3 | 226, 76 | 13 × 13 | 0.8848 | 0.2988 | 0.9316 | 0.3457 | 226,76 → 238,88 |
| Coxa D | base | H3 | 241, 76 | 13 × 13 | 0.9434 | 0.2988 | 0.9902 | 0.3457 | 241,76 → 253,88 |
| Braço E | frente | A4–B4 | 2, 98 | 33 × 13 | 0.0098 | 0.3848 | 0.1348 | 0.4316 | 2,98 → 34,110 |
| Braço E | direita | B4 | 37, 98 | 13 × 13 | 0.1465 | 0.3848 | 0.1934 | 0.4316 | 37,98 → 49,110 |
| Braço E | costas | C4–D4 | 72, 98 | 33 × 13 | 0.2832 | 0.3848 | 0.4082 | 0.4316 | 72,98 → 104,110 |
| Braço E | esquerda | D4 | 107, 98 | 13 × 13 | 0.4199 | 0.3848 | 0.4668 | 0.4316 | 107,98 → 119,110 |
| Braço E | topo | A4–B4 | 2, 113 | 33 × 13 | 0.0098 | 0.4434 | 0.1348 | 0.4902 | 2,113 → 34,125 |
| Braço E | base | B4–C4 | 37, 113 | 33 × 13 | 0.1465 | 0.4434 | 0.2715 | 0.4902 | 37,113 → 69,125 |
| Braço D | frente | A5–B5 | 2, 130 | 33 × 13 | 0.0098 | 0.5098 | 0.1348 | 0.5566 | 2,130 → 34,142 |
| Braço D | direita | B5 | 37, 130 | 13 × 13 | 0.1465 | 0.5098 | 0.1934 | 0.5566 | 37,130 → 49,142 |
| Braço D | costas | C5–D5 | 72, 130 | 33 × 13 | 0.2832 | 0.5098 | 0.4082 | 0.5566 | 72,130 → 104,142 |
| Braço D | esquerda | D5 | 107, 130 | 13 × 13 | 0.4199 | 0.5098 | 0.4668 | 0.5566 | 107,130 → 119,142 |
| Braço D | topo | A5–B5 | 2, 145 | 33 × 13 | 0.0098 | 0.5684 | 0.1348 | 0.6152 | 2,145 → 34,157 |
| Braço D | base | B5–C5 | 37, 145 | 33 × 13 | 0.1465 | 0.5684 | 0.2715 | 0.6152 | 37,145 → 69,157 |
| Antebraço E | frente | E4–F4 | 130, 98 | 35 × 12 | 0.5098 | 0.3848 | 0.6426 | 0.4277 | 130,98 → 164,109 |
| Antebraço E | direita | F4 | 167, 98 | 12 × 12 | 0.6543 | 0.3848 | 0.6973 | 0.4277 | 167,98 → 178,109 |
| Antebraço E | costas | G4–H4 | 204, 98 | 35 × 12 | 0.7988 | 0.3848 | 0.9316 | 0.4277 | 204,98 → 238,109 |
| Antebraço E | esquerda | H4 | 241, 98 | 12 × 12 | 0.9434 | 0.3848 | 0.9863 | 0.4277 | 241,98 → 252,109 |
| Antebraço E | topo | E4–F4 | 130, 112 | 35 × 12 | 0.5098 | 0.4395 | 0.6426 | 0.4824 | 130,112 → 164,123 |
| Antebraço E | base | F4–G4 | 167, 112 | 35 × 12 | 0.6543 | 0.4395 | 0.7871 | 0.4824 | 167,112 → 201,123 |
| Antebraço D | frente | E5–F5 | 130, 130 | 35 × 12 | 0.5098 | 0.5098 | 0.6426 | 0.5527 | 130,130 → 164,141 |
| Antebraço D | direita | F5 | 167, 130 | 12 × 12 | 0.6543 | 0.5098 | 0.6973 | 0.5527 | 167,130 → 178,141 |
| Antebraço D | costas | G5–H5 | 204, 130 | 35 × 12 | 0.7988 | 0.5098 | 0.9316 | 0.5527 | 204,130 → 238,141 |
| Antebraço D | esquerda | H5 | 241, 130 | 12 × 12 | 0.9434 | 0.5098 | 0.9863 | 0.5527 | 241,130 → 252,141 |
| Antebraço D | topo | E5–F5 | 130, 144 | 35 × 12 | 0.5098 | 0.5645 | 0.6426 | 0.6074 | 130,144 → 164,155 |
| Antebraço D | base | F5–G5 | 167, 144 | 35 × 12 | 0.6543 | 0.5645 | 0.7871 | 0.6074 | 167,144 → 201,155 |
| Canela E | frente | A6–A7 | 2, 162 | 12 × 45 | 0.0098 | 0.6348 | 0.0527 | 0.8066 | 2,162 → 13,206 |
| Canela E | direita | A6–A7 | 16, 162 | 12 × 45 | 0.0645 | 0.6348 | 0.1074 | 0.8066 | 16,162 → 27,206 |
| Canela E | costas | A6–B7 | 30, 162 | 12 × 45 | 0.1191 | 0.6348 | 0.1621 | 0.8066 | 30,162 → 41,206 |
| Canela E | esquerda | B6–B7 | 44, 162 | 12 × 45 | 0.1738 | 0.6348 | 0.2168 | 0.8066 | 44,162 → 55,206 |
| Canela E | topo | A7 | 2, 209 | 12 × 12 | 0.0098 | 0.8184 | 0.0527 | 0.8613 | 2,209 → 13,220 |
| Canela E | base | A7 | 16, 209 | 12 × 12 | 0.0645 | 0.8184 | 0.1074 | 0.8613 | 16,209 → 27,220 |
| Canela D | frente | C6–C7 | 66, 162 | 12 × 45 | 0.2598 | 0.6348 | 0.3027 | 0.8066 | 66,162 → 77,206 |
| Canela D | direita | C6–C7 | 80, 162 | 12 × 45 | 0.3145 | 0.6348 | 0.3574 | 0.8066 | 80,162 → 91,206 |
| Canela D | costas | C6–D7 | 94, 162 | 12 × 45 | 0.3691 | 0.6348 | 0.4121 | 0.8066 | 94,162 → 105,206 |
| Canela D | esquerda | D6–D7 | 108, 162 | 12 × 45 | 0.4238 | 0.6348 | 0.4668 | 0.8066 | 108,162 → 119,206 |
| Canela D | topo | C7 | 66, 209 | 12 × 12 | 0.2598 | 0.8184 | 0.3027 | 0.8613 | 66,209 → 77,220 |
| Canela D | base | C7 | 80, 209 | 12 × 12 | 0.3145 | 0.8184 | 0.3574 | 0.8613 | 80,209 → 91,220 |
| Mão E | frente | E6 | 130, 162 | 13 × 4 | 0.5098 | 0.6348 | 0.5566 | 0.6465 | 130,162 → 142,165 |
| Mão E | direita | E6 | 145, 162 | 8 × 4 | 0.5684 | 0.6348 | 0.5957 | 0.6465 | 145,162 → 152,165 |
| Mão E | costas | E6 | 130, 168 | 13 × 4 | 0.5098 | 0.6582 | 0.5566 | 0.6699 | 130,168 → 142,171 |
| Mão E | esquerda | E6 | 145, 168 | 8 × 4 | 0.5684 | 0.6582 | 0.5957 | 0.6699 | 145,168 → 152,171 |
| Mão E | topo | E6 | 130, 174 | 13 × 8 | 0.5098 | 0.6816 | 0.5566 | 0.7090 | 130,174 → 142,181 |
| Mão E | base | E6 | 145, 174 | 13 × 8 | 0.5684 | 0.6816 | 0.6152 | 0.7090 | 145,174 → 157,181 |
| Mão D | frente | F6 | 162, 162 | 13 × 4 | 0.6348 | 0.6348 | 0.6816 | 0.6465 | 162,162 → 174,165 |
| Mão D | direita | F6 | 177, 162 | 8 × 4 | 0.6934 | 0.6348 | 0.7207 | 0.6465 | 177,162 → 184,165 |
| Mão D | costas | F6 | 162, 168 | 13 × 4 | 0.6348 | 0.6582 | 0.6816 | 0.6699 | 162,168 → 174,171 |
| Mão D | esquerda | F6 | 177, 168 | 8 × 4 | 0.6934 | 0.6582 | 0.7207 | 0.6699 | 177,168 → 184,171 |
| Mão D | topo | F6 | 162, 174 | 13 × 8 | 0.6348 | 0.6816 | 0.6816 | 0.7090 | 162,174 → 174,181 |
| Mão D | base | F6 | 177, 174 | 13 × 8 | 0.6934 | 0.6816 | 0.7402 | 0.7090 | 177,174 → 189,181 |
| Pé E | frente | E7 | 130, 194 | 7 × 6 | 0.5098 | 0.7598 | 0.5332 | 0.7793 | 130,194 → 136,199 |
| Pé E | direita | E7 | 139, 194 | 19 × 6 | 0.5449 | 0.7598 | 0.6152 | 0.7793 | 139,194 → 157,199 |
| Pé E | costas | F7 | 160, 194 | 7 × 6 | 0.6270 | 0.7598 | 0.6504 | 0.7793 | 160,194 → 166,199 |
| Pé E | esquerda | F7 | 169, 194 | 19 × 6 | 0.6621 | 0.7598 | 0.7324 | 0.7793 | 169,194 → 187,199 |
| Pé E | topo | E7 | 130, 202 | 7 × 19 | 0.5098 | 0.7910 | 0.5332 | 0.8613 | 130,202 → 136,220 |
| Pé E | base | E7 | 139, 202 | 7 × 19 | 0.5449 | 0.7910 | 0.5684 | 0.8613 | 139,202 → 145,220 |
| Pé D | frente | G7 | 194, 194 | 7 × 6 | 0.7598 | 0.7598 | 0.7832 | 0.7793 | 194,194 → 200,199 |
| Pé D | direita | G7 | 203, 194 | 19 × 6 | 0.7949 | 0.7598 | 0.8652 | 0.7793 | 203,194 → 221,199 |
| Pé D | costas | H7 | 224, 194 | 7 × 6 | 0.8770 | 0.7598 | 0.9004 | 0.7793 | 224,194 → 230,199 |
| Pé D | esquerda | H7 | 233, 194 | 19 × 6 | 0.9121 | 0.7598 | 0.9824 | 0.7793 | 233,194 → 251,199 |
| Pé D | topo | G7 | 194, 202 | 7 × 19 | 0.7598 | 0.7910 | 0.7832 | 0.8613 | 194,202 → 200,220 |
| Pé D | base | G7 | 203, 202 | 7 × 19 | 0.7949 | 0.7910 | 0.8184 | 0.8613 | 203,202 → 209,220 |

## Modelos importados com UV e textura

**📂 Importar modelo...** agora traz a UV e a imagem de textura:
- **glTF/GLB:** `TEXCOORD_0` e a imagem da `baseColorTexture` do material (embutida no .glb, em `data:` base64 ou em arquivo ao lado).
- **OBJ:** `vt` e o `map_Kd` do .mtl. O OBJ mede V de baixo para cima e é invertido para a TIM.

Como o Studio converte:
- Cada material com imagem vira um **objeto separado**, porque no PS1 cada objeto usa uma textura.
- A imagem vira uma textura do projeto (`ModelTextureImport`): até **128×128** em potência de 2, 4 bits se couber em 16 cores, senão 8 bits, com o rótulo "Modelo: &lt;imagem&gt;".
- A cor das faces texturizadas é 128 (a textura sem mudar).
- UV fora de 0..1 (ladrilho repetido) é deslocada por números inteiros para dentro da página. O que ainda passar é preso na borda, e as regras de UV avisam.

Testado com os modelos PSX da documentação externa: `characters__extras.glb` tem 35 personagens, cada um com a sua textura e UV.
