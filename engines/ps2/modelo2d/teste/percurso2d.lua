-- O percurso do FPS do jogo 2D (a regra de teste de 2026-10-16): o gate junta este arquivo no fim do scripts/jogo.lua.
-- Depois dos autotestes, leva a câmera por cada fase da tabela PERCURSO (ps2.ir: o jogador, ou a câmera na navinha, no
-- ponto x) e mede 20 quadros pelo relógio do EE (ps2.fps). Cada ponto vira uma linha
-- "PERCURSO <fase> x 0 <fps médio> <pior quadro em ms>" (o mesmo formato da engine 3D) e o fim, "PERCURSO FIM ...".
--   PERCURSO = { { fase = "floresta", x0 = 0, x1 = 1440, passo = 160 }, ... }

local P_INICIO = 60      -- os quadros depois do começo do jogo (os autotestes já rodaram antes do laço)
local P_CARGA = 30       -- depois de trocar de fase
local P_ASSENTAR = 8     -- depois de pôr no ponto
local P_MEDIR = 20

PERCURSO_ATIVO = true
local e = { fase = "antes" }
local fases = {}
local soma_ms, quadros_med, pior_ms = 0, 0, 0
local total, pior_geral, menor_fps, soma_geral, quadros_geral = 0, 0, 1000, 0, 0

local function montar()
  for _, f in ipairs(PERCURSO or {}) do
    local pts = {}
    local x = f.x0
    while x <= f.x1 do
      pts[#pts + 1] = x
      x = x + (f.passo or 160)
    end
    fases[#fases + 1] = { def = f, pontos = pts }
  end
end

local function passo(n)
  if e.fase == "fim" then return end
  if e.fase == "antes" then
    if n < P_INICIO then return end
    ps2.fps_mostrar(true)
    montar()
    e.fase, e.f, e.p = "fase", 1, 1
  end
  local f = fases[e.f]
  if not f then
    local media = soma_geral > 0 and (1000.0 * quadros_geral / soma_geral) or 0
    ps2.log(string.format("PERCURSO FIM %d pontos, media %.1f fps, menor %.1f fps, pior quadro %.1f ms", total, media,
                          menor_fps == 1000 and 0 or menor_fps, pior_geral))
    e.fase = "fim"
    PERCURSO_FEITO = true
    return
  end
  if e.fase == "fase" then
    ps2.ir(f.def.fase, f.pontos[1])
    e.fase, e.espera = "carga", P_CARGA
    return
  end
  if e.fase == "carga" or e.fase == "assentar" then
    e.espera = e.espera - 1
    if e.espera <= 0 then
      if e.fase == "carga" then e.fase = "ponto" else e.fase, e.espera = "medir", P_MEDIR end
    end
    return
  end
  local x = f.pontos[e.p]
  if not x then
    e.f, e.p, e.fase = e.f + 1, 1, "fase"
    return
  end
  if e.fase == "ponto" then
    ps2.ir(f.def.fase, x)
    soma_ms, quadros_med, pior_ms = 0, 0, 0
    e.fase, e.espera = "assentar", P_ASSENTAR
    return
  end
  if e.fase == "medir" then
    local _, _, ultimo = ps2.fps()
    soma_ms = soma_ms + ultimo
    quadros_med = quadros_med + 1
    if ultimo > pior_ms then pior_ms = ultimo end
    e.espera = e.espera - 1
    if e.espera > 0 then return end
    local fps = quadros_med > 0 and (1000.0 * quadros_med / soma_ms) or 0
    ps2.log(string.format("PERCURSO %s %.1f %.1f %.1f %.1f", f.def.fase, x, 0, fps, pior_ms))
    total = total + 1
    if pior_ms > pior_geral then pior_geral = pior_ms end
    if fps < menor_fps then menor_fps = fps end
    soma_geral = soma_geral + soma_ms
    quadros_geral = quadros_geral + quadros_med
    e.p, e.fase = e.p + 1, "ponto"
  end
end

local quadro_do_jogo = quadro
function quadro(n)
  if quadro_do_jogo then quadro_do_jogo(n) end
  passo(n)
end
