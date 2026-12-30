-- Confere no PC um scripts/jogo.lua do jogo de PS2 (o escrito à mão ou o gerado pela IA) antes de ir para o console.
-- Roda no Lua 5.4.6 de 32 bits do PC (tools/ps2_setup/lua_pc.sh), o mesmo do jogo, com:
--   * só as bibliotecas que o jogo abre (base sem dofile/loadfile, table, string, math, utf8, coroutine; sem io e os);
--   * a API "ps2" imitada com as MESMAS checagens de argumento do engines/ps2/modelo3d/src/script.c (linha do HUD de 1
--     a 6, botões pelo nome, números onde o C pede números);
--   * iniciar() e depois quadro(1..N) com botões simulados (cada botão apertado em algum momento) e um jogador que anda;
--   * a memória: o jogo dá ao Lua uma área fixa de 1 MB (arena.c); aqui o script não pode passar de 900 KB;
--   * o tempo: cada chamada tem um teto de instruções do Lua (um quadro do PS2 tem 1/60 s para tudo).
-- Saída (uma linha): "VALIDO quadros=N kb=K logs=L textos=T" ou "ERRO <motivo>" (código de saída 0 ou 1).
-- Uso: lua.exe tools/ps2_lua/validar.lua <scripts/jogo.lua> [quadros]

local arquivo, quadros = arg[1], tonumber(arg[2] or "300")
if not arquivo then
  print("ERRO uso: lua validar.lua <script> [quadros]")
  os.exit(1)
end
local f = io.open(arquivo, "rb")
if not f then
  print("ERRO não abriu " .. arquivo)
  os.exit(1)
end
local fonte = f:read("a")
f:close()

local MEMORIA_KB, INSTRUCOES = 900, 200000
local BOTOES = { "cima", "baixo", "esquerda", "direita", "x", "quadrado", "circulo", "triangulo", "l1", "r1", "l2", "r2", "start", "select" }
local apertados, quadro_atual, logs, textos = {}, 0, 0, 0
local jog = { x = 0.0, y = 0.0, z = -4.0, chao = true }

local function inteiro(v, i, nome)
  if math.type(v) == "integer" then return v end
  if type(v) == "number" and v == math.floor(v) then return math.tointeger(v) end
  if type(v) == "string" and tonumber(v) and math.tointeger(tonumber(v)) then return math.tointeger(tonumber(v)) end
  error(string.format("bad argument #%d to '%s' (number has no integer representation)", i, nome), 3)
end
local function numero(v, i, nome)
  local n = tonumber(v)
  if n == nil then error(string.format("bad argument #%d to '%s' (number expected, got %s)", i, nome, type(v)), 3) end
  return n
end
local function texto(v, i, nome, opcional)
  if v == nil and opcional then return "" end
  if type(v) == "string" or type(v) == "number" then return tostring(v) end
  error(string.format("bad argument #%d to '%s' (string expected, got %s)", i, nome, type(v)), 3)
end

local ps2 = {}
function ps2.log(t) texto(t, 1, "log"); logs = logs + 1 end
function ps2.texto(linha, x, y, t, r, g, b)
  linha = inteiro(linha, 1, "texto")
  -- (15/11) de 0 a 6, como o script.c (a linha 0 é a do título da engine, que o jogo apaga)
  if linha < 0 or linha > 6 then error("bad argument #1 to 'texto' (linha do HUD de 0 a 6)", 2) end
  inteiro(x, 2, "texto"); inteiro(y, 3, "texto"); texto(t, 4, "texto", true)
  if r ~= nil then inteiro(r, 5, "texto") end
  if g ~= nil then inteiro(g, 6, "texto") end
  if b ~= nil then inteiro(b, 7, "texto") end
  textos = textos + 1
end
function ps2.jogador() return jog.x, jog.y, jog.z, jog.chao end
function ps2.teleportar(x, y, z) jog.x, jog.y, jog.z = numero(x, 1, "teleportar"), numero(y, 2, "teleportar"), numero(z, 3, "teleportar") end
function ps2.botao(n)
  n = texto(n, 1, "botao")
  for _, b in ipairs(BOTOES) do
    if b == n then return apertados[n] == true end
  end
  error("bad argument #1 to 'botao' (botão desconhecido)", 2)
end
function ps2.som(i, vol)
  i = inteiro(i, 1, "som")
  if vol ~= nil then inteiro(vol, 2, "som") end
  return -1 -- o projeto de conferência não tem sons: o jogo devolve -1 quando o som não existe
