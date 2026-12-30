-- O que cada sala do jogo de PS2 põe no mundo, lido no PC (item 52a: a oclusão de ambiente calculada no PC).
-- Roda o scripts/jogo.lua do jogo (com o cena_sala do cena.json já no fim) no Lua 5.4 do PC (tools/ps2_setup/lua_pc.sh),
-- com a API "ps2" imitada: o ps2.objeto anota o objeto; as marcas (ps2.marca) começam desligadas (a versão de começo de
-- cada sala); o resto não faz nada. Para cada sala pedida, chama o cena_sala(nome) e o entrar_sala(nome), como a engine
-- faz na troca de sala (sala.c). Depois (DT-200), se o jogo tem a tabela PERCURSO, roda de novo cada sala dela com as
-- marcas que o percurso do gate liga até aquele ponto (as de PERCURSO.marcas e as de cada ponto, somadas na ordem, como
-- o teste/percurso.lua faz): as versões da sala por marca (ex.: a ilha do fim com o farol aceso).
-- Saída: uma linha por objeto, separada por tabs: "OBJ <sala> <modelo> <x> <y> <z> <giro> <escala>" e, nas versões com
-- marcas, uma 9ª coluna com as marcas em ordem ("1,6"); um erro do script numa sala vira "ERRO <sala> <motivo>" (os
-- objetos postos antes do erro ficam).
-- Uso: lua.exe tools/ps2_lua/salas.lua <jogo.lua> <sala> [<sala> ...]
--
-- O mapa do jogo (o Studio: as abas 👾 Spawns e 🏠 Cena mostram o mundo que o script monta): com --mapa logo depois do
-- script, anota também, separado por tabs:
--   ENT <sala> <tipo> <x> <y> <z> <id>            cada ps2.entidade (mob, npc, chefe, remoto...)
--   ATOR <sala> <id> <nome>                        o ps2.entidade_ator dela (o nome do ator animado)
--   PORTA <sala> <minx miny minz maxx maxy maxz> <destino> <x> <y> <z> <giro>
--   PAREDE <sala> <ax ay az bx by bz>
--   SPAWN <sala> <tipo> <x> <y> <z>               cada ps2.spawn
--   IR <sala> <destino> <x> <y> <z> <giro>         cada ps2.ir_para (sala "-" = no iniciar e no novo_jogo: o começo)
-- e roda antes o iniciar() e o novo_jogo(). As versões das salas por marca (o PERCURSO) ficam de fora no mapa.

local mapa = arg[2] == "--mapa"
if mapa then table.remove(arg, 2) end
local arquivo = arg[1]
if not arquivo then
  print("ERRO - uso: lua salas.lua <script> <sala> ...")
  os.exit(1)
end
local f = io.open(arquivo, "rb")
if not f then
  print("ERRO - não abriu " .. arquivo)
  os.exit(1)
end
local fonte = f:read("a")
f:close()

local atual, versao = "", ""
local objetos = 0
local ligadas = {} -- as marcas ligadas da versão que está rodando
local nada = function() return nil end
local ps2 = setmetatable({}, { __index = function() return nada end })

function ps2.objeto(modelo, x, y, z, giro, escala, colide)
  if type(modelo) == "number" then modelo = "#" .. math.tointeger(modelo) end
  print(string.format("OBJ\t%s\t%s\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f%s", atual, tostring(modelo), tonumber(x) or 0, tonumber(y) or 0,
                      tonumber(z) or 0, tonumber(giro) or 0, tonumber(escala) or 1, versao ~= "" and ("\t" .. versao) or ""))
  if colide ~= nil and not colide then print("SEMCOL") end -- MJ6: o objeto de antes não bloqueia (nem faz sombra)
  objetos = objetos + 1
  return objetos
end
local ids = 0
local function txt(v) return (tostring(v):gsub("[%c]", " ")) end
local function num(v) return tonumber(v) or 0 end
if not mapa then
  -- MJ6 (a luz assada no PC): as lâmpadas, a ambiente e as paredes de cada versão de sala, na ordem em que o jogo põe
  --   SALA <sala> <marcas>                         uma sala começa (o PC zera as lâmpadas e as paredes dela)
  --   LUZ <sala> <x y z r g b alcance sombra> <marcas>
  --   AMB <sala> <r g b> <marcas>
  --   PAR <sala> <ax ay az bx by bz> <marcas>
  --   LUZLIMPAR / PARLIMPAR <sala> <marcas>
  function ps2.luz_assada(x, y, z, r, g, b, alcance, sombra)
    print(string.format("LUZ\t%s\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f\t%d\t%s", atual, num(x), num(y), num(z), num(r), num(g), num(b),
                        num(alcance), sombra and 1 or 0, versao))
    return 0
  end
  function ps2.luz_assada_ambiente(r, g, b)
    print(string.format("AMB\t%s\t%.6f\t%.6f\t%.6f\t%s", atual, num(r), num(g), num(b), versao))
  end
  function ps2.luzes_assadas_limpar() print(string.format("LUZLIMPAR\t%s\t%s", atual, versao)) end
  function ps2.parede(ax, ay, az, bx, by, bz)
    print(string.format("PAR\t%s\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f\t%.6f\t%s", atual, num(ax), num(ay), num(az), num(bx), num(by), num(bz), versao))
    return 0
  end
  function ps2.paredes_limpar() print(string.format("PARLIMPAR\t%s\t%s", atual, versao)) end
