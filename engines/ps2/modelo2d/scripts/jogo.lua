-- O jogo 2D de exemplo (item 51e): "Quatro Mundos", uma fase de cada gênero. A regra está no núcleo 2D (C); aqui fica
-- o que o jogo quer a mais, a cada quadro. ps2.* está descrito em src/script.h.

-- A rodada do FPS do gate (a regra do CLAUDE.md, G10 do GATES.md): por onde a câmera anda em cada fase, em pixels do
-- mapa. Cada ponto é medido por 20 quadros e tem de ficar em 58 fps ou mais, sem quadro acima de 20 ms.
PERCURSO = {
  { fase = "floresta", x0 = 0, x1 = 1440, passo = 160 },
  { fase = "masmorra", x0 = 32, x1 = 448, passo = 104 },
  { fase = "espaco", x0 = 0, x1 = 2240, passo = 280 },
  { fase = "arena", x0 = 96, x1 = 288, passo = 64 },
}

function iniciar()
  ps2.log("QUATRO MUNDOS pronto")
end

function quadro(n)
end
