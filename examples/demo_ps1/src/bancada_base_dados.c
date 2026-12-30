/* GERADO por tools/bancada/gerar_base.py a partir de dados/bancada/componentes.json: não edite à mão. */
#include "bancada_laudo.h"

const BancadaFamilia g_BancadaFamilias[] = {
    { "ps1_fat_pu18_pu22", "PlayStation (modelo grande) PU-18, PU-22 e PU-23", 1, 0, "Manual SCPH-5500 pPDF 3 (PU-18); manual SCPH-7500 pPDF 1 e 4 (PU-22); manual SCPH-9000 3ª ed. pPDF 1, 2, 4 e 19 (PU-23). PU-7, PU-8 e PU-20 não estão nos manuais do projeto" },
    { "psone_pm41", "PSone PM-41", 1, 0, "Manual SCPH-100 5ª ed. pPDF 2, 4 e 28 (PM-41 -11 a -71)" },
    { "ps2_fat_v1_v8", "PS2 FAT antes do SCPH-50000 (GH-001 a GH-022)", 2, 1, "PS2Ident ident.c (chassis A a G por placa); GH-010/012: manual SCPH-30000 6ª ed.; GH-013: manual SCPH-30000/35000 3ª ed." },
    { "ps2_fat_v9_v10", "PS2 FAT SCPH-50000 (GH-023, GH-026, GH-029)", 2, 0, "manual SCPH-50000 2ª ed. H-chassis (GH-023) e I-chassis (GH-026); GH-029 só pelo PS2Ident ident.c" },
    { "ps2_slim_7000x", "PS2 Slim SCPH-70000 a 77000 (GH-032 a GH-052)", 2, 1, "manual SCPH-70000 1ª ed. (GH-035); o resto pelo PS2Ident ident.c (chassis K, L e M)" },
    { "ps2_slim_9000x", "PS2 Slim SCPH-79000 e 90000 (GH-061 a GH-072)", 2, 1, "PS2Ident ident.c (chassis N, P e R); sem manual de serviço no material; o SCPH-90006 pela etiqueta do console de teste do usuário (13/11/2026)" },
};
const int g_BancadaFamiliasN = 6;

