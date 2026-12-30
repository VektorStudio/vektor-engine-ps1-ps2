-- HT2 (28/11/2026): o tempo de cada troca de sala, sem mexer na engine. O gate cola este arquivo no FIM do jogo.lua
-- (depois do teste/percurso.lua, se houver): ele embrulha o ps2.ir_para, o entrar_sala e o quadro do jogo e soma o
-- tempo dos quadros (o último quadro do ps2.fps, pelo relógio do EE) desde a troca aceita até o quadro depois da carga
-- (o quadro da carga é o mais longo e só aparece no ps2.fps do quadro seguinte). Cada troca vira a linha
--   TROCA <de> -> <para> <ms> ms
-- que o tools/verify/tabela_mapa.py junta na tabela por mapa. No emulador é o tempo do emulador; o do DVD (a meta de 12 s)
-- só no console.
do
  local ir, entrar_jogo, quadro_jogo = ps2.ir_para, entrar_sala, quadro
  local pend, de, ms, carregou = nil, nil, 0, false
  ps2.ir_para = function(nome, ...)
    local ok = ir(nome, ...)
    if ok then pend, de, ms, carregou = nome, ps2.sala_atual(), 0, false end
    return ok
  end
  function entrar_sala(nome, ...)
    if pend == nome then carregou = true end
    if entrar_jogo then return entrar_jogo(nome, ...) end
  end
  function quadro(n, ...)
    if pend then
      local _, _, ultimo = ps2.fps()
      ms = ms + (ultimo or 0)
      if carregou == "conta" then
        ps2.log(string.format("TROCA %s -> %s %.1f ms", (de and de ~= "") and de or "-", pend, ms))
        pend, carregou = nil, false
      elseif carregou then
        carregou = "conta" -- mais um quadro: o da carga
      end
    end
    if quadro_jogo then return quadro_jogo(n, ...) end
  end
end