end
function ps2.quadro() return quadro_atual end
function ps2.tecla(hid) inteiro(hid, 1, "tecla"); return false end
function ps2.mouse() return 0, 0, 0 end
function ps2.luz(i, dx, dy, dz, r, g, b)
  i = inteiro(i, 1, "luz")
  if i < 1 or i > 3 then error("bad argument #1 to 'luz' (luz de 1 a 3)", 2) end
  numero(dx, 2, "luz"); numero(dy, 3, "luz"); numero(dz, 4, "luz"); numero(r, 5, "luz"); numero(g, 6, "luz"); numero(b, 7, "luz")
end
function ps2.luz_ambiente(r, g, b) numero(r, 1, "luz_ambiente"); numero(g, 2, "luz_ambiente"); numero(b, 3, "luz_ambiente") end
function ps2.luz_padrao() end
function ps2.luz_neutra() end
function ps2.luz_modo(m)
  if m ~= nil and m ~= "sh" and m ~= "half_lambert" then error("luz_modo: \"sh\" ou \"half_lambert\"", 2) end
  return m or "sh"
end
function ps2.vibrar(sp, forca, sg)
  numero(sp, 1, "vibrar")
  if forca ~= nil then inteiro(forca, 2, "vibrar") end
  if sg ~= nil then numero(sg, 3, "vibrar") end
end
local PRESSOES = { direita = true, esquerda = true, cima = true, baixo = true, triangulo = true, circulo = true, x = true, quadrado = true,
                   l1 = true, r1 = true, l2 = true, r2 = true }
function ps2.pressao(n)
  n = texto(n, 1, "pressao")
  if not PRESSOES[n] then error("bad argument #1 to 'pressao' (botão sem pressão)", 2) end
  return apertados[n] and 255 or 0
end
function ps2.analogico() return 0.0, 0.0, 0.0, 0.0 end
function ps2.agua(x, z, larg, prof, nivel, amp, r, g, b)
  for i, v in ipairs({ x, z, larg, prof, nivel }) do numero(v, i, "agua") end
  if amp ~= nil then numero(amp, 6, "agua") end
  if r ~= nil then numero(r, 7, "agua"); numero(g, 8, "agua"); numero(b, 9, "agua") end
end
function ps2.agua_desligar() end
-- DS11 j (20/11/2026): o mar, as boias e os corpos com física como no script.c (antes faltavam aqui)
function ps2.mar(x, z, larg, prof, nivel, cx, cz, r, g, b)
  local a = { x, z, larg, prof, nivel }
  for i = 1, 5 do numero(a[i], i, "mar") end
  local o = { cx, cz, r, g, b }
  for i = 1, 5 do if o[i] ~= nil then numero(o[i], i + 5, "mar") end end
end
function ps2.mar_jogar(x, z, f) numero(x, 1, "mar_jogar"); numero(z, 2, "mar_jogar"); if f ~= nil then inteiro(f, 3, "mar_jogar") end end
function ps2.boia(x, y, z, lado, dens, ent)
  numero(x, 1, "boia"); numero(y, 2, "boia"); numero(z, 3, "boia")
  if lado ~= nil then numero(lado, 4, "boia") end
  if dens ~= nil then numero(dens, 5, "boia") end
  if ent ~= nil then inteiro(ent, 6, "boia") end
  return 1
end
function ps2.boia_ler(n) inteiro(n, 1, "boia_ler"); return 0, 0, 0, 0, 0 end
function ps2.boias_limpar() end
local FORMAS = { esfera = true, caixa = true, capsula = true }
function ps2.corpo(forma, x, y, z, t, massa)
  if not FORMAS[texto(forma, 1, "corpo")] then error("bad argument #1 to 'corpo' (esfera, caixa ou capsula)", 2) end
  numero(x, 2, "corpo"); numero(y, 3, "corpo"); numero(z, 4, "corpo")
  if type(t) == "table" then for i = 1, #t do numero(t[i], 5, "corpo") end else numero(t, 5, "corpo") end
  if massa ~= nil then numero(massa, 6, "corpo") end
  return 1