const BancadaSintoma g_BancadaSintomas[] = {
    { "controle_sem_resposta", "Controle sem resposta", "A porta não acha o controle ou ele para de responder.", "Estado da porta no driver de controle (sem controle ou desconectado durante o teste).", "Troca por um controle bom: se a mesma porta falhar com os dois, o defeito é do console." },
    { "vibracao_nao_funciona", "Vibração não funciona", "Os motores do controle não giram.", "Nada: o software não sente o motor. Só pela pergunta guiada.", "Responde se vibrou; repete com um segundo controle bom. Só com os dois falhando a linha de 8 V da placa entra no laudo." },
    { "leitor_sem_energia", "Leitor sem energia", "O leitor não reage (não gira, não acende o laser, gaveta ou tampa sem resposta).", "Disco presente segundo o técnico e o leitor não sai de 'sem disco' / tipo ilegal; tempo até ficar pronto esgotado.", "Olha se o disco gira e se o laser acende ao fechar a tampa/gaveta." },
    { "leitor_sem_foco", "Leitor sem foco", "O disco gira mas o leitor desiste de identificar.", "Com disco presente, o tipo de disco fica em 'detectando' ou 'ilegal' repetidamente até o prazo.", "Ouve o leitor procurar o foco (sobe e desce a lente) e desistir." },
    { "carrinho_lento_ou_travado", "Carrinho do leitor lento ou travado", "A busca longa (seek) demora demais ou falha.", "Tempo da busca longa ida e volta acima do esperado ou com erro.", "Olha o trilho do carrinho (sujeira, graxa seca, engrenagem)." },
    { "leitura_com_muitas_retentativas", "Leitura com muitas retentativas", "Os setores saem, mas devagar ou com erro de leitura.", "Erros do leitor (sceCdGetError / CdlGetlocP) e tempo por setor alto numa zona.", "Limpa a lente e repete o teste (limpar e repetir já é o diagnóstico)." },
    { "leitor_instavel", "Leitura instável", "Os mesmos setores, lidos duas vezes, dão dados diferentes.", "Dupla leitura com CRC32 de blocos de 64 setores nas zonas interna, média e externa: CRC diferente entre as passadas.", "Repete com outro disco em bom estado; se continuar, o defeito é do leitor." },
    { "dev9_hdd_ausente", "Baia de expansão / HD sem resposta", "O DEV9 (rede/HD) não responde.", "Retorno do carregamento do ps2dev9.irx e do HD (nunca leitura do registrador do IOP pelo EE).", "Confere se há adaptador/HD instalado e se o HD gira." },
    { "ventoinha_parada", "Ventoinha parada", "A temperatura sobe sem estabilizar.", "Curva de temperatura do Mechacon por minuto (quando o modelo informa).", "Responde se a ventoinha está girando." },
    { "usb_sem_energia", "USB sem energia", "Nenhum aparelho USB é visto.", "Pilha USB sem dispositivo em nenhuma porta.", "Responde se há pendrive ligado e se o LED dele acende." },
    { "tampa_sensor_falha", "Sensor da tampa/gaveta com falha", "O console acha que a tampa está aberta (ou fechada) ao contrário do real.", "Estado 'tampa aberta' do leitor comparado com a resposta do técnico.", "Responde se a tampa está fechada." },
    { "video_escuro_ou_sem_cor", "Vídeo escuro ou sem cor", "Imagem escura, sem cor ou com listras.", "Nada: o software não vê o sinal na TV. Só pela tela guiada.", "Responde o que vê nas barras, na grade e nas cores." },
    { "nao_liga", "Não liga", "Console não liga ou desliga sozinho.", "Nada: se o console não liga a bancada nem roda. Entra pela ficha do técnico.", "Informa o comportamento do LED e da fonte." },
    { "erro_de_calculo_cpu_gte_vu", "Erro de cálculo (CPU/GTE/VU/FPU)", "Resultado de conta diferente da referência ou instável entre duas execuções.", "Núcleos de cálculo com semente fixa comparados com a referência gravada (ou duas execuções).", "Repete após esfriar; erros que mudam com a temperatura apontam a alimentação." },
    { "ram_com_erro", "RAM com erro", "Endereços da RAM principal ou da scratchpad que não guardam o padrão.", "March C- nas áreas livres.", "Repete o teste; o mesmo endereço falhando sempre aponta o chip." },
    { "vram_com_erro", "VRAM com erro", "Áreas da memória de vídeo que não guardam o padrão.", "Padrões enviados e lidos de volta fora do quadro exibido.", "Olha a tela: listras ou blocos fixos." },
    { "spu_ram_com_erro", "RAM de som com erro", "Áreas da RAM da SPU que não guardam o padrão.", "Escrita e leitura por DMA da SPU RAM.", "Ouve chiado ou som cortado nos jogos." },
    { "relogio_parado", "Relógio parado ou com data impossível", "O relógio do Mechacon não anda, não responde ou devolve uma data que não existe.", "A Identificação lê o relógio (sceCdReadClock, só leitura), confere a data e espera o segundo virar por até 2,5 s.", "Acerta a hora no menu da BIOS e confere se ela anda com o console ligado." },
    { "relogio_nao_guarda_hora", "Não guarda a data e a hora", "Com o console desligado, o relógio perde a hora (a BIOS pede para acertar de novo).", "Cada sessão grava a hora crua do relógio no INDICE.CSV; na sessão seguinte, o relógio antes dela prova que voltou no tempo com o console desligado.", "Acerta a hora, deixa o console fora da tomada por alguns minutos e liga sem acertar: a hora se perdeu?" },
};
const int g_BancadaSintomasN = 19;

