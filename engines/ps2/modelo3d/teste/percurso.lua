-- O percurso do FPS (a regra de teste de 2026-10-16): o gate junta este arquivo no fim do scripts/jogo.lua do jogo.
-- Depois dos autotestes, leva o jogador por uma grade de pontos de cada sala da tabela PERCURSO do jogo, vira a câmera
-- para os dois lados em cada ponto e mede os quadros pelo relógio do EE (ps2.fps). Cada ponto vira uma linha
-- "PERCURSO <sala> x z <fps médio> <pior quadro em ms>" e o fim, "PERCURSO FIM ...". O gate reprova se o FPS cair.
--
-- A tabela do jogo (no jogo.lua dele):
--   PERCURSO = {
--     marcas = { 6 },                                   -- as marcas ligadas antes (ex.: a abertura já vista)
--     { sala = "ilha", x0 = -30, x1 = 30, z0 = -30, z1 = 30, passo = 10, y = 4, yaw = 0 },
--     { sala = "ilha", marcas = { 5 }, ... },           -- marcas só desta sala: liga e recarrega a sala (o jogo
--                                                       -- monta outra versão dela, ex.: o farol aceso no fim)
--     ...
--     remotos = { n = 3, ator = "faroleiro" },          -- (DT-164) n jogadores remotos de mentira (o ator dos outros
--                                                       -- do online) em volta do jogador em cada ponto, andando, com o
--                                                       -- IK dos pés: o FPS do ponto já inclui o custo deles
--   }
-- Sem a tabela, o percurso anda 10 m em volta de onde o jogador está, na sala de agora.

local P_INICIO = 450     -- o quadro de começar (o resumo dos autotestes é no 330)
local P_CARGA = 60       -- os quadros de espera depois de trocar de sala
local P_ASSENTAR = 8     -- os quadros de espera depois de pôr o jogador no ponto (cair no chão, a câmera chegar)
local P_MEDIR = 20       -- os quadros medidos em cada direção da câmera
local P_GIROS = { 0, 3.1416 }

PERCURSO_ATIVO = true -- o robô de QA (teste/robo.lua) espera o PERCURSO_FEITO
local estado = { fase = "antes" }
local pontos, salas = {}, {}
local mallocs_antes -- (F2) o alocador no começo do percurso
local soma_ms, quadros_med, pior_ms = 0, 0, 0
local t_ee, t_dma, t_vu, t_gs, t_tex = 0, 0, 0, 0, 0 -- os maiores tempos do Doutor no ponto (us) e as trocas de textura (HT5)
local total_pontos, pior_geral, menor_fps, soma_geral, quadros_geral = 0, 0, 1000, 0, 0
local remotos, ik_max, ik_us_max = {}, 0, 0 -- (DT-164) as entidades dos remotos de mentira e o IK medido

