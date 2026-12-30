# BC25e: componentes novos do PS1/PSone tirados dos manuais

As 18 entradas (8 em `ps1_fat_pu18_pu22`, 10 em `psone_pm41`) entraram em `dados/bancada/componentes.json` em 14/11/2026,
depois de conferidas por amostra contra o texto do manual (a S301, o IC601 MC78M05CDTRK e o IC602 LP2985, pPDF 30 e 32 do
SCPH-100 5ª ed.). As correções sugeridas abaixo para as entradas antigas ainda NÃO foram aplicadas: cada uma pede o esquema
conferido antes.

## 1. O que é cada PDF (`<LOCAL_PS1_TOOLS_DIR>\`)

| Arquivo | O que é | Páginas | Uso |
|---|---|---|---|
| `Sony_PS_one_SCPH-100_series_service_manual_5th_edition.pdf` | Manual de serviço Sony SCPH-100/101/102/103, 5ª ed. (9-927-088-03, dez/2001), placa PM-41 (-11 a -71). PDF com texto. | 32 | **Principal do PSone.** pPDF 5 (ajustes e pontos de teste), 6–7 (blocos), 19 (Mechacon), 23–25 (alimentação -11, -21/-61, -71), 26 (servo), 30–32 (lista de peças) |
| `Sony_PSone_SCPH-100_5th_Edition.pdf` | O mesmo manual (outra cópia; o texto só muda a diagramação). | 32 | Mesmas páginas |
| `PS_one_SCPH-100_Series_Service_Manual_5th_Edition\` | Pasta do archive.org com o mesmo PDF (md5 igual ao primeiro) e metadados. | 32 | — |
| `playstation-ps1-service-manual-SCPH-5500_5501_5502_5503.pdf` | Manual de serviço Sony SCPH-5500/5501/5502/5503, placa PU-18 (-11 a -82) e blocos de força. Escaneado (sem texto). | 61 | pPDF 4–5 (ajustes do leitor), 15 (esquema 4/5, alimentação), 18/20/22/24/26 (esquemas dos blocos de força), 30–33 (lista de peças PU-18 -11/-21) |
| `JAG4mk4ronFebLKL.pdf` | Trecho do manual SCPH-7500 3ª ed. (PU-22): capa, bloco de força 1-468-176-11, esquema PU-22 (4/5), diagramas de blocos, partes do esquema. Escaneado. | 11 | pPDF 2 (bloco de força), 3 (alimentação da PU-22) |
| `uOAHJF1231123xKZedAF2F5.pdf` | Coletânea de esquemas de fontes: POWER BLOCK do SCPH-1002 (Sony) e redesenhos de terceiros ("Micro Electronic"). Escaneado. | 7 | Não usado: SCPH-1002 (PU-7/PU-8) não está nas famílias; os redesenhos não são manual |
| `Playstation_Service_manual.pdf` | "The ultimate PlayStation service manual" (SCPH-1002/5502/7002/7502/9002), guia de um técnico, não da Sony. | 7 | Não usado como fonte (confiança seria só "comunidade"; os números dele conflitam com os manuais) |
| `sony_playstation_scph-1002_scph-5502_scph-7002_scph-7502_scph-9002.pdf` | Cópia idêntica (md5 igual) do anterior. | 7 | — |
| `RFoZ1QSl6EnARbob.pdf` | Manual de instruções do usuário SCPH-1001/94000 (EUA), não de serviço. | 26 | Nada útil |
| `ps1_hardware_fisico.pdf` | Impressão da documentação nocash "psx-spx" (mapa de memória, registradores, pinagens), páginas de 30000 px de altura, só imagem. | 37 | Não usado: é comunidade e não traz componente da placa com valor |
| `retroregen_com.pdf` | Página do site Retro Regen sobre o programa de teste deles. | 1 | Nada de componente |
| `NMjNf4OZZK55eNCj.pdf` | PS2 Level-1 Service Manual v4.0 (set/2003), SCPH-30000 a 50000. | 27 | Fora do escopo (PS2) |
| `on1umBQLIYZWgbnL.pdf` | PS2 Level-1 Service Manual v5.0 (jan/2004), SCPH-30000 a 50000. | 28 | Fora do escopo (PS2) |

Observação: os manuais SCPH-7500 completo e SCPH-9000 3ª ed. (PU-23), citados na base atual, não estão nesta pasta (só o trecho de 11 páginas do SCPH-7500).

## 2. O que foi extraído (18 entradas)

### `ps1_fat_pu18_pu22` (8)
- `ps1_ic601` IC601 TA78M05F(TE16L), 8-759-284-63; entrada 7,6 V e saída 4,9 V no esquema da PU-22 (SCPH-7500 pPDF 3; SCPH-5500 pPDF 15 e 31).
- `ps1_q609_reg35` Q609 2SB624-BV345 (8-729-141-48) + Q610/Q611 (PU-18) ou Q612 FMW1 (PU-22), SER +3.5V.
- `ps1_cn602` CN602 5P (1-766-278-11): +8V, GND, +3.3V, GND, RESET.
- `ps1_fusivel_bloco_forca` F001/F101 do bloco de força, valor por código de bloco (2 A 250 V, 2 A 125 V, 1,6 A 250 V).
- `ps1_sw101_power` SW101/SW201 POWER do bloco de força.
- `pu18_s301` S301 PUSH SWITCH (1KEY) 1-570-953-21 (provável chave da tampa; função a confirmar).
- `ps1_cn701` CN701 4P (1-573-290-21), motores do spindle e do carrinho (pinagem só pelo PSone).
- `ps1_cn702` CN702 FFC 16P (1-779-071-21), flat da unidade óptica (pinagem só pelo PSone).

### `psone_pm41` (10)
- `psone_ps602` PS602 CCP2E20 0,8 A, só na -11 (pPDF 31).
- `psone_ic601` MC78M05CDTRK (8-759-391-69), 7,4 V na entrada, 5 V na saída.
- `psone_ic602` LP2985IM5X-3.5 (8-759-598-12): SER +3.5V, que vai ao IC732 (CD DSP + servo + SPU).
- `psone_ic607_ic606` TL594 (IC607 8-759-680-31; IC606 8-759-346-78): regulador chaveado do DIG +3.3V e CTR 3.3V.
- `psone_q602` 2SB1424-T100-QR (8-729-053-92), transistor desse regulador.
- `psone_ic205_ic608` MM1562FFBE (8-759-837-19), 2,5 V da GPU com SG-RAM (-61/-71).
- `psone_s301` S301 1-771-764-11, "CD DOOR OPEN/CLOSE DET" (pPDF 32 e 19).
- `psone_cn701` CN701 4P: 1 SL-, 2 SL+, 3 SP+, 4 SP- (pPDF 26).
- `psone_cn702` CN702 16P: 1 LD, 2 VCC, 12 LS, 13 FCS+, 14 TRK+, 15 TRK-, 16 FCS- (pPDF 26).
- `psone_cn101_cn102` TERMINAL BOARD (FRONT) 1-694-748-11, portas de controle e cartão.

## 3. Correções sugeridas para entradas que já existem (não aplicadas)

1. **`psone_ps601`**: os esquemas (pPDF 23, 24 e 25) mostram o PS601 alimentando o **MOT +8V** (por L601, o driver IC722 e os motores), não o CTR 7.5V nem a vibração. Sugestão: malha "MOT +8V", sintomas `leitor_sem_energia` 3 e `carrinho_lento_ou_travado` 2; tirar `vibracao_nao_funciona`.
2. **`psone_ps603`**: alimenta a **entrada do IC601** (regulador de 5 V) nas placas -11 a -61 (pPDF 23 e 24). Topologia conferida.
3. **`psone_ps004_ps606`**: são funções diferentes e valem duas entradas. **PS004 → EXT +8V** (vibração dos controles; na -11 passa pelo regulador Q600/Q601 "8V REG", pPDF 23). **PS606 → reguladores de 3,3 V** (Q602 + IC606/IC607; na -11, IC603/IC604) → DIG +3.3V e CTR 3.3V (pPDF 23–25). Sintomas sugeridos: PS004 `vibracao_nao_funciona` 3; PS606 `nao_liga` 3, `controle_sem_resposta` 1.
4. **`psone_ps600`**: fica entre o J001 e o S001 (pPDF 24 e 25). Na placa **-11 não existe** PS600 (o esquema pPDF 23 vai do J001 direto ao FB001, e a lista pPDF 31 só dá o PS600 para -21 a -71).
5. **`psone_ic722`**: o esquema (pPDF 26) mostra PREVCC (pino 28) e POWVCC (pinos 10 e 19) com 7,4 V vindos do MOT +8V; dá para pôr no procedimento "Meça 7,4 V nos pinos 28, 10 e 19".
6. **`psone_ksm440bam`**: o manual dá os números do teste (pPDF 5): RF 0,90 a 1,35 Vp-p entre CL704 (HOT) e CL710 (VC); PP 1,1 ± 0,6 Vp-p em CL776 (filtro de 10 kHz); tracking 1,25 ± 0,65 Vp-p em CL709; o VC (CL710) não é o terra.
7. **`ps1_ksm440`** (PU-18, pPDF 4–5 do SCPH-5500): RF 0,95 a 1,35 Vp-p entre CL704 (RFO) e CL710 (VC); focus gain 0 ± 2,5 dB a 1 kHz entre CL711 e CL708 (com gabarito e analisador de servo); push-pull 0,36 ± 0,025 Vp-p entre CL751 e CL710, ajustado no RV703 (1-223-588-11, 47 kΩ).
8. **`ps1_ps604`**: no PU-18 (-11/-21) o código é **1-533-282-21** (pPDF 31); a base só tem a marcação.
9. **`pu18_ic704`**: código **8-759-455-91** (PU-18 -11/-21, pPDF 31). Nessa mesma página o IC702 aparece como NJM2904M, o que confirma a nota que já existe na base.

## 4. O que ficou de fora e por quê

- **RAM principal, VRAM, RAM do SPU e cristais**: o esquema não tem uma categoria para eles (as categorias são fusivel, link_protetor, termistor, ci_driver, regulador, unidade_optica, chave, capacitor, conector, bateria). Os dados existem: PU-18 com IC106–IC109 KM48V514BJ-6-TEL, IC201 KM4132G271Q-12 (VRAM), IC310 HM514260ALJ8Z (RAM do SPU), X101 67,73 MHz (1-760-566-21), X201 53,69 MHz (1-760-567-21) (pPDF 30 e 33). PSone: IC106 TC51V18325BJ-60S, IC201 KM4132G271Q-12 ou K4G163222A-PC70, IC310 MB814260-70PJER, X201 14,318182 MHz (NTSC) ou 17,73447 MHz (PAL) (pPDF 30 e 32). Para entrarem, o esquema precisaria de uma categoria nova, como "memoria" ou "cristal" (essa decisão é do usuário).
- **Diodos zener de proteção das portas** (PU-18 D101–D114 RD3.9SB-T1, pPDF 30): não existe a categoria "diodo".
- **RF AMP** (IC703 CXA1791N no PU-18, IC723 CXA2575N no PSone) e o **LD DRIVE Q701** (2SB1132-P): não são driver de motor nem regulador. Pôr esses dois em "ci_driver" seria forçar a categoria.
- **RV703** (trimpot do push-pull): não existe a categoria "ajuste". Os números foram para a sugestão 7.
- **Q600/Q601** (regulador de 8 V do EXT, só na PSone -11): ficou só na sugestão 3, para não aumentar a base do PS1.
- **PU-23 (SCPH-9000)** e o **bloco 1-468-218-11**: os esquemas não estão na pasta ou não foram conferidos.
- **Pinagem dos CN101/CN102 do PSone (17 pinos)**: não foi conferida no esquema.
- O **jitter** do PU-18 (pPDF 4) foi cortado no escaneamento ("9.3 ... or less"): não entrou.

## 5. Validação

- Rodei o `validar()` do `tools/bancada/gerar_base.py` (importado só como módulo) sobre a base atual mais as 18 entradas, numa cópia no scratchpad (`componentes_mais_bc25e.json`). O resultado foi **"base + bc25e OK"**: 89 componentes, 148 pesos (o limite é 255), nenhum id repetido.
- Gerei o `bancada_base_dados.c` do PS1 no scratchpad e compilei com o `mipsel-none-elf-gcc`, com as mesmas opções do teste `test_base_do_ps1_cabe_em_24_kb`. A base atual dá 13.197 bytes; com as entradas novas, a **primeira versão dava 26.697 bytes e passava do limite de 24 KB**. Por isso encurtei os textos, e a versão entregue dá **21.869 bytes** (margem de cerca de 2,7 KB). A versão longa ficou em `bc25e_componentes_longo.json`, só para referência.
- Compilei e rodei o LAUDOTEST no PC (gcc do w64devkit) com a base nova do PS1. O resultado foi "LAUDOTEST OK 37 componentes, 19 sintomas, 6 familias".
- O que não rodei: o gate `verify.py` (as entradas não estão no repositório) e o `--conferir` (ele compara os arquivos gerados no repositório).
