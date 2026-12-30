-- A rodada de carga (I1 da fila do megaprompt, 11/11/2026): o gate junta este arquivo depois do teste/percurso.lua só no
-- jogo que declara PERCURSO.carga (hoje o Farol). Depois do percurso, no 1º ponto da 1ª sala, põe n atores pesados com
-- skin em volta do jogador, mede 60 quadros e anota a linha PERCURSO_CARGA (o FPS, o pior quadro e os tempos do EE, do
-- DMA, da VU1 e do GS, em us). É informativa: mostra onde fica o gargalo, não reprova o percurso.
--   PERCURSO = { ..., carga = { n = 3, ator = "faroleiro" } }
-- Fica num arquivo à parte porque o script do jogo vai com no máximo 64 KB (o Ps2Projeto.ScriptMax) e o percurso entra
-- em todos os jogos (o Mesh Depth está a menos de 1 KB do limite). Não mexe no percurso: o gate junta este arquivo depois
-- dele e antes do robô; quando o percurso acaba (PERCURSO_FEITO), a carga segura o robô (PERCURSO_FEITO falso) até medir.

local CG = { fase = "ir", espera = 60, ids = {}, soma = 0, n = 0, pior = 0, ee = 0, dma = 0, vu = 0, gs = 0 }

local function carga_passo()
  local cg = type(PERCURSO) == "table" and PERCURSO.carga
  local s1 = type(PERCURSO) == "table" and PERCURSO[1]
  if type(cg) ~= "table" or (cg.n or 0) <= 0 or type(s1) ~= "table" then return true end
  local p1 = { x = s1.x0, z = s1.z0 } -- o 1º ponto da 1ª sala da tabela (o mesmo do percurso)
  s1 = { def = s1 }
  if CG.fase == "ir" then
    if s1.def.sala ~= "" and (ps2.sala_atual() or "") ~= s1.def.sala then
      ps2.ir_para(s1.def.sala, p1.x, s1.def.y or 2, p1.z, s1.def.yaw or 0)
    end
    CG.fase, CG.espera = "esperar", 60
    return false
  end
  if CG.fase == "esperar" then
    CG.espera = CG.espera - 1
    if CG.espera > 0 then return false end
    ps2.teleportar(p1.x, s1.def.y or 2, p1.z)
    ps2.girar_camera(0)
    local x, y, z = ps2.jogador()
    for k = 1, cg.n do
      local id = ps2.entidade("remoto", x, y, z) -- parados: a carga os põe no lugar
      if id then
        if cg.ator then ps2.entidade_ator(id, cg.ator) end
        CG.ids[#CG.ids + 1] = id
      end
    end
    CG.fase, CG.espera = "assentar", 12
    return false
  end
  if CG.fase == "assentar" then
    CG.espera = CG.espera - 1
    if CG.espera == 2 then
      local x, y, z = ps2.jogador()
      local lados = { { 1.2, 0 }, { -1.2, 0 }, { 0, 1.4 }, { 2.4, 0 }, { -2.4, 0 }, { 0, 2.8 } }
      for k, id in ipairs(CG.ids) do
        local l = lados[(k - 1) % #lados + 1]
        ps2.entidade_mover(id, x + l[1], y, z + l[2], 0)
      end
    end
    if CG.espera <= 0 then CG.fase, CG.espera = "medir", 60 end
    return false
  end
  -- medir
  local _, _, ultimo = ps2.fps()
  CG.soma, CG.n = CG.soma + ultimo, CG.n + 1
  if ultimo > CG.pior then CG.pior = ultimo end
  local ee, dma, vu, gs, tex = ps2.tempos()
  CG.ee, CG.dma, CG.vu, CG.gs = math.max(CG.ee, ee), math.max(CG.dma, dma), math.max(CG.vu, vu), math.max(CG.gs, gs)
  CG.tex = math.max(CG.tex or 0, tex or 0)
  CG.espera = CG.espera - 1
  if CG.espera > 0 then return false end
  local fps = CG.n > 0 and (1000.0 * CG.n / CG.soma) or 0
  ps2.log(string.format("PERCURSO_CARGA %d atores (%s) e o jogador: %.1f fps, pior quadro %.1f ms; ee %d dma %d vu1 %d gs %d us; %d trocas de textura",
                        #CG.ids, cg.ator or "-", fps, CG.pior, CG.ee, CG.dma, CG.vu, CG.gs, CG.tex or 0))
  for _, id in ipairs(CG.ids) do ps2.entidade_apagar(id) end
  CG.ids = {}
  return true
end

local cg_estado = "esperando"
local quadro_antes_da_carga = quadro
function quadro(n)
  if quadro_antes_da_carga then quadro_antes_da_carga(n) end
  if cg_estado == "esperando" then
    if not PERCURSO_FEITO then return end
    cg_estado, PERCURSO_FEITO = "medindo", false
  end
  if cg_estado == "medindo" and carga_passo() then cg_estado, PERCURSO_FEITO = "feito", true end
end