const BancadaPeso g_BancadaPesos[] = {
    { 2, 3 }, /* ps1_ps601 */
    { 4, 2 }, /* ps1_ps601 */
    { 1, 3 }, /* ps1_ps602 */
    { 12, 1 }, /* ps1_ps603 */
    { 2, 1 }, /* ps1_ps603 */
    { 12, 3 }, /* ps1_ps604 */
    { 13, 1 }, /* ps1_ps604 */
    { 14, 1 }, /* ps1_ps604 */
    { 0, 3 }, /* ps1_ps605 */
    { 3, 2 }, /* pu18_ic704 */
    { 4, 2 }, /* pu18_ic704 */
    { 3, 2 }, /* pu22_ic722 */
    { 4, 2 }, /* pu22_ic722 */
    { 5, 3 }, /* ps1_ksm440 */
    { 6, 3 }, /* ps1_ksm440 */
    { 3, 2 }, /* ps1_ksm440 */
    { 3, 1 }, /* ps1_bobina_colada */
    { 12, 3 }, /* psone_ps600 */
    { 12, 2 }, /* psone_j001 */
    { 1, 2 }, /* psone_ps601 */
    { 2, 1 }, /* psone_ps603 */
    { 12, 1 }, /* psone_ps004_ps606 */
    { 3, 2 }, /* psone_ic722 */
    { 4, 2 }, /* psone_ic722 */
    { 12, 2 }, /* psone_s001 */
    { 11, 3 }, /* psone_c550 */
    { 5, 3 }, /* psone_ksm440bam */
    { 6, 3 }, /* psone_ksm440bam */
    { 3, 2 }, /* psone_ksm440bam */
    { 3, 1 }, /* psone_bobina_colada */
    { 11, 2 }, /* ps1_ic601 */
    { 3, 1 }, /* ps1_ic601 */
    { 12, 1 }, /* ps1_ic601 */
    { 3, 2 }, /* ps1_q609_reg35 */
    { 6, 1 }, /* ps1_q609_reg35 */
    { 12, 2 }, /* ps1_cn602 */
    { 12, 3 }, /* ps1_fusivel_bloco_forca */
    { 12, 2 }, /* ps1_sw101_power */
    { 10, 3 }, /* pu18_s301 */
    { 4, 2 }, /* ps1_cn701 */
    { 6, 1 }, /* ps1_cn701 */
    { 3, 2 }, /* ps1_cn702 */
    { 6, 2 }, /* ps1_cn702 */
    { 5, 1 }, /* ps1_cn702 */
    { 12, 1 }, /* psone_ps602 */
    { 11, 2 }, /* psone_ic601 */
    { 3, 1 }, /* psone_ic601 */
    { 12, 1 }, /* psone_ic601 */
    { 3, 2 }, /* psone_ic602 */
    { 6, 1 }, /* psone_ic602 */
    { 16, 1 }, /* psone_ic602 */
    { 12, 3 }, /* psone_ic607_ic606 */
    { 0, 1 }, /* psone_ic607_ic606 */
    { 13, 1 }, /* psone_ic607_ic606 */
    { 14, 1 }, /* psone_ic607_ic606 */
    { 12, 3 }, /* psone_q602 */
    { 11, 2 }, /* psone_ic205_ic608 */
    { 15, 1 }, /* psone_ic205_ic608 */
    { 12, 1 }, /* psone_ic205_ic608 */
    { 10, 3 }, /* psone_s301 */
    { 4, 2 }, /* psone_cn701 */
    { 6, 1 }, /* psone_cn701 */
    { 3, 2 }, /* psone_cn702 */
    { 6, 2 }, /* psone_cn702 */
    { 5, 1 }, /* psone_cn702 */
    { 0, 3 }, /* psone_cn101_cn102 */
    { 1, 1 }, /* psone_cn101_cn102 */
};

