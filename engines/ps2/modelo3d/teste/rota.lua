-- A rota (07/11/2026, o porte do piloto da rota do PS1, com a regra do FPS do PS2): o gate junta este arquivo no fim do
-- scripts/jogo.lua do jogo, depois do teste/percurso.lua e do teste/robo.lua. Quando o robô acaba (ROBO_FEITO; sem o
-- percurso, no quadro R_INICIO), o piloto joga andando de verdade: em cada sala da tabela ROTA do jogo (ou, sem ela, das
-- salas do PERCURSO), vai a pé de ponto em ponto pelo direcional (ps2.robo_botoes, com a câmera virada de costas para o
-- alvo), aperta o botão do passo ao chegar e espera o tempo pedido. Mede o FPS de cada segundo andado (o relógio do EE,
-- ps2.fps) e conta os segundos abaixo de 58 fps (a regra 5 do CLAUDE.md, a do PS2).
--
-- A tabela do jogo (no jogo.lua dele), opcional:
--   ROTA = {
--     { sala = "ilha", pontos = { {0, -10}, {8, 4}, {12, 20} }, botao = "x", esperar = 2 },
--     { sala = "farol", pontos = { {0, 0}, {0, 6} } },
--   }
-- Sem a tabela: em cada sala do PERCURSO, do meio até dois cantos (até 8 m do meio) e de volta.
-- Linhas (no registro, depois de "PS2ENGINE:LUA "):
--   ROTA SALA <sala> segundos=<n> abaixo=<m> fps_min=<f> pior_ms=<ms> travou=<t>
--   ROTA TRAVOU <sala> <ponto> (x, z)        o jogador não chegou ao ponto (preso: menos de 0,5 m em 3 s)
--   ROTA FIM passos=<feitos>/<todos> segundos=<n> abaixo=<m> fps_min=<f>
-- O gate reprova se faltar o ROTA FIM, se o piloto travar ou se algum segundo ficar abaixo de 58 fps.

local R_INICIO = 450
local R_CARGA = 90        -- os quadros de espera depois de trocar de sala
local R_PERTO = 0.6       -- chegou ao ponto
local R_PRESO_S = 3       -- sem andar 0,5 m nesse tempo: travou
local R_FPS_MIN = 58
local R_BOTOES = { "cima", "direita", "baixo", "esquerda" }
local R_PARADO = 30       -- quadros apertando um botão sem sair do lugar: ele fica de lado por R_EVITAR quadros
local R_EVITAR = 90

local rt = { fase = "antes" }
local rsalas = {}
local feitos, todos, segundos_total, abaixo_total, fps_min_total = 0, 0, 0, 0, 1000