end
function ps2.corpo_colocar(id, x, y, z) inteiro(id, 1, "corpo_colocar"); numero(x, 2, "corpo_colocar"); numero(y, 3, "corpo_colocar"); numero(z, 4, "corpo_colocar"); return true end
function ps2.corpo_empurrar(id, vx, vy, vz) inteiro(id, 1, "corpo_empurrar"); numero(vx, 2, "corpo_empurrar"); numero(vy, 3, "corpo_empurrar"); numero(vz, 4, "corpo_empurrar"); return true end
function ps2.corpo_material(id, q, a) inteiro(id, 1, "corpo_material"); numero(q, 2, "corpo_material"); numero(a, 3, "corpo_material"); return true end
function ps2.corpo_posicao(id) inteiro(id, 1, "corpo_posicao"); return 0, 0, 0, 0, false end
function ps2.corpo_apagar(id) inteiro(id, 1, "corpo_apagar") end
function ps2.corpos_limpar() end
function ps2.olhar(x, y, z) numero(x, 1, "olhar"); numero(y, 2, "olhar"); numero(z, 3, "olhar") end
function ps2.olhar_parar() end
function ps2.bloom(f) inteiro(f, 1, "bloom") end
function ps2.neblina(c, f, r, g, b)
  numero(c, 1, "neblina"); numero(f, 2, "neblina")
  if r ~= nil then numero(r, 3, "neblina"); numero(g, 4, "neblina"); numero(b, 5, "neblina") end
end
function ps2.neblina_desligar() end
function ps2.reflexo(o, f) inteiro(o, 1, "reflexo"); inteiro(f, 2, "reflexo"); return true end
function ps2.inspetor_vram(l) return true end
function ps2.mira() return nil end
function ps2.rw_modelo(c, x, y, z) texto(c, 1, "rw_modelo"); return 1 end
function ps2.rw_mover(n, x, y, z) inteiro(n, 1, "rw_mover") end
function ps2.rw_apagar(n) inteiro(n, 1, "rw_apagar") end
function ps2.rw_texturas(c) texto(c, 1, "rw_texturas"); return 1, 0 end
function ps2.rw_instancias(n, t) inteiro(n, 1, "rw_instancias"); return true end
function ps2.rw_sombra(n, ligar) inteiro(n, 1, "rw_sombra"); return true end
-- DS11 i (20/11/2026): a sombra da luz e o decal como no script.c (antes aceitavam qualquer coisa)
function ps2.sombra_luz(dx, dy, dz) numero(dx, 1, "sombra_luz"); numero(dy, 2, "sombra_luz"); numero(dz, 3, "sombra_luz") end
function ps2.decal(...)
  local a = { ... }
  for i = 1, 7 do numero(a[i], i, "decal") end
  for i = 8, 11 do if a[i] ~= nil then numero(a[i], i, "decal") end end
  return 1
end
function ps2.decals_limpar() end
function ps2.pausa(ligar) end
function ps2.pausa_item(n) end
function ps2.pausado() return false end
function ps2.som3d(n, x, y, z, vol, alcance) inteiro(n, 1, "som3d"); return 0 end
function ps2.som_mover(c, x, y, z) end
function ps2.creditos(linhas, vel) end
function ps2.creditos_ativos() return false end
function ps2.creditos_parar() end
function ps2.reverb(modo, prof) return true end
function ps2.voz(caminho, vol) return true end
function ps2.voz_tocando() return false end
function ps2.voz_parar() end
-- o lip-sync (item 52b): quem fala (uma entidade ou "jogador", DT-180) e a boca agora
function ps2.falante(n) if type(n) == "string" then if n ~= "jogador" then error("ps2.falante: o texto aceito e \"jogador\"", 2) end return end if n ~= nil then inteiro(n, 1, "falante") end end
function ps2.boca() return 0, 0 end
function ps2.salvar(t, v) texto(t, 1, "salvar"); if v ~= nil then inteiro(v, 2, "salvar") end return true end
function ps2.carregar() return nil end
function ps2.lugar_bom(x, z, r) return numero(x, 1, "lugar_bom"), numero(z, 2, "lugar_bom"), false end
-- o jogo de terror (o porte do PS1, 07-08/11): as mesmas checagens do script.c
function ps2.lanterna(liga, ...) local a = { ... } for i = 1, #a do numero(a[i], i + 1, "lanterna") end end
function ps2.lanterna_ligada() return false end
function ps2.lanterna_bateu() return nil end
local CLIMA = { chuva = true, neve = true, nada = true }
function ps2.clima(tipo, f, vx, vz)
  if not CLIMA[texto(tipo, 1, "clima")] then error("bad argument #1 to 'clima' (chuva, neve ou nada)", 2) end
  if f ~= nil then numero(f, 2, "clima") end
  if vx ~= nil then numero(vx, 3, "clima") end
  if vz ~= nil then numero(vz, 4, "clima") end