end
if mapa then
  function ps2.entidade(tipo, x, y, z)
    ids = ids + 1
    print(string.format("ENT	%s	%s	%.4f	%.4f	%.4f	%d	%s", atual, txt(tipo), num(x), num(y), num(z), ids, versao))
    return ids
  end
  function ps2.entidade_ator(id, nome) print(string.format("ATOR	%s	%s	%s	%s", atual, txt(id), txt(nome), versao)) end
  function ps2.porta(ax, ay, az, bx, by, bz, destino, x, y, z, giro)
    print(string.format("PORTA	%s	%.4f	%.4f	%.4f	%.4f	%.4f	%.4f	%s	%.4f	%.4f	%.4f	%.4f", atual, num(ax), num(ay), num(az), num(bx),
                        num(by), num(bz), txt(destino), num(x), num(y), num(z), num(giro)))
    return true
  end
  function ps2.parede(ax, ay, az, bx, by, bz)
    print(string.format("PAREDE	%s	%.4f	%.4f	%.4f	%.4f	%.4f	%.4f", atual, num(ax), num(ay), num(az), num(bx), num(by), num(bz)))
    return true
  end
  function ps2.spawn(tipo, x, y, z)
    ids = ids + 1
    print(string.format("SPAWN	%s	%s	%.4f	%.4f	%.4f	%s", atual, txt(tipo), num(x), num(y), num(z), versao))
    return ids
  end
  function ps2.ir_para(destino, x, y, z, giro)
    print(string.format("IR	%s	%s	%.4f	%.4f	%.4f	%.4f", atual ~= "" and atual or "-", txt(destino), num(x), num(y), num(z), num(giro)))
    return true
  end
end
function ps2.marca(n, valor)
  n = math.tointeger(tonumber(n)) or -1
  if valor == nil then return ligadas[n] == true end
  ligadas[n] = valor and true or nil
end
function ps2.marcas_zerar() ligadas = {} end
function ps2.sala_atual() return atual end
function ps2.jogador() return 0.0, 0.0, 0.0, true end
function ps2.quadro() return 0 end
function ps2.inventario_qtd() return 0 end
function ps2.fita_modo() return 0 end
function ps2.modelos() return 0 end
function ps2.atores() return 0 end

local env = {
  ps2 = ps2, math = math, string = string, table = table, utf8 = utf8, coroutine = coroutine,
  pairs = pairs, ipairs = ipairs, next = next, type = type, tostring = tostring, tonumber = tonumber, select = select,
  error = error, assert = assert, pcall = pcall, xpcall = xpcall, setmetatable = setmetatable, getmetatable = getmetatable,
  rawget = rawget, rawset = rawset, rawequal = rawequal, rawlen = rawlen, unpack = table.unpack, print = nada,
}
env._G = env

-- no mapa, o que a compilação acrescenta ao script (cinematica_tocar, cena_sala, spawns_sala...) e o PC não tem vira
-- uma função vazia: a sala segue até o fim, em vez de parar no 1º nome que falta
if mapa then setmetatable(env, { __index = function() return nada end }) end

local chunk, err = load(fonte, "@jogo.lua", "t", env)
if not chunk then
  print("ERRO - " .. tostring(err))
  os.exit(1)
end
local ok, e = pcall(chunk)
if not ok then
  print("ERRO - " .. tostring(e))
  os.exit(1)
end

-- uma sala com as marcas dadas ligadas (e só elas), como a engine na troca de sala
local function rodar(sala, marcas)
  atual = sala
  ligadas = {}
  for _, m in ipairs(marcas) do ligadas[m] = true end
  if not mapa then print(string.format("SALA\t%s\t%s", atual, versao)) end
  for _, nome in ipairs({ "cena_sala", "spawns_sala", "entrar_sala" }) do
    local fn = rawget(env, nome)
    if type(fn) == "function" then
      local ok2, e2 = pcall(fn, atual)
      if not ok2 then print(string.format("ERRO\t%s\t%s: %s", atual, nome, tostring(e2))) end
    end
  end
end

if mapa then
  -- o começo do jogo: onde o iniciar() e o novo_jogo() mandam o jogador (o ps2.ir_para deles)
  atual = ""
  for _, nome in ipairs({ "iniciar", "novo_jogo" }) do
    local fn = rawget(env, nome)
    if type(fn) == "function" then
      local ok2, e2 = pcall(fn)
      if not ok2 then print(string.format("ERRO	-	%s: %s", nome, tostring(e2))) end
    end
  end
end

for i = 2, #arg do
  versao = ""
  rodar(arg[i], {})
end
if mapa then
  -- o que só aparece com uma marca ligada (ex.: o cão que volta depois do fusível): cada sala de novo com uma marca de
  -- cada vez, de 1 a 64; as linhas levam a marca no fim e o Studio guarda só o que não está na sala como ela começa
  for m = 1, 64 do
    versao = tostring(m)
    for i = 2, #arg do rodar(arg[i], { m }) end
  end
  os.exit(0)
end

-- as versões das salas do PERCURSO com as marcas (as somadas até cada ponto; a mesma sala com as mesmas marcas, uma vez)
local P = rawget(env, "PERCURSO")
if type(P) == "table" then
  local soma, tem = {}, {}
  local function juntar(t)
    if type(t) ~= "table" then return end
    for _, m in ipairs(t) do
      local n = math.tointeger(tonumber(m))
      if n and not tem[n] then
        tem[n] = true
        soma[#soma + 1] = n
      end
    end
  end
  juntar(P.marcas)
  local feitas = {}
  for _, s in ipairs(P) do
    if type(s) == "table" then
      juntar(s.marcas)
      if type(s.sala) == "string" and s.sala ~= "" and #soma > 0 then
        local ord = {}
        for k, n in ipairs(soma) do ord[k] = n end
        table.sort(ord)
        local chave = table.concat(ord, ",")
        if not feitas[s.sala .. "@" .. chave] then
          feitas[s.sala .. "@" .. chave] = true
          versao = chave
          rodar(s.sala, ord)
        end
      end
    end
  end
end
