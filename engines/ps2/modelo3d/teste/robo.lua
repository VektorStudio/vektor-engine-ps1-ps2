-- O robô de QA (item 52a): o gate junta este arquivo no fim do scripts/jogo.lua do jogo, depois do teste/percurso.lua.
-- Quando o percurso do FPS acaba (PERCURSO_FEITO), o robô anda sozinho pelos mesmos pontos de cada sala da tabela
-- PERCURSO do jogo: em cada ponto, anda um quadrado (frente, direita, trás, esquerda; os botões do direcional pelo
-- ps2.robo_botoes, o mesmo caminho do controle) e, a cada quadro, confere o jogador contra as caixas da sala
-- (ps2.robo_conferir: atravessou uma caixa, ficou dentro de uma, caiu do mapa) e anota o tempo do quadro. Em cada sala
-- também confere as entidades vivas (ps2.robo_entidades: nenhuma dentro de uma caixa ou abaixo do chão) e entra em cada
-- porta destrancada (ps2.robo_porta): ela tem de levar para o destino dela.
-- Linhas (no registro, depois de "PS2ENGINE:LUA "):
--   ROBO <sala> <x> <y> <z> <pior quadro ms> <maior EE us> <falhas> [motivos]   um ponto (o Studio desenha o mapa de calor;
--                                                                              y = os pés do jogador no ponto)
--   ROBO PULADO <sala> <x> <z> <motivo>                                     o ponto caiu dentro de um objeto
--   ROBO SPAWN <sala> <vivas> <ruins>
--   ROBO PORTA <sala> <n> <destino> ok|falha|trancada
--   ROBO FIM <pontos> pontos, <falhas> falhas, ...
-- O gate reprova se alguma falha aparecer.

local R_INICIO = 450   -- sem o percurso: o quadro de começar (o resumo dos autotestes é no 330)
local R_CARGA = 60     -- os quadros de espera depois de trocar de sala
local R_ASSENTAR = 60  -- os quadros de espera depois de pôr o jogador no ponto (cair no chão: 4 m levam ~55 quadros)
local R_LADO = 15      -- os quadros andando para cada lado (0,75 m a 3 m/s)
local R_PORTA = 150    -- os quadros esperando a porta levar (o fade e a carga)
local R_FIRME = 30     -- os quadros da sala nova clarear (SALA_FADE = 20, sala.h) antes de pedir a volta ou de entrar na porta
local R_LADOS = { "cima", "direita", "baixo", "esquerda" }
local R_LENTO_MS = 20  -- a regra do FPS: nenhum quadro acima de 20 ms

local rb = { fase = "antes" }
local rsalas = {}
local r_pontos, r_falhas, r_pulados, r_portas, r_trancadas, r_vivas = 0, 0, 0, 0, 0, 0