end
function ps2.relampago(f) if f ~= nil then numero(f, 1, "relampago") end end
function ps2.relampagos(a, b) if a ~= nil then numero(a, 1, "relampagos") end if b ~= nil then numero(b, 2, "relampagos") end end
-- DS11 g (20/11/2026): a poca, o brilho, o eco, a gradação e a profundidade como no script.c (L_poca, L_brilho, L_eco,
-- L_gradacao, L_profundidade): antes a poca tinha 3 números, o brilho pedia inteiro e os outros faltavam
function ps2.poca(x, y, z, r) numero(x, 1, "poca"); numero(y, 2, "poca"); numero(z, 3, "poca"); numero(r, 4, "poca") return 1 end
function ps2.pocas_limpar() end
function ps2.grao(f) numero(f, 1, "grao") end
function ps2.vinheta(f) numero(f, 1, "vinheta") end
local brilho_atual, eco_atual = 0.0, 0.0
function ps2.brilho(b) if b ~= nil then brilho_atual = numero(b, 1, "brilho") end return brilho_atual end
function ps2.eco(f) if f ~= nil then eco_atual = numero(f, 1, "eco") end return eco_atual end
local GRADACOES = { hospital = true, frio = true, sepia = true, nenhuma = true }
function ps2.gradacao(a, ...)
  if type(a) == "number" then
    local r = { ... }
    numero(r[1], 2, "gradacao"); numero(r[2], 3, "gradacao")
    for i = 3, 5 do if r[i] ~= nil then numero(r[i], i + 1, "gradacao") end end
    return true
  end
  return GRADACOES[texto(a, 1, "gradacao", true)] == true
end
function ps2.profundidade(foco, fim, jeito)
  numero(foco, 1, "profundidade"); numero(fim, 2, "profundidade")
  if jeito ~= nil then texto(jeito, 3, "profundidade") end
  return "camadas"
end
function ps2.profundidade_desligar() end
function ps2.corte(q) if q ~= nil then inteiro(q, 1, "corte") end end
function ps2.clarao(r, g, b, f, q) numero(r, 1, "clarao"); numero(g, 2, "clarao"); numero(b, 3, "clarao") end
function ps2.trocar_botao(a, b) texto(a, 1, "trocar_botao"); texto(b, 2, "trocar_botao"); return true end
function ps2.botoes_padrao() end
function ps2.diario(t, v) texto(t, 1, "diario"); if v ~= nil then inteiro(v, 2, "diario") end return 1 end
function ps2.diario_gravar() return true end
-- DS11 f (20/11/2026): como na engine (script.c, L_idioma_tabela): o nome e a tabela; devolve o número do idioma (antes a
-- imitação esperava a tabela no 1º argumento e recusava a chamada certa)
function ps2.idioma_tabela(nome, t)
  texto(nome, 1, "idioma_tabela")
  if type(t) ~= "table" then error("bad argument #2 to 'idioma_tabela' (table expected)", 2) end
  return 1
end
function ps2.idioma(i) if i ~= nil then texto(i, 1, "idioma") end return "pt" end
function ps2.traduzir(t) return texto(t, 1, "traduzir") end
-- DS11 h (20/11/2026): o susto, a nota, o fôlego, o veneno e o combate como no script.c (antes aceitavam qualquer coisa)
function ps2.susto(t)
  if type(t) ~= "table" then error("bad argument #1 to 'susto' (table expected)", 2) end
  texto(t.sala, 1, "susto")
  if t.area ~= nil and type(t.area) ~= "table" then error("susto: area = {x0, z0, x1, z1}", 2) end
  for _, k in ipairs({ "entrar", "som", "tremor", "marca" }) do if t[k] ~= nil then numero(t[k], 1, "susto") end end
  return 1
