-- Exemplo minimo de script Lua 5.4 para a Vektor Engine PS2.
-- iniciar() roda uma vez; quadro(n) roda a cada quadro (60 Hz).
-- Consulte engines/ps2/modelo3d/src/script.h para a API completa.

local inicio_x, inicio_y, inicio_z

function iniciar()
  inicio_x, inicio_y, inicio_z = ps2.jogador()
  ps2.log(string.format("HelloPs2 iniciado em %.1f %.1f %.1f", inicio_x, inicio_y, inicio_z))
end

function quadro(n)
  if n % 15 == 0 then
    local x, y, z, no_chao = ps2.jogador()
    ps2.texto(2, 24, 44, string.format("x %.1f  y %.1f  z %.1f%s", x, y, z, no_chao and "" or "  (no ar)"), 90, 110, 128)
  end
  if ps2.botao("triangulo") then
    ps2.teleportar(inicio_x, inicio_y, inicio_z)
  end
end