local function rt_montar()
  if type(ROTA) == "table" and #ROTA > 0 then
    for _, s in ipairs(ROTA) do
      local pts = {}
      for _, p in ipairs(s.pontos or {}) do pts[#pts + 1] = { x = p[1], z = p[2] } end
      rsalas[#rsalas + 1] = { sala = s.sala, pontos = pts, botao = s.botao, esperar = s.esperar or 0 }
    end
  elseif type(PERCURSO) == "table" then
    for _, s in ipairs(PERCURSO) do
      local cx, cz = (s.x0 + s.x1) / 2, (s.z0 + s.z1) / 2
      local mx = math.min(8, (s.x1 - s.x0) / 2 - 1)
      local mz = math.min(8, (s.z1 - s.z0) / 2 - 1)
      rsalas[#rsalas + 1] = { sala = s.sala, y = s.y, yaw = s.yaw,
        pontos = { { x = cx, z = cz }, { x = cx + mx, z = cz + mz }, { x = cx - mx, z = cz + mz }, { x = cx, z = cz } } }
    end
  end
  for _, s in ipairs(rsalas) do todos = todos + #s.pontos end
end

local function nova_sala(i)
  rt.sala, rt.ponto, rt.espera = i, 1, R_CARGA
  rt.seg_ms, rt.seg_q, rt.segs, rt.abaixo, rt.fps_min, rt.pior_ms, rt.travou = 0, 0, 0, 0, 1000, 0, 0
  local s = rsalas[i]
  local p = s.pontos[1]
  if p then ps2.ir_para(s.sala, p.x, s.y or 2, p.z, s.yaw or 0) end
  rt.preso_t, rt.preso_d = 0, nil
  -- para onde cada botão leva o jogador (aprendido andando): numa sala de câmera fixa o "cima" não segue o giro da câmera
  rt.dirs, rt.evitar, rt.ult_btn, rt.ult_x, rt.ult_z, rt.parado, rt.cima_ok = {}, {}, nil, nil, nil, 0, nil
end

-- o que o último botão fez: a direção andada no quadro (um salto de mais de 0,5 m é porta ou teleporte, não conta)
local function aprender(x, z)
  local b = rt.ult_btn
  if b and rt.ult_x then
    local mx, mz = x - rt.ult_x, z - rt.ult_z
    local m = math.sqrt(mx * mx + mz * mz)
    if m > 0.01 and m < 0.5 then
      rt.dirs[b] = { x = mx / m, z = mz / m }
      -- o "cima" foi para onde a câmera mandava? (na câmera que segue o jogador, sim; na fixa, só por acaso)
      if b == "cima" and rt.ult_ux then rt.cima_ok = (mx * rt.ult_ux + mz * rt.ult_uz) / m >= 0.8 end
      rt.parado = 0
    elseif m <= 0.01 then
      rt.parado = rt.parado + 1
      if rt.parado >= R_PARADO then
        rt.evitar[b], rt.parado = R_EVITAR, 0
      end
    end
  end
  for k, v in pairs(rt.evitar) do rt.evitar[k] = v > 1 and v - 1 or nil end
end

-- o botão do quadro: o "cima" (com a câmera de costas para o alvo) enquanto ele levar para o alvo; senão o botão que
-- aprendeu a ir mais perto da direção do alvo, ou um ainda não experimentado
local function escolher(ux, uz)
  if not rt.evitar.cima and rt.cima_ok ~= false then return "cima" end
  local melhor, mv = nil, -2
  for _, b in ipairs(R_BOTOES) do
    local v = rt.dirs[b]
    if v and not rt.evitar[b] then
      local dot = v.x * ux + v.z * uz
      if dot > mv then melhor, mv = b, dot end
    end
  end
  if mv < 0.5 then
    for _, b in ipairs(R_BOTOES) do
      if not rt.dirs[b] and not rt.evitar[b] then return b end
    end
  end
  return melhor or "cima"
end

local function fim_sala()
  local s = rsalas[rt.sala]
  ps2.log(string.format("ROTA SALA %s segundos=%d abaixo=%d fps_min=%d pior_ms=%.1f travou=%d", s.sala, rt.segs, rt.abaixo,
    rt.fps_min < 1000 and rt.fps_min or 0, rt.pior_ms, rt.travou))
  segundos_total = segundos_total + rt.segs
  abaixo_total = abaixo_total + rt.abaixo
  if rt.fps_min < fps_min_total then fps_min_total = rt.fps_min end
end

-- o segundo andado: os quadros e os milissegundos somados até passar de 1 s
local function medir()
  local _, _, ultimo = ps2.fps()
  if not ultimo or ultimo <= 0 then return end
  rt.seg_ms = rt.seg_ms + ultimo
  rt.seg_q = rt.seg_q + 1
  if ultimo > rt.pior_ms then rt.pior_ms = ultimo end
  if rt.seg_ms >= 1000 then
    local fps = math.floor(rt.seg_q * 1000 / rt.seg_ms + 0.5)
    rt.segs = rt.segs + 1
    if fps < R_FPS_MIN then rt.abaixo = rt.abaixo + 1 end
    if fps < rt.fps_min then rt.fps_min = fps end
    rt.seg_ms, rt.seg_q = 0, 0
  end
end

local function passo_rota(n)
  if rt.fase == "antes" then
    if PERCURSO_ATIVO and not ROBO_FEITO then return end -- espera o percurso e o robô
    if not PERCURSO_ATIVO and n < R_INICIO then return end
    rt_montar()
    if #rsalas == 0 then
      ps2.log("ROTA FIM passos=0/0 segundos=0 abaixo=0 fps_min=0 (sem ROTA nem PERCURSO)")
      rt.fase = "fim"
      return
    end
    rt.fase = "andando"
    nova_sala(1)
    return
  end
  if rt.fase ~= "andando" then return end
  if rt.espera > 0 then
    rt.espera = rt.espera - 1
    return
  end
  local s = rsalas[rt.sala]
  local p = s.pontos[rt.ponto]
  if not p then
    -- a sala acabou: o botão e a espera do fim, depois a próxima
    if s.botao and not rt.apertou then ps2.robo_botoes(s.botao) rt.apertou = true rt.espera = math.floor((s.esperar or 0) * 60) return end
    rt.apertou = false
    fim_sala()
    if rt.sala >= #rsalas then
      ps2.log(string.format("ROTA FIM passos=%d/%d segundos=%d abaixo=%d fps_min=%d", feitos, todos, segundos_total, abaixo_total,
        fps_min_total < 1000 and fps_min_total or 0))
      rt.fase = "fim"
      return
    end
    nova_sala(rt.sala + 1)
    return
  end
  local x, _, z = ps2.jogador()
  aprender(x, z)
  local dx, dz = p.x - x, p.z - z
  local d = math.sqrt(dx * dx + dz * dz)
  if d < R_PERTO then
    feitos = feitos + 1
    rt.ponto = rt.ponto + 1
    rt.preso_t, rt.preso_d = 0, nil
    rt.cima_ok = nil -- o ponto novo experimenta o "cima" de novo
    return
  end
  -- a câmera de costas para o alvo: o "cima" anda para longe dela, direto ao ponto (na câmera que segue o jogador);
  -- na câmera fixa o giro não vale, e o escolher usa o botão que leva para o alvo
  ps2.girar_camera(math.atan(-dx, -dz))
  local b = escolher(dx / d, dz / d)
  ps2.robo_botoes(b)
  rt.ult_btn, rt.ult_x, rt.ult_z, rt.ult_ux, rt.ult_uz = b, x, z, dx / d, dz / d
  medir()
  rt.preso_t = rt.preso_t + 1
  if not rt.preso_d then rt.preso_d = d end
  if rt.preso_t >= R_PRESO_S * 60 then
    if rt.preso_d - d < 0.5 then
      ps2.log(string.format("ROTA TRAVOU %s %d (%.1f, %.1f)", s.sala, rt.ponto, p.x, p.z))
      rt.travou = rt.travou + 1
      rt.ponto = rt.ponto + 1 -- segue para o próximo (o relatório diz)
    end
    rt.preso_t, rt.preso_d = 0, nil
  end
end

local quadro_antes_da_rota = quadro
function quadro(n)
  if quadro_antes_da_rota then quadro_antes_da_rota(n) end
  passo_rota(n)
end