end
function ps2.sustos_limpar() end
function ps2.nota(n, t, x) inteiro(n, 1, "nota"); texto(t, 2, "nota"); texto(x, 3, "nota", true); return true end
function ps2.notas() return {} end
function ps2.sala_vista(s) return false end
function ps2.caderno_salvar() return true end
function ps2.caderno_carregar() return false end
function ps2.caderno_mapa(liga) end
function ps2.dano_pendente() return 0 end
function ps2.folego(s) numero(s, 1, "folego") end
function ps2.folego_valor() return 1.0 end
function ps2.envenenar(f, s) numero(f, 1, "envenenar"); numero(s, 2, "envenenar") end
function ps2.curar() end
function ps2.envenenado() return false end
function ps2.zona_perigo(tipo, x0, z0, x1, z1, ...) texto(tipo, 1, "zona_perigo"); numero(x0, 2, "zona_perigo"); numero(z0, 3, "zona_perigo"); numero(x1, 4, "zona_perigo"); numero(z1, 5, "zona_perigo"); return 1 end
function ps2.zonas_perigo_limpar() end
function ps2.esconder(liga) end
function ps2.escondido() return false end
function ps2.vida_hud(...) end
function ps2.tensao(m) numero(m, 1, "tensao") end
function ps2.impacto(tipo, x, y, z, f) texto(tipo, 1, "impacto"); numero(x, 2, "impacto"); numero(y, 3, "impacto"); numero(z, 4, "impacto"); return 1 end
function ps2.fala(t, v) texto(t, 1, "fala"); return 1.0 end
function ps2.visao_paredes(liga) end
function ps2.ouvir(x, z, r) numero(x, 1, "ouvir"); numero(z, 2, "ouvir"); numero(r, 3, "ouvir"); return 0 end
function ps2.marca(n, v) inteiro(n, 1, "marca"); return false end
function ps2.marcas_salvar() return true end
function ps2.marcas_zerar() end
function ps2.ir_para(s) texto(s, 1, "ir_para"); return true end
function ps2.porta(x1, y1, z1, x2, y2, z2, d) texto(d, 7, "porta"); return true end
function ps2.sala_atual() return "" end
-- DS11 g (20/11/2026): a caixa (6 números) e o ponto, ou os pontos do trilho (de 2 a 16, x y z de cada), como no camera.c
function ps2.camera_fixa(...)
  local a = { ... }
  for i = 1, 9 do numero(a[i], i, "camera_fixa") end
  return true
end
function ps2.camera_trilho(x1, y1, z1, x2, y2, z2, p)
  local c = { x1, y1, z1, x2, y2, z2 }
  for i = 1, 6 do numero(c[i], i, "camera_trilho") end
  if type(p) ~= "table" then error("bad argument #7 to 'camera_trilho' (table expected)", 2) end
  if #p % 3 ~= 0 or #p / 3 < 2 or #p / 3 > 16 then error("camera_trilho: de 2 a 16 pontos (x, y, z de cada)", 2) end
  for i = 1, #p do numero(p[i], 7, "camera_trilho") end
  return true
end
function ps2.camera_limpar() end
local trauma = 0.0
function ps2.camera_suave(a, d)
  if a ~= nil then numero(a, 1, "camera_suave") end
  if d ~= nil then numero(d, 2, "camera_suave") end
end
function ps2.camera_parede(ligar) end
function ps2.tremor(q)
  if q ~= nil then trauma = math.max(0.0, math.min(1.0, trauma + numero(q, 1, "tremor"))) end
  return trauma
end
function ps2.modo_foto(ligar) end
function ps2.entidade(t) texto(t, 1, "entidade"); return 1 end
function ps2.entidade_config() end
function ps2.patrulha() return true end
function ps2.hitbox(n, nome, dx, dy, dz, raio, mult)
  inteiro(n, 1, "hitbox"); texto(nome, 2, "hitbox")
  numero(dx, 3, "hitbox"); numero(dy, 4, "hitbox"); numero(dz, 5, "hitbox"); numero(raio, 6, "hitbox")
  if mult ~= nil then numero(mult, 7, "hitbox") end
  return true
end
function ps2.dano(n, d) inteiro(n, 1, "dano"); inteiro(d, 2, "dano") end
function ps2.acertar(x, y, z, raio, d)
  numero(x, 1, "acertar"); numero(y, 2, "acertar"); numero(z, 3, "acertar"); numero(raio, 4, "acertar"); inteiro(d, 5, "acertar")
  return nil
end
function ps2.mirar(ligar, giro) if ligar and giro ~= nil then numero(giro, 2, "mirar") end end
function ps2.entidade_ik(n, ligar) inteiro(n, 1, "entidade_ik"); return true end
function ps2.entidade_info() return { x = 0, y = 0, z = 0, yaw = 0, hp = 1, estado = "parado", estagio = 1 } end
function ps2.entidade_apagar() end
-- as paletas por faixa do editor de personagem (item 53f): a do jogador e a de cada ator (0 = a base)
function ps2.paleta(k) if k == nil then return 0 end inteiro(k, 1, "paleta"); return k == 0 end
function ps2.entidade_paleta(n, k) inteiro(n, 1, "entidade_paleta"); inteiro(k, 2, "entidade_paleta"); return k == 0 end
function ps2.campo(x0, z0, l) numero(x0, 1, "campo"); numero(z0, 2, "campo"); numero(l, 3, "campo") end
-- (15/11, o Ponto Morto) as funções que faltavam aqui e que o jogo usa: as mesmas checagens do script.c
function ps2.som_id(n) texto(n, 1, "som_id"); return 0 end
function ps2.objeto(n, x, y, z, g, e, c)
  texto(n, 1, "objeto"); numero(x, 2, "objeto"); numero(y, 3, "objeto"); numero(z, 4, "objeto")
  if g ~= nil then numero(g, 5, "objeto") end
  if e ~= nil then numero(e, 6, "objeto") end
  return 1
