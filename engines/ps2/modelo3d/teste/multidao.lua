-- A rodada da multidão (U4 da fila do megaprompt, 28/11/2026): o gate junta este arquivo depois do teste/percurso.lua só
-- no jogo que declara PERCURSO.multidao. Depois do percurso, cria n NPCs leves do ator num quadrado de lado m em volta
-- do jogador (com as faixas da IA ligadas), mede 120 quadros e anota a linha PERCURSO_MULTIDAO (os vivos, os desenhados,
-- o FPS, o pior quadro e os tempos do EE, do DMA, da VU1 e do GS, em us); depois apaga a multidão. O gate reprova se o
-- FPS ficar abaixo do alvo do percurso (a regra 5).
--   PERCURSO = { ..., multidao = { n = 1024, ator = "passante", lado = 20 } }
-- Fica num arquivo à parte pelo limite de 64 KB do script do jogo (o Ps2Projeto.ScriptMax).

local MD = { fase = "criar", espera = 0, soma = 0, n = 0, pior = 0, ee = 0, dma = 0, vu = 0, gs = 0 }

local function multidao_passo()
  local md = type(PERCURSO) == "table" and PERCURSO.multidao
  if type(md) ~= "table" or (md.n or 0) <= 0 then return true end
  if MD.fase == "criar" then
    local x, _, z = ps2.jogador()
    local l = (md.lado or 20) / 2
    ps2.ia_faixas(true)
    MD.criados = ps2.multidao(md.ator or "", md.n, { x - l, z - l, x + l, z - l, x + l, z + l, x - l, z + l })
    MD.fase, MD.espera = "assentar", 30
    return false
  end
  if MD.fase == "assentar" then
    MD.espera = MD.espera - 1
    if MD.espera <= 0 then MD.fase, MD.espera = "medir", 120 end
    return false
  end
  local _, _, ultimo = ps2.fps()
  MD.soma, MD.n = MD.soma + ultimo, MD.n + 1
  if ultimo > MD.pior then MD.pior = ultimo end
  local ee, dma, vu, gs = ps2.tempos()
  MD.ee, MD.dma, MD.vu, MD.gs = math.max(MD.ee, ee), math.max(MD.dma, dma), math.max(MD.vu, vu), math.max(MD.gs, gs)
  MD.espera = MD.espera - 1
  if MD.espera > 0 then return false end
  local vivos, desenhados = ps2.multidao_info()
  local fps = MD.soma > 0 and (1000.0 * MD.n / MD.soma) or 0
  ps2.log(string.format("PERCURSO_MULTIDAO %d de %d vivos, %d desenhados (%s): %.1f fps, pior quadro %.1f ms; ee %d dma %d vu1 %d gs %d us",
                        vivos, md.n, desenhados, md.ator or "-", fps, MD.pior, MD.ee, MD.dma, MD.vu, MD.gs))
  ps2.multidao_limpar()
  ps2.ia_faixas(false)
  return true
end

local md_estado = "esperando"
local quadro_antes_da_multidao = quadro
function quadro(n)
  if quadro_antes_da_multidao then quadro_antes_da_multidao(n) end
  if md_estado == "esperando" then
    if not PERCURSO_FEITO then return end
    md_estado, PERCURSO_FEITO = "medindo", false
  end
  if md_estado == "medindo" and multidao_passo() then md_estado, PERCURSO_FEITO = "feito", true end
end