local function r_montar()
  local t = PERCURSO
  if type(t) ~= "table" or #t == 0 then
    local x, y, z = ps2.jogador()
    t = { { sala = ps2.sala_atual() or "", x0 = x - 10, x1 = x + 10, z0 = z - 10, z1 = z + 10, passo = 5, y = y + 1 } }
  end
  for _, s in ipairs(t) do
    local lista, passo, z = {}, s.passo or 5, s.z0
    while z <= s.z1 + 1e-3 do
      local x = s.x0
      while x <= s.x1 + 1e-3 do
        lista[#lista + 1] = { x = x, z = z }
        x = x + passo
      end
      z = z + passo
    end
    rsalas[#rsalas + 1] = { def = s, pontos = lista }
  end
end

local function r_ir(s, x, z)
  ps2.ir_para(s.def.sala, x, s.def.y or 2, z, s.def.yaw or 0)
  rb.fase, rb.espera, rb.depois = "carga", R_CARGA, rb.fase_volta or "spawn"
end

local function r_fechar_ponto(s, p)
  local motivos, n = "", 0
  if rb.bits & 1 ~= 0 then motivos, n = motivos .. " atravessou", n + 1 end
  if rb.bits & 2 ~= 0 then motivos, n = motivos .. " dentro", n + 1 end
  if rb.bits & 4 ~= 0 then motivos, n = motivos .. " caiu", n + 1 end
  -- o quadro lento vai anotado (o mapa de calor pinta de vermelho), mas não conta como falha: a regra do FPS é a do percurso
  if rb.pior > R_LENTO_MS then motivos = motivos .. " quadro_lento" end
  ps2.log(string.format("ROBO %s %.1f %.2f %.1f %.1f %d %d%s", s.def.sala, p.x, rb.py or 0, p.z, rb.pior, rb.ee, n, motivos))
  r_pontos = r_pontos + 1
  r_falhas = r_falhas + n
end

local function passo_robo(n)
  local e = rb
  if e.fase == "fim" then return end
  if e.fase == "antes" then
    if PERCURSO_ATIVO and not PERCURSO_FEITO then return end -- espera o percurso do FPS acabar
    if not PERCURSO_ATIVO and n < R_INICIO then return end
    r_montar()
    e.fase, e.s = "sala", 1
  end
  local s = rsalas[e.s]
  if not s then
    ps2.log(string.format("ROBO FIM %d pontos, %d falhas, %d pulados, %d portas (%d trancadas), %d entidades conferidas",
                          r_pontos, r_falhas, r_pulados, r_portas, r_trancadas, r_vivas))
    e.fase = "fim"
    ROBO_FEITO = true
    return
  end
  if e.fase == "sala" then
    e.p, e.fase_volta = 1, "spawn"
    if s.def.sala ~= "" then
      r_ir(s, s.pontos[1].x, s.pontos[1].z)
    else
      e.fase = "spawn"
    end
    return
  end
  if e.fase == "carga" then
    e.espera = e.espera - 1
    if e.espera <= 0 then e.fase = e.depois end
    return
  end
  if e.fase == "spawn" then
    local vivas, ruins = ps2.robo_entidades()
    ps2.log(string.format("ROBO SPAWN %s %d %d", s.def.sala, vivas, ruins))
    r_vivas, r_falhas = r_vivas + vivas, r_falhas + ruins
    e.fase = "ponto"
    return
  end
  if e.fase == "ponto" then
    local p = s.pontos[e.p]
    if not p then
      e.fase, e.porta = "porta", 1
      return
    end
    ps2.teleportar(p.x, s.def.y or 2, p.z)
    e.fase, e.espera, e.bits, e.pior, e.ee, e.lado, e.salto = "assentar", R_ASSENTAR, 0, 0, 0, 1, false
    return
  end
  local p = s.pontos[e.p]
  if e.fase == "assentar" then
    e.espera = e.espera - 1
    if e.espera > 0 then return end
    local x, y, z = ps2.jogador()
    e.py = y
    if ps2.robo_conferir(x, z) & 2 ~= 0 then
      ps2.log(string.format("ROBO PULADO %s %.1f %.1f dentro de um objeto", s.def.sala, p.x, p.z))
      r_pulados = r_pulados + 1
      e.p, e.fase = e.p + 1, "ponto"
      return
    end
    e.px, e.pz, e.fase, e.espera = x, z, "andar", R_LADO
    return
  end
  if e.fase == "andar" then
    if s.def.sala ~= "" and (ps2.sala_atual() or "") ~= s.def.sala then
      -- uma porta no caminho levou para outra sala: o ponto fecha com o que andou e o robô volta
      r_fechar_ponto(s, p)
      e.p, e.fase_volta = e.p + 1, "ponto"
      r_ir(s, (s.pontos[e.p] or p).x, (s.pontos[e.p] or p).z)
      return
    end
    local x, _, z = ps2.jogador()
    -- mais de 0,5 m num quadro (andando são 5 cm) é um teleporte (uma porta, uma cena): não é passo, não confere
    if (x - e.px) * (x - e.px) + (z - e.pz) * (z - e.pz) > 0.25 then e.salto = true end
    if not e.salto then e.bits = e.bits | ps2.robo_conferir(e.px, e.pz) end
    e.px, e.pz = x, z
    local _, _, ultimo = ps2.fps()
    if ultimo > e.pior and not e.salto then e.pior = ultimo end
    local ee = math.floor(ps2.tempos())
    if ee > e.ee and not e.salto then e.ee = ee end
    e.espera = e.espera - 1
    if e.espera > 0 then
      ps2.robo_botoes(R_LADOS[e.lado])
      return
    end
    if e.lado < #R_LADOS then
      e.lado, e.espera = e.lado + 1, R_LADO
      ps2.robo_botoes(R_LADOS[e.lado])
      return
    end
    r_fechar_ponto(s, p)
    e.p, e.fase = e.p + 1, "ponto"
    return
  end
  if e.fase == "porta" then
    -- (15/11) depois de uma porta, o robô volta para a sala: as portas lidas antes de ela carregar seriam as da outra
    -- sala (o Ponto Morto, com 7 salas ligadas, lia "posto 3 diner"). Espera a sala certa (até R_PORTA quadros)
    if (ps2.sala_atual() or "") ~= s.def.sala then
      e.fora = (e.fora or 0) + 1
      if e.fora < R_PORTA then
        e.firme = 0
        return
      end
    end
    -- e espera a sala firmar (o fade de entrada, 20 quadros): o jogador posto dentro de uma porta enquanto a sala clareia
    -- deixa as portas desarmadas (elas só armam quando ele sai de todas), e a porta nunca levaria
    e.firme = (e.firme or 0) + 1
    if e.firme < R_FIRME then return end
    e.fora, e.firme = 0, 0
    local x0, y0, z0, x1, _, z1, destino, marca = ps2.robo_porta(e.porta)
    if not x0 then
      e.s, e.fase = e.s + 1, "sala"
      return
    end
    r_portas = r_portas + 1
    if marca > 0 and not ps2.marca(marca) then
      ps2.log(string.format("ROBO PORTA %s %d %s trancada", s.def.sala, e.porta, destino))
      r_trancadas = r_trancadas + 1
      e.porta = e.porta + 1
      return
    end
    e.destino = destino
    ps2.teleportar((x0 + x1) / 2, y0 + 0.05, (z0 + z1) / 2)
    e.fase, e.espera = "porta_espera", R_PORTA
    return
  end
  if e.fase == "porta_espera" then
    local agora = ps2.sala_atual() or ""
    e.espera = e.espera - 1
    -- (15/11) chegou: espera a sala nova clarear antes de pedir a volta (o ps2.ir_para é recusado durante o fade)
    if agora == e.destino and e.espera > 0 and (e.clareia or 0) < R_FIRME then
      e.clareia = (e.clareia or 0) + 1
      return
    end
    e.clareia = 0
    if agora == e.destino or e.espera <= 0 then
      local ok = agora == e.destino
      ps2.log(string.format("ROBO PORTA %s %d %s %s", s.def.sala, e.porta, e.destino, ok and "ok" or "falha"))
      if not ok then r_falhas = r_falhas + 1 end
      e.porta, e.fase_volta = e.porta + 1, "porta"
      if agora ~= s.def.sala then
        -- volta para a sala (na volta, as portas só armam depois que o jogador sai de todas: chega no 1º ponto)
        r_ir(s, s.pontos[1].x, s.pontos[1].z)
      else
        e.fase = "porta"
      end
    end
  end
end

local quadro_antes_do_robo = quadro
function quadro(n)
  passo_robo(n)
  if quadro_antes_do_robo then quadro_antes_do_robo(n) end
end