end
function ps2.objeto_mover(n) inteiro(n, 1, "objeto_mover") end
function ps2.objeto_esconder(n) inteiro(n, 1, "objeto_esconder") end
function ps2.objetos_limpar() end
function ps2.modelos() return {} end
function ps2.parede(...) for i, v in ipairs({ ... }) do numero(v, i, "parede") end return 1 end
function ps2.paredes_limpar() end
function ps2.luz_assada(x, y, z, r, g, b, a) for i, v in ipairs({ x, y, z, r, g, b, a }) do numero(v, i, "luz_assada") end return true end
function ps2.luz_assada_ambiente(r, g, b) numero(r, 1, "luz_assada_ambiente"); numero(g, 2, "luz_assada_ambiente"); numero(b, 3, "luz_assada_ambiente") end
function ps2.luzes_assadas_limpar() end
function ps2.ambiente(s, ...) inteiro(s, 1, "ambiente"); return 1 end
function ps2.ambiente_ponto(s, x, y, z) inteiro(s, 1, "ambiente_ponto"); numero(x, 2, "ambiente_ponto"); numero(y, 3, "ambiente_ponto"); numero(z, 4, "ambiente_ponto"); return 1 end
function ps2.ambiente_apagar(n) end
function ps2.ambientes_limpar() end
function ps2.entidade_ator(n, a) inteiro(n, 1, "entidade_ator"); texto(a, 2, "entidade_ator"); return true end
function ps2.entidade_mover(n, x, y, z, giro) inteiro(n, 1, "entidade_mover"); numero(x, 2, "entidade_mover"); numero(y, 3, "entidade_mover"); numero(z, 4, "entidade_mover"); if giro ~= nil then numero(giro, 5, "entidade_mover") end end
-- FR3 (20/11/2026): as funções do script.c que os blocos novos do editor de nós chamam (os mesmos argumentos)
function ps2.retangulo(n, x, y, l, a, r, g, b, alfa)
  for i, v in ipairs({ n, x, y, l, a, r, g, b }) do inteiro(v, i, "retangulo") end
  if alfa ~= nil then inteiro(alfa, 9, "retangulo") end
  return true
end
function ps2.barra(n, x, y, l, a, valor, r, g, b)
  for i, v in ipairs({ n, x, y, l, a }) do inteiro(v, i, "barra") end
  numero(valor, 6, "barra"); inteiro(r, 7, "barra"); inteiro(g, 8, "barra"); inteiro(b, 9, "barra")
  return true
end
function ps2.imagem2d(n, atlas, q, x, y, escala)
  inteiro(n, 1, "imagem2d"); texto(atlas, 2, "imagem2d"); inteiro(q, 3, "imagem2d"); inteiro(x, 4, "imagem2d"); inteiro(y, 5, "imagem2d")
  if escala ~= nil then numero(escala, 6, "imagem2d") end
  return false -- o validador não tem os atlas
end
function ps2.camada2d_apagar(n) inteiro(n, 1, "camada2d_apagar") end
function ps2.camada2d_limpar() end
function ps2.filme(nome, x, z, g)
  texto(nome, 1, "filme")
  if x ~= nil then numero(x, 2, "filme") end
  if z ~= nil then numero(z, 3, "filme") end
  if g ~= nil then numero(g, 4, "filme") end
  return false -- o validador não tem os filmes
end
function ps2.filme_tocando() return false end
function ps2.filme_parar() end
function ps2.clipe(nome, laco, mascara)
  texto(nome, 1, "clipe")
  if mascara ~= nil and mascara ~= "todo" and mascara ~= "tronco" and mascara ~= "pernas" then
    error("bad argument #3 to 'clipe' (\"tronco\", \"pernas\" ou \"todo\")", 2)
  end
  return false