-- os remotos de mentira (DT-164): criados de novo a cada sala carregada (as entidades são da sala)
local function criar_remotos()
  remotos = {}
  local r = type(PERCURSO) == "table" and PERCURSO.remotos
  if type(r) ~= "table" or (r.n or 0) <= 0 then return end
  local x, y, z = ps2.jogador()
  for k = 1, r.n do
    local id = ps2.entidade("remoto", x, y, z)
    if id then
      if r.ator then ps2.entidade_ator(id, r.ator) end
      remotos[#remotos + 1] = id
    end
  end
end

-- em volta do jogador (1,2 m para cada lado, um atrás), virados como a câmera
local function por_remotos()
  if #remotos == 0 then return end
  local x, y, z = ps2.jogador()
  local lados = { { 1.2, 0 }, { -1.2, 0 }, { 0, 1.4 }, { 2.4, 0 }, { -2.4, 0 } }
  for k, id in ipairs(remotos) do
    local l = lados[(k - 1) % #lados + 1]
    ps2.entidade_mover(id, x + l[1], y, z + l[2], 0)
  end
end

local function montar()
  local t = PERCURSO
  if type(t) ~= "table" or #t == 0 then
    local x, y, z = ps2.jogador()
    t = { { sala = ps2.sala_atual() or "", x0 = x - 10, x1 = x + 10, z0 = z - 10, z1 = z + 10, passo = 5, y = y + 1 } }
  elseif type(t.marcas) == "table" then
    for _, m in ipairs(t.marcas) do ps2.marca(m, true) end
  end
  for _, s in ipairs(t) do
    local lista = {}
    local passo = s.passo or 5
    local z = s.z0
    while z <= s.z1 + 1e-3 do
      local x = s.x0
      while x <= s.x1 + 1e-3 do
        lista[#lista + 1] = { x = x, z = z }
        x = x + passo
      end
      z = z + passo
    end
    salas[#salas + 1] = { def = s, pontos = lista }
  end
end

local function fechar_ponto(s, p)
  local fps = quadros_med > 0 and (1000.0 * quadros_med / soma_ms) or 0
  -- depois do fps e do pior quadro: os maiores tempos do Doutor no ponto (o EE, o DMA, a VU1 e o GS, em us), para
  -- saber o que passou dos 16,7 ms quando cai
  -- (sem sala, como a arena de um jogo de luta, o nome vai como "-")
  ps2.log(string.format("PERCURSO %s %.1f %.1f %.1f %.1f ee %d dma %d vu1 %d gs %d tex %d", s.def.sala ~= "" and s.def.sala or "-", p.x, p.z, fps, pior_ms, t_ee, t_dma, t_vu, t_gs, t_tex))
  total_pontos = total_pontos + 1
  if pior_ms > pior_geral then pior_geral = pior_ms end
  if fps < menor_fps then menor_fps = fps end
  soma_geral = soma_geral + soma_ms
  quadros_geral = quadros_geral + quadros_med
end

local function passo_percurso(n)
  local e = estado
  if e.fase == "fim" then return end
  if e.fase == "antes" then
    if n < P_INICIO then return end
    ps2.fps_mostrar(true)
    if ps2.sobrepor then ps2.sobrepor(true) end -- (DT-303) o quadro em paralelo medido só no percurso
    if ps2.dma_espera then ps2.dma_espera(true) end -- (P39) a espera de DMA medida só no percurso
    mallocs_antes = ps2.mallocs and ps2.mallocs() -- (F2) o alocador no percurso: tem de ficar em 0
    montar()
    e.fase, e.s, e.p, e.giro = "sala", 1, 1, 1
  end
  local s = salas[e.s]
  if not s then
    local media = soma_geral > 0 and (1000.0 * quadros_geral / soma_geral) or 0
    ps2.log(string.format("PERCURSO FIM %d pontos, media %.1f fps, menor %.1f fps, pior quadro %.1f ms", total_pontos, media,
                          menor_fps == 1000 and 0 or menor_fps, pior_geral))
    -- (DT-303) o quadro em paralelo no percurso: quantos quadros, quantos com o desenho já pronto quando o EE chegou e os
    -- lugares que pararam o quadro antes da hora
    if ps2.sobrepor then ps2.log("PERCURSO_SOBREPOR " .. ps2.sobrepor()) end
    -- (P39) a maior espera de DMA do quadro no percurso, contra o prazo da tela de crash (5 quadros)
    if ps2.dma_espera then ps2.log(string.format("PERCURSO_DMA pior espera %d us (prazo 83416 us)", ps2.dma_espera())) end
    if mallocs_antes then ps2.log(string.format("PERCURSO_MALLOC %d chamadas ao alocador no percurso (o laco tem de ficar em 0)", ps2.mallocs() - mallocs_antes)) end
    local r = type(PERCURSO) == "table" and PERCURSO.remotos
    if type(r) == "table" and (r.n or 0) > 0 then
      -- (DT-164) o gate confere: os remotos existiram e passaram pelo IK dos pés em todo o percurso medido
      ps2.log(string.format("PERCURSO_REMOTOS %d remotos (%s), ate %d atores com o IK dos pes num quadro, pior %d us de EE no IK", #remotos,
                            r.ator or "-", ik_max, ik_us_max))
      for _, id in ipairs(remotos) do ps2.entidade_apagar(id) end
      remotos = {}
    end
    e.fase = "fim"
    PERCURSO_FEITO = true -- o robô de QA (teste/robo.lua, item 52a) começa depois
    return
  end
  if e.fase == "sala" then
    local recarregar = false
    if type(s.def.marcas) == "table" and e.marcas_sala ~= e.s then
      for _, m in ipairs(s.def.marcas) do ps2.marca(m, true) end
      e.marcas_sala, recarregar = e.s, true
    end
    e.criar_remotos = #remotos == 0
    if s.def.sala ~= "" and (recarregar or (ps2.sala_atual() or "") ~= s.def.sala) then
      ps2.ir_para(s.def.sala, s.pontos[1].x, s.def.y or 2, s.pontos[1].z, s.def.yaw or 0)
      e.criar_remotos = true
    end
    e.fase, e.espera = "carga", P_CARGA
    return
  end
  if e.fase == "carga" then
    e.espera = e.espera - 1
    if e.espera <= 0 then
      if e.criar_remotos then criar_remotos() end
      e.fase = "ponto"
    end
    return
  end
  local p = s.pontos[e.p]
  if not p then
    e.s, e.p, e.giro, e.fase = e.s + 1, 1, 1, "sala"
    return
  end
  if e.fase == "ponto" then
    ps2.teleportar(p.x, s.def.y or 2, p.z)
    ps2.girar_camera(P_GIROS[e.giro])
    if e.giro == 1 then soma_ms, quadros_med, pior_ms, t_ee, t_dma, t_vu, t_gs, t_tex = 0, 0, 0, 0, 0, 0, 0, 0 end
    e.fase, e.espera = "assentar", P_ASSENTAR
    return
  end
  if e.fase == "assentar" then
    e.espera = e.espera - 1
    if e.espera == 2 then por_remotos() end -- (o jogador já no chão; o IK assenta nos 2 quadros antes de medir)
    -- (15/11) P_MEDIR + 1: o ps2.fps() dá o tempo do quadro ANTERIOR; a 1a leitura da medida é o último quadro do
    -- assentar (o teleporte, a câmera virada de uma vez e os remotos postos), não um quadro do ponto. Antes ela entrava
    -- na medida e o último quadro medido ficava de fora: um quadro de 33,2 ms no ponto (-10, 10) da ilha do Farol
    -- aparecia ou não conforme o tamanho do código (o EE dos 20 quadros do ponto de 12 a 14 ms, todos a 16,5-16,9 ms)
    if e.espera <= 0 then e.fase, e.espera = "medir", P_MEDIR + 1 end
    return
  end
  if e.fase == "medir" and e.espera > P_MEDIR then
    e.espera = e.espera - 1 -- a leitura do quadro do assentar fica de fora
    return
  end
  if e.fase == "medir" then
    local _, _, ultimo = ps2.fps()
    soma_ms = soma_ms + ultimo
    quadros_med = quadros_med + 1
    if ultimo > pior_ms then pior_ms = ultimo end
    local ee, dma, vu, gs, tex = ps2.tempos()
    if (tex or 0) > t_tex then t_tex = tex end
    if ee > t_ee then t_ee = ee end
    if dma > t_dma then t_dma = dma end
    if vu > t_vu then t_vu = vu end
    if gs > t_gs then t_gs = gs end
    if #remotos > 0 then
      local n_ik, us_ik = ps2.atores_ik()
      if n_ik > ik_max then ik_max = n_ik end
      if us_ik > ik_us_max then ik_us_max = us_ik end
    end
    e.espera = e.espera - 1
    if e.espera > 0 then return end
    if s.def.sala ~= "" and (ps2.sala_atual() or "") ~= s.def.sala then
      -- uma porta no ponto trocou de sala: a medida tem a carga da sala (não vale); o ponto fica de fora, anotado
      ps2.log(string.format("PERCURSO PULADO %s %.1f %.1f (uma porta levou para %s)", s.def.sala, p.x, p.z, ps2.sala_atual() or "?"))
      e.p, e.giro, e.fase = e.p + 1, 1, "sala"
      return
    end
    if e.p == 1 and e.giro == 1 then ps2.foto("percurso_" .. (s.def.sala ~= "" and s.def.sala or "sala")) end -- a tela de cada sala (com o FPS)
    if e.giro < #P_GIROS then
      e.giro, e.fase = e.giro + 1, "ponto"
    else
      fechar_ponto(s, p)
      e.p, e.giro, e.fase = e.p + 1, 1, "ponto"
    end
  end
end

local quadro_do_jogo = quadro
function quadro(n)
  passo_percurso(n)
  if quadro_do_jogo then quadro_do_jogo(n) end
end
