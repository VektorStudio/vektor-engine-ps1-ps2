# Peso por categoria de modelo

Cada tipo de modelo tem um limite de triângulos, tirado do **custo medido neste motor** no emulador (ver [VELOCIDADE_DO_DESENHO.md](VELOCIDADE_DO_DESENHO.md)):

| Categoria | Limite | Por quê |
|---|---|---|
| Jogador | 300 triângulos | personagem: ~0,2 linha do quadro por triângulo do modelo inteiro → até ~60 das 263 linhas |
| Inimigo / personagem | 300 triângulos | o mesmo; o número de inimigos ao mesmo tempo é a regra "Personagens" |
| Objeto do cenário | 300 triângulos | cenário: ~0,56 linha por triângulo na tela → um objeto inteiro na tela fica em ~80 linhas |
| Objeto solto (entidade, coletável) | 120 triângulos | é pequeno e aparece muitas vezes |

Acima do limite é **aviso**; acima do dobro, **excesso**. O total do quadro (tudo junto) continua na regra **Processador**.

Não são os números de outro jogo. O "3.000 triângulos por quadro" do Silent Hill vale para o código em assembly da Konami. Neste motor, o quadro de teste com 183 triângulos de sala e 3 personagens já usa 229 das 263 linhas.

## Onde aparece

- **Regra de peso** (canto do Viewport e painel da sala), linha **Peso por categoria**: o maior modelo de cada categoria contra o limite, e o nome dos que passaram.
- **Importar modelo:** um modelo acima do limite entra na cena, mas a barra de status avisa e o log diz quantos triângulos tem e qual é o limite.

Código: `src/Ps1Engine.Core/World/AssetCategories.cs`. Testes: `AssetCategoriesTests`, que confere os limites, a categoria pelo papel ou pelo tipo, a sala de exemplo dentro dos limites (cão 252, jogador 204), uma esfera de 992 triângulos como excesso, e a importação pesada avisando.