end
function ps2.clipe_parar() end
function ps2.clipe_tocando() return false end
function ps2.sprite_quadro(n, q) inteiro(n, 1, "sprite_quadro"); inteiro(q, 2, "sprite_quadro"); return false end
function ps2.sprite_animar(n, ini, quantos, fps) inteiro(n, 1, "sprite_animar"); inteiro(ini, 2, "sprite_animar"); inteiro(quantos, 3, "sprite_animar"); inteiro(fps, 4, "sprite_animar"); return false end
function ps2.sprite_mover(n, x, y, z) inteiro(n, 1, "sprite_mover"); numero(x, 2, "sprite_mover"); numero(y, 3, "sprite_mover"); numero(z, 4, "sprite_mover"); return false end
function ps2.sprite_modo(n, m)
  inteiro(n, 1, "sprite_modo")
  if m ~= "cilindrico" and m ~= "esferico" then error("bad argument #2 to 'sprite_modo' (use \"cilindrico\" ou \"esferico\")", 2) end
  return false
end
function ps2.sprite_frente(n, g) inteiro(n, 1, "sprite_frente"); numero(g, 2, "sprite_frente"); return false end
function ps2.sprite_apagar(n) inteiro(n, 1, "sprite_apagar") end
function ps2.girar_camera(g) numero(g, 1, "girar_camera") end
function ps2.entidades_longe(m) if m ~= nil then numero(m, 1, "entidades_longe") end return 48.0 end
function ps2.atores() return {} end
function ps2.velocidade(v) if v ~= nil then numero(v, 1, "velocidade") end return 3.0 end
function ps2.degrau(d) if d ~= nil then numero(d, 1, "degrau") end return 0.0 end
function ps2.porta_trancada() return false end
function ps2.cinematica_tocando() return false end
function ps2.inventario_adicionar(i, q) inteiro(i, 1, "inventario_adicionar"); return true end
function ps2.inventario_remover(i, q) inteiro(i, 1, "inventario_remover"); return true end
function ps2.inventario_qtd(i) inteiro(i, 1, "inventario_qtd"); return 0 end
function ps2.inventario_limpar() end
function ps2.inventario_salvar() return true end
function ps2.inventario_carregar() return false end
function ps2.dialogo(n, t) texto(n, 1, "dialogo"); texto(t, 2, "dialogo"); return 1 end
function ps2.dialogo_aberto() return false end
function ps2.legenda(t) texto(t, 1, "legenda") end
-- a música de combate (item 50g) e o jogo online (item 50): fora da partida, ps2.online() é nil
function ps2.musica_combate(n) if n ~= nil then texto(n, 1, "musica_combate") end return true end
function ps2.musica_camadas(a) return a ~= nil end
function ps2.monitor() end
function ps2.em_combate() return false end
function ps2.online() return nil end
function ps2.online_evento(t, a, b, c, d)
  t = inteiro(t, 1, "online_evento")
  if t < 0 or t > 255 then error("bad argument #1 to 'online_evento' (tipo de 0 a 255)", 2) end
  for i, v in ipairs({ a, b, c, d }) do inteiro(v, i + 1, "online_evento") end
  return false
end
function ps2.online_ator(n) if n ~= nil then texto(n, 1, "online_ator") end return true end
function ps2.online_lobby() end
function ps2.online_sair() end
-- DS11 k (20/11/2026): o resto do online e o morph como no script.c (antes faltavam aqui; o online_item_modo é o que o
-- próprio Studio põe no jogo.lua pela aba Rede, e a conferência recusava)
function ps2.online_falas(p) if p ~= false and p ~= nil then texto(p, 1, "online_falas") end end
function ps2.online_item(n, q) if n ~= nil then inteiro(n, 1, "online_item"); if q ~= nil then inteiro(q, 2, "online_item") end end end
function ps2.online_item_modelo(n, m, osso, esc)
  inteiro(n, 1, "online_item_modelo")
  if m ~= nil then texto(m, 2, "online_item_modelo") end
  if osso ~= nil then texto(osso, 3, "online_item_modelo") end
  if esc ~= nil then numero(esc, 4, "online_item_modelo") end
  return true
