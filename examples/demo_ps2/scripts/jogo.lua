-- Script do jogo (Lua 5.4). O Studio/ps1cli embute este arquivo no jogo a cada build.
-- iniciar() roda uma vez; quadro(n) roda a cada quadro (60 por segundo). A API está em engines/ps2/modelo3d/src/script.h.

local inicio_x, inicio_y, inicio_z

function iniciar()
  inicio_x, inicio_y, inicio_z = ps2.jogador()
  ps2.log(string.format("iniciar: jogador em %.1f %.1f %.1f", inicio_x, inicio_y, inicio_z))
end

function quadro(n)
  -- a posição do jogador no HUD (linha 2), atualizada 4 vezes por segundo
  if n % 15 == 0 then
    local x, y, z, no_chao = ps2.jogador()
    ps2.texto(2, 24, 44, string.format("x %.1f  y %.1f  z %.1f%s", x, y, z, no_chao and "" or "  (no ar)"), 90, 110, 128)
  end
  -- triângulo: volta ao começo
  if ps2.botao("triangulo") then
    ps2.teleportar(inicio_x, inicio_y, inicio_z)
  end
end