const BancadaComponente g_BancadaComponentes[] = {
    /* ps1_ps601 */
    { "PS601", "link_protetor", "CCP2E20", "MOT +8V", "Da entrada de +8 V para o MOT +8V (motores do leitor), por L601.", "Meça a continuidade do PS601 com o console desligado.\nSe abrir, meça o MOT +8V contra o terra antes de trocar (driver ou motor em curto queima o novo).", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "A tabela colada ligava o PS601 à vibração; nos esquemas a vibração parece vir do EXT +8V (PS602).", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 2, 0 },
    /* ps1_ps602 */
    { "PS602", "link_protetor", "CCP2E20", "EXT +8V", "EXT +8V; o +8 V do conector frontal (motores do controle) parece sair dele (PU-22 pPDF 21, leitura provável).", "Meça a continuidade do PS602.\nMeça os 8 V no pino de alimentação dos motores da porta de controle com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 1, 2 },
    /* ps1_ps603 */
    { "PS603", "link_protetor", "CCP2E20", "entrada do regulador de 5 V", "Entrada do IC601 TA78M05F (regulador de 5 V). Não alimenta o driver óptico.", "Meça a continuidade do PS603.\nMeça os 5 V na saída do IC601 com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 2, 3 },
    /* ps1_ps604 */
    { "PS604", "link_protetor", "CCP2E50 (PU-18)", "DIG +3.3V", "Da entrada de +3,3 V para o DIG +3.3V (a alimentação principal da lógica).", "Meça a continuidade do PS604 com o console desligado.\nSe abrir, meça o DIG +3.3V contra o terra antes de trocar.\nMeça os 3,3 V com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12 (2 A no esquema, 2,3 A na LP, código 1-576-384-21); Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "O próprio manual do PU-23 diverge: 2 A no esquema e 2,3 A na lista de peças.", "PU-18,PU-22,PU-23", 0x1u, -1, 2000, -1, -1, 0, 2, 3, 5 },
    /* ps1_ps605 */
    { "PS605", "link_protetor", "CCP2F10 (PU-18)", "CTR 3.3V", "CTR 3.3V: a alimentação das portas de controle e do cartão.", "Meça a continuidade do PS605.\nMeça os 3,3 V na porta de controle com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "A tabela colada trocava as funções do PS604 e do PS605.", "PU-18,PU-22,PU-23", 0x1u, -1, 600, -1, -1, 0, 2, 1, 8 },
    /* pu18_ic704 */
    { "IC704", "ci_driver", "BA6392FP-E2", "", "Driver do leitor (foco, tracking, carrinho, spindle).", "Meça a alimentação do IC704 (MOT +8V) com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-5500 (PU-18) pPDF 68, 69 e 87, página escaneada", "No PU-18 o IC702 é outro chip (NJM2904M).", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 2, 9 },
    /* pu22_ic722 */
    { "IC722", "ci_driver", "BA5977FP-E2", "", "Driver do leitor, alimentado pelo MOT +8V.", "Meça o MOT +8V no IC722 com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-9000 3ª ed. (PU-23) pPDF 21; manual SCPH-7500 (PU-22) pPDF 19, página escaneada", "", "PU-22,PU-23", 0x1u, -1, -1, -1, -1, 0, 2, 2, 11 },
    /* ps1_ksm440 */
    { "Unidade óptica KSM-440ADM (PU-18) / KSM-440AEM (PU-22, PU-23)", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\nMeça o sinal de RF no ponto de teste do manual: 0,95 a 1,35 Vp-p (SCPH-5500) ou 0,90 a 1,35 Vp-p (SCPH-7500/9000).", "Manual SCPH-5500 pPDF 4 e 65 (página escaneada); manual SCPH-9000 3ª ed. pPDF 3", "'KSM-440ACM' e 'BIAS 1,72 V' (da tabela colada) não aparecem nos manuais.", "PU-18,PU-22,PU-23", 0x1u, -1, -1, -1, -1, 0, 2, 3, 13 },
    /* ps1_bobina_colada */
    { "Bobinas da KSM-440 (faixa colada)", "unidade_optica", "", "", "", "Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina", "", "", 0x1u, -1, -1, 4400, 5000, 2, 2, 1, 16 },
    /* psone_ps600 */
    { "PS600", "link_protetor", "CCP2E63 (-21 a -61); micro-fusível 2 A (-71)", "entrada DC 7,5 V", "Perto do DC IN 7.5V nas vistas da placa (pPDF 9 a 12); a ligação não foi conferida no esquema.", "Meça a continuidade do PS600 com o console desligado.\nMeça os 7,5 V no jack J001 com a fonte ligada.\nSe o PS600 abrir, meça a entrada contra o terra antes de trocar.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31; vistas da placa pPDF 9 a 12", "Na placa -71 o PS600 é um micro-fusível de 2 A (1-576-415-11). Não existe PS001 no PSone.", "PM-41", 0x2u, -1, 2500, -1, -1, 0, 2, 1, 17 },
    /* psone_j001 */
    { "J001 (jack de entrada 7,5 V)", "conector", "", "", "", "Meça os 7,5 V no J001 com a fonte ligada e o console desligado.\nMeça a continuidade do pino central até a placa (solda trincada é comum).", "Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 30", "A tabela colada chamava o jack de CN601.", "PM-41", 0x2u, 7500, -1, -1, -1, 0, 2, 1, 18 },
    /* psone_ps601 */
    { "PS601", "link_protetor", "CCP2E20 (micro-fusível na -71)", "provável CTR7.5V", "A malha CTR7.5V existe (pPDF 6), mas a ligação do PS601 a ela não foi conferida.", "Meça a continuidade do PS601.\nMeça a tensão dos motores na porta de controle com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 19 },
    /* psone_ps603 */
    { "PS603", "link_protetor", "CCP2E20", "", "Função não conferida (esquema vetorial sem texto); não existe na placa -71.", "Meça a continuidade do PS603 (placas -11 a -61).\nSiga a trilha até o componente que ele alimenta antes de concluir.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 20 },
    /* psone_ps004_ps606 */
    { "PS004 / PS606", "link_protetor", "CCP2E20 (micro-fusível na -71)", "", "Função não conferida (esquema vetorial sem texto).", "Meça a continuidade do PS004 e do PS606.\nSiga a trilha até o componente que cada um alimenta antes de concluir.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 21 },
    /* psone_ic722 */
    { "IC722", "ci_driver", "BA5947FP-E2", "", "Driver do leitor do PSone.", "Meça a alimentação do IC722 com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 30", "A tabela colada dizia BA5977FP (esse é o do PU-22/PU-23).", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 2, 22 },
    /* psone_s001 */
    { "S001 (liga/desliga)", "chave", "", "", "", "Meça a continuidade da chave nas duas posições com o console desligado.\nTroque só se ela não fechar o contato.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 32", "A tabela colada chamava de SW001/PB6161 (não aparece no manual).", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 1, 24 },
    /* psone_c550 */
    { "C550 / C551", "capacitor", "220 µF 4 V (ELECT CHIP)", "", "Acoplamento do vídeo composto (segundo a tabela colada; não conferido no esquema).", "Meça a capacitância e a ESR fora da placa (ou compare com um capacitor bom).\nTroque só os que estiverem fora do valor.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 29", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 1, 25 },
    /* psone_ksm440bam */
    { "Unidade óptica KSM-440BAM", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\nMeça o RF no ponto de teste do manual.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 4", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 3, 26 },
    /* psone_bobina_colada */
    { "Bobinas da KSM-440BAM (faixa colada)", "unidade_optica", "", "", "", "Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina", "", "", 0x2u, -1, -1, 4500, 5000, 2, 2, 1, 29 },
    /* ps1_ic601 */
    { "IC601 (regulador de 5 V)", "regulador", "TA78M05F (TE16L)", "AUD +5V, VID +5V, DIG +5V e o Q609", "Entrada pelo PS603 (+8V do CN602); saída no AUD/VID/DIG +5V e no regulador do Q609. PU-22: entrada 7,6 V, saída 4,9 V.", "Meça o pino 1 (IN, 7,6 V no esquema do PU-22) e o pino 3 (OUT, 4,9 V) com o console ligado.\nSe a saída estiver baixa, meça as malhas de 5 V contra o terra com o console desligado antes de trocar.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas", "Código da lista do PU-18 (-11/-21); a lista do PU-22 não está no material.", "PU-18,PU-22", 0x1u, 5000, -1, -1, -1, 0, 0, 3, 30 },
    /* ps1_q609_reg35 */
    { "Q609 (regulador de 3,5 V do SER +3.5V)", "regulador", "2SB624-BV345; par Q610/Q611 (PU-18) ou Q612 FMW1 (PU-22)", "SER +3.5V", "Regulador discreto: entrada na saída do IC601, saída SER +3.5V. O destino na placa grande não foi conferido (no PSone o SER +3.5V vai ao CD DSP).", "Meça o SER +3.5V com o console ligado (PU-22: 3,5 V no coletor, 4,9 V no emissor do Q609).\nSe faltar com a entrada certa, meça o Q609 e o par de controle em teste de diodo, fora do circuito.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas", "", "PU-18,PU-22", 0x1u, 3500, -1, -1, -1, 0, 2, 2, 33 },
    /* ps1_cn602 */
    { "CN602 (conector de 5 pinos do bloco de força)", "conector", "", "+8V (pino 1), GND (2), +3.3V (3), GND (4), RESET (5)", "+8V vai a PS601/602/603; +3.3V a PS604/605. No bloco de força o cabo sai pelo CN101 (8V, GND, 3.5V, GND, MOUT).", "Meça o pino 1 (+8V) e o pino 3 (+3.3V) contra o GND com o console ligado.\nSe faltar, meça no CN101 do bloco de força e a continuidade do cabo.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3 e bloco de força 1-468-176-11 pPDF 2; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15, lista de peças pPDF 30, bloco de força pPDF 18; páginas escaneadas", "", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 35 },
    /* ps1_fusivel_bloco_forca */
    { "F001 / F101 (fusível do bloco de força)", "fusivel", "2 A 250 V (1-468-176-11: SCPH-5500/7500); 2 A 125 V (1-468-218-21 e -31: SCPH-5501); 1,6 A 250 V (1-468-219-13: SCPH-5502; 1-468-243-11)", "entrada de rede (CA)", "Em série com a entrada de rede, antes do filtro e da ponte.", "Meça a continuidade com o cabo fora da tomada e os capacitores descarregados.\nSe abrir, meça o FET de chaveamento e a ponte antes de trocar; use o valor do seu bloco.", "Manual SCPH-5500 (PU-18): esquemas do bloco de força pPDF 18 (1-468-176-11), 20 (1-468-218-21), 22 (1-468-218-31), 24 (1-468-219-13) e 26 (1-468-243-11), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2", "Lado da rede: tensão perigosa. Blocos 1-468-218-11 e de PU-23 não conferidos.", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 36 },
    /* ps1_sw101_power */
    { "SW101 / SW201 (chave POWER no bloco de força)", "chave", "", "", "Chave dupla que corta os 8 V e os 3,5 V antes do CN101 (SW101 em 1-468-176-11, SW201 em 1-468-218-21).", "Meça a continuidade dos dois contatos nas duas posições com o cabo fora da tomada.", "Manual SCPH-5500 (PU-18): bloco de força pPDF 18 (1-468-176-11) e pPDF 20 (1-468-218-21), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2", "", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 37 },
    /* pu18_s301 */
    { "S301 (provável chave da tampa)", "chave", "PUSH SWITCH (1KEY)", "", "A lista do PU-18 só diz PUSH SWITCH (1KEY); no PSone o S301 é o CD DOOR OPEN/CLOSE DET.", "Meça a continuidade da chave apertada e solta com o console desligado.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 33, página escaneada", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 1, 38 },
    /* ps1_cn701 */
    { "CN701 (conector de 4 pinos dos motores do leitor)", "conector", "PIN, CONNECTOR (1.5mm) (SMD) 4P", "motores do spindle e do carrinho", "Pinos conferidos só no PSone (mesma peça): SL-, SL+, SP+, SP-.", "Meça a resistência de cada motor pelo conector com o console desligado e compare com um leitor bom.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 2, 39 },
    /* ps1_cn702 */
    { "CN702 (conector flat de 16 pinos da unidade óptica)", "conector", "CONNECTOR, FFC/FPC (LIF(NON-ZIF)) 16P", "laser, fotodiodos, foco e tracking", "Pinos conferidos só no PSone (mesma peça): 13/16 foco, 14/15 tracking.", "Meça a continuidade das bobinas e de cada via do flat com o console desligado.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 3, 41 },
    /* psone_ps602 */
    { "PS602 (só na PM-41 -11)", "link_protetor", "CCP2E20", "", "Um dos links depois do S001 na -11; a carga não foi conferida.", "Meça a continuidade do PS602 com o console desligado (só na placa -11).", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquema da -11 pPDF 23", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 44 },
    /* psone_ic601 */
    { "IC601 (regulador de 5 V)", "regulador", "MC78M05CDTRK", "AUD +5V, VID +5V, DIG +5V e a entrada do IC602", "Entrada pelo PS603 (-11 a -61; 7,4 V no esquema); saída de 5 V no áudio, vídeo e IC602.", "Meça o pino 1 (VIN, 7,4 V no esquema) e o pino 3 (VOUT, 5 V) com o console ligado.\nSe a entrada faltar, meça o PS603; se a saída estiver baixa, meça as malhas de 5 V contra o terra desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas de alimentação pPDF 23 (-11), 24 (-21 a -61) e 25 (-71)", "", "PM-41", 0x2u, 5000, -1, -1, -1, 0, 0, 3, 45 },
    /* psone_ic602 */
    { "IC602 (regulador de 3,5 V do SER +3.5V)", "regulador", "LP2985IM5X-3.5 (placas -11 a -61)", "SER +3.5V e AUD +3.5V", "Entrada de 5 V do IC601; saída 3,5 V (pino 5) no SER +3.5V, que vai ao IC732 (CD DSP, servo e SPU). Não montado na -71.", "Meça a entrada (pinos 1 e 3, 5 V) e a saída (pino 5, 3,5 V) com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 23 (-11), 24 (-21 a -61) e 26 (servo, entrada do SER +3.5V)", "", "PM-41", 0x2u, 3500, -1, -1, -1, 0, 0, 3, 48 },
    /* psone_ic607_ic606 */
    { "IC607 / IC606 (controle do regulador de 3,3 V)", "regulador", "TL594CPWR (IC607, placas -31 a -71); TL594CD-R2 (IC606, placa -21)", "DIG +3.3V e CTR 3.3V", "Controla o Q602 a partir do PS606; saída DIG +3.3V e CTR 3.3V. Na -11 o papel é do IC603/IC604 (BA00AST-V5, BA00ASFP-E2).", "Meça o DIG +3.3V e o CTR 3.3V com o console ligado.\nMeça o VCC do IC607 (pino 12) e o PS606 antes de suspeitar do CI.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 24 (-21 a -61) e 25 (-71); bloco pPDF 6", "IC606 (-21): 8-759-346-78.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 4, 51 },
    /* psone_q602 */
    { "Q602 (transistor do regulador de 3,3 V)", "regulador", "2SB1424-T100-QR (placas -21 a -71)", "DIG +3.3V e CTR 3.3V", "Transistor de passagem do regulador de 3,3 V: depois do PS606 e do L602, saída por L603.", "Meça o emissor (7,4 V no esquema) e o coletor (3,5 V) com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquemas pPDF 24 (-21 a -61) e 25 (-71)", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 1, 55 },
    /* psone_ic205_ic608 */
    { "IC205 / IC608 (regulador de 2,5 V)", "regulador", "MM1562FFBE (IC205 na -61; IC608 na -71)", "DIG 2.5V (+2.5V)", "Gera o DIG 2.5V da GPU com SG-RAM (CXD9500Q) nas placas -61 e -71.", "Meça o +2.5V na saída e a entrada do regulador com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; bloco pPDF 6 (-61) e pPDF 7 (-71); esquema da -71 pPDF 25", "", "PM-41", 0x2u, 2500, -1, -1, -1, 0, 0, 3, 56 },
    /* psone_s301 */
    { "S301 (chave da tampa do CD)", "chave", "SWITCH, PUSH (1 KEY) (CD DOOR OPEN/CLOSE DET)", "", "Ligada ao Mechacon IC304 como CD DOOR OPEN/CLOSE DET.", "Meça a continuidade da chave apertada e solta com o console desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 32; esquema do Mechacon pPDF 19", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 1, 59 },
    /* psone_cn701 */
    { "CN701 (conector de 4 pinos dos motores do leitor)", "conector", "PIN, CONNECTOR (1.5mm) (SMD) 4P", "1 SL-, 2 SL+, 3 SP+, 4 SP-", "Saídas do IC722 (por FB701 a FB704) aos motores do carrinho e do spindle.", "Meça a resistência do spindle (pinos 3-4) e do carrinho (1-2) com o console desligado e compare com um leitor bom.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26", "Servo da -71 não conferido.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 2, 60 },
    /* psone_cn702 */
    { "CN702 (conector flat de 16 pinos da unidade óptica)", "conector", "CONNECTOR, FFC/FPC 16P", "1 LD, 2 VCC, 12 LS, 13 FCS+, 14 TRK+, 15 TRK-, 16 FCS-", "Liga a unidade óptica ao IC723, ao Q701 e ao IC722.", "Meça a continuidade do foco (13-16), do tracking (14-15) e de cada via do flat com o console desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26", "Servo da -71 não conferido.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 3, 62 },
    /* psone_cn101_cn102 */
    { "CN101 / CN102 (portas frontais: controle e cartão)", "conector", "TERMINAL BOARD (FRONT), 17 pinos", "CTR 3.3V e CTR 7.5V (bloco pPDF 6)", "Portas de controle e cartão; recebem CTR 3.3V e CTR 7.5V (diagrama de blocos).", "Meça o CTR 3.3V na porta com o console ligado e a continuidade de cada pino com ele desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; diagrama de blocos pPDF 6 e 7", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 2, 65 },
};
const int g_BancadaComponentesN = 37;

const BancadaIdentPs2 g_BancadaIdentPs2[] = {
};
const int g_BancadaIdentPs2N = 0;

const char g_BancadaCatalogo[] = "";