end
local MODOS_ITEM = { texto = true, ["3d"] = true, os_dois = true }
function ps2.online_item_modo(m) if not MODOS_ITEM[texto(m, 1, "online_item_modo")] then error("bad argument #1 to 'online_item_modo' (texto, 3d ou os_dois)", 2) end end
function ps2.online_itens(t) if type(t) ~= "table" then error("bad argument #1 to 'online_itens' (table expected)", 2) end return 0 end
function ps2.morph(alvo, peso) texto(alvo, 1, "morph"); numero(peso, 2, "morph"); return true end
function ps2.morph_pesos(t) if type(t) ~= "table" then error("bad argument #1 to 'morph_pesos' (table expected)", 2) end return 0 end
function ps2.morphs() return {} end
function ps2.musica_lobby(n) if n ~= nil then texto(n, 1, "musica_lobby") end return true end
function ps2.opcoes() return { musica = 80, efeitos = 80, vibracao = true, tela = "tv" } end
function ps2.tela_larga(v) if type(v) ~= "boolean" and v ~= nil then error("bad argument #1 to 'tela_larga' (boolean expected)", 2) end end
function ps2.particulas(x, y, z, n, r, g, b, vel, vida, tam)
  numero(x, 1, "particulas"); numero(y, 2, "particulas"); numero(z, 3, "particulas"); n = inteiro(n, 4, "particulas")
  numero(r, 5, "particulas"); numero(g, 6, "particulas"); numero(b, 7, "particulas")
  if vel ~= nil then numero(vel, 8, "particulas") end
  if vida ~= nil then numero(vida, 9, "particulas") end
  if tam ~= nil then numero(tam, 10, "particulas") end
  if n < 0 then n = 0 end
  return n > 512 and 512 or n
end

-- o ambiente do script: o mesmo que o jogo abre
local env = {}
for _, k in ipairs({ "assert", "error", "getmetatable", "ipairs", "next", "pairs", "pcall", "print", "rawequal", "rawget", "rawlen",
                     "rawset", "select", "setmetatable", "tonumber", "tostring", "type", "xpcall", "_VERSION", "collectgarbage", "load", "require" }) do
  env[k] = _G[k]
end
env.require = nil -- o jogo não tem o package
env.table, env.string, env.math, env.utf8, env.coroutine = table, string, math, utf8, coroutine
env.ps2 = ps2
env._G = env
env.print = function() end -- o print do jogo vai para o console do PS2: aqui some

local function com_teto(fn, ...)
  local conta = 0
  debug.sethook(function()
    conta = conta + 1000
    if conta > INSTRUCOES then error("pesado demais: passou de " .. INSTRUCOES .. " instruções numa chamada (o quadro do PS2 tem 1/60 s)", 2) end
  end, "", 1000)
  local ok, err = pcall(fn, ...)
  debug.sethook()
  return ok, err
end

local pedaco, erro = load(fonte, "=scripts/jogo.lua", "t", env)
if not pedaco then
  print("ERRO sintaxe: " .. erro)
  os.exit(1)
end
local ok, err = com_teto(pedaco)
if not ok then print("ERRO ao carregar: " .. tostring(err)); os.exit(1) end
if env.quadro ~= nil and type(env.quadro) ~= "function" then print("ERRO quadro não é uma função"); os.exit(1) end
if env.iniciar ~= nil and type(env.iniciar) ~= "function" then print("ERRO iniciar não é uma função"); os.exit(1) end
if env.iniciar == nil and env.quadro == nil then print("ERRO o script não define iniciar() nem quadro(n)"); os.exit(1) end
if env.iniciar then
  ok, err = com_teto(env.iniciar)
  if not ok then print("ERRO em iniciar(): " .. tostring(err)); os.exit(1) end
end
for n = 1, quadros do
  quadro_atual = n
  -- os botões: cada um apertado por 10 quadros, um depois do outro (e às vezes dois juntos)
  for k in pairs(apertados) do apertados[k] = nil end
  local b = BOTOES[(n // 10) % #BOTOES + 1]
  apertados[b] = true
  if n % 7 == 0 then apertados["x"] = true end
  -- o jogador: anda em círculo e pula de vez em quando
  jog.x, jog.z = 3 * math.sin(n / 40), -4 + 3 * math.cos(n / 40)
  jog.chao = (n % 50) > 10
  jog.y = jog.chao and 0.0 or 0.5
  if env.quadro then
    ok, err = com_teto(env.quadro, n)
    if not ok then print(string.format("ERRO em quadro(%d): %s", n, tostring(err))); os.exit(1) end
  end
  local kb = collectgarbage("count")
  if kb > MEMORIA_KB then
    collectgarbage()
    kb = collectgarbage("count")
    if kb > MEMORIA_KB then print(string.format("ERRO memória: %.0f KB (o jogo dá 1 MB ao Lua)", kb)); os.exit(1) end
  end
end
collectgarbage()
print(string.format("VALIDO quadros=%d kb=%.0f logs=%d textos=%d", quadros, collectgarbage("count"), logs, textos))
