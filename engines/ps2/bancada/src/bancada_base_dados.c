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
    { 12, 2 }, /* gh010_f001 */
    { 12, 2 }, /* gh010_f003 */
    { 7, 2 }, /* gh010_ps007 */
    { 3, 1 }, /* gh010_ps008 */
    { 2, 1 }, /* gh010_ps008 */
    { 1, 3 }, /* gh010_ps009 */
    { 1, 3 }, /* gh013_ps009 */
    { 7, 2 }, /* gh010_ps010 */
    { 8, 3 }, /* gh010_ps012 */
    { 2, 2 }, /* gh010_ps013 */
    { 2, 3 }, /* gh010_ps014 */
    { 3, 2 }, /* gh010_ps014 */
    { 4, 2 }, /* gh010_ps014 */
    { 12, 2 }, /* gh013_ps005 */
    { 9, 3 }, /* gh010_th002 */
    { 0, 2 }, /* gh010_th001 */
    { 3, 2 }, /* gh010_ic802 */
    { 4, 2 }, /* gh010_ic802 */
    { 2, 1 }, /* gh010_ic803 */
    { 5, 1 }, /* gh010_ic803 */
    { 5, 3 }, /* gh010_khs400b */
    { 6, 3 }, /* gh010_khs400b */
    { 3, 2 }, /* gh010_khs400b */
    { 4, 1 }, /* gh010_khs400b */
    { 3, 1 }, /* khs400_bobina_colada */
    { 8, 3 }, /* gh023_ps005 */
    { 1, 3 }, /* gh023_ps007 */
    { 3, 1 }, /* gh023_ps008 */
    { 2, 1 }, /* gh023_ps008 */
    { 7, 2 }, /* gh023_ps009 */
    { 7, 2 }, /* gh023_ps010 */
    { 2, 3 }, /* gh023_ps011 */
    { 3, 2 }, /* gh023_ps011 */
    { 4, 2 }, /* gh023_ps011 */
    { 2, 2 }, /* gh023_ps012 */
    { 3, 1 }, /* gh023_ps013 */
    { 2, 1 }, /* gh023_ps013 */
    { 0, 3 }, /* gh023_ps014 */
    { 12, 2 }, /* gh023_ps015 */
    { 9, 3 }, /* gh023_th002 */
    { 3, 2 }, /* gh023_ic802 */
    { 4, 2 }, /* gh023_ic802 */
    { 2, 1 }, /* gh023_ic802 */
    { 3, 1 }, /* la6508_romeo_colado */
    { 2, 1 }, /* gh023_ic803 */
    { 5, 1 }, /* gh023_ic803 */
    { 5, 3 }, /* gh023_khs400c */
    { 6, 3 }, /* gh023_khs400c */
    { 3, 2 }, /* gh023_khs400c */
    { 4, 1 }, /* gh023_khs400c */
    { 12, 3 }, /* gh035_f0001 */
    { 8, 3 }, /* gh035_ps0005 */
    { 1, 3 }, /* gh035_ps0007 */
    { 2, 3 }, /* gh035_ps0011 */
    { 3, 2 }, /* gh035_ps0011 */
    { 3, 1 }, /* gh035_ps0013 */
    { 2, 1 }, /* gh035_ps0013 */
    { 0, 3 }, /* gh035_ps0014 */
    { 12, 2 }, /* gh035_ps0015 */
    { 1, 2 }, /* gh035_ps0017 */
    { 8, 1 }, /* gh035_ps0017 */
    { 9, 3 }, /* gh035_th4001 */
    { 3, 2 }, /* gh035_ic7201 */
    { 4, 2 }, /* gh035_ic7201 */
    { 2, 2 }, /* gh035_ic7201 */
    { 10, 3 }, /* gh035_s7301 */
    { 2, 1 }, /* gh035_s7301 */
    { 5, 3 }, /* slim_unidade_colada */
    { 6, 3 }, /* slim_unidade_colada */
    { 3, 2 }, /* slim_unidade_colada */
    { 12, 2 }, /* slim9_entrada_colada */
    { 8, 2 }, /* slim9_ventoinha_colada */
    { 1, 2 }, /* slim9_vibracao_colada */
    { 3, 1 }, /* slim9_driver_colado */
    { 2, 1 }, /* slim9_driver_colado */
    { 9, 2 }, /* slim9_usb_colado */
    { 10, 2 }, /* slim9_tampa_colada */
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
    { 18, 3 }, /* ps2_fat_bt101 */
    { 17, 2 }, /* ps2_fat_bt101 */
    { 18, 3 }, /* ps2_slim_bateria_relogio */
    { 17, 2 }, /* ps2_slim_bateria_relogio */
};

const BancadaComponente g_BancadaComponentes[] = {
    /* gh010_f001 */
    { "F001", "fusivel", "", "12 V do CN401", "Entrada do conversor de 1,5 V (IC404, DIG_+1.5V1).", "Meça a continuidade do F001 com o console desligado e sem a fonte.\nSe abrir, meça a resistência entre a saída do conversor e o terra antes de trocar (curto adiante queima o novo).", "Manual SCPH-30000 6ª ed.: LP pPDF 22; esq. pPDF 12", "", "GH-010,GH-012", 0x4u, -1, 5100, -1, -1, 0, 2, 1, 0 },
    /* gh010_f003 */
    { "F003", "fusivel", "", "12 V", "Entrada do conversor de 5 V (IC409).", "Meça a continuidade do F003 com o console desligado.\nSe abrir, meça a linha de 5 V contra o terra antes de trocar.", "Manual SCPH-30000 6ª ed.: LP pPDF 22, esq. pPDF 12; manual SCPH-30000/35000 3ª ed.: LP pPDF 31", "", "GH-010,GH-012,GH-013", 0x4u, -1, 5100, -1, -1, 0, 2, 1, 1 },
    /* gh010_ps007 */
    { "PS007", "link_protetor", "", "HDD_+5V", "Via Q411, gera o HDD_+5V da baia de expansão.", "Meça a continuidade do PS007.\nMeça o HDD_+5V no conector da baia com o console ligado (sem o HD).", "Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31", "Nestas placas o PS007 NÃO é a vibração (a tabela colada errava).", "GH-010,GH-012,GH-013", 0x4u, -1, 2000, -1, -1, 0, 2, 1, 2 },
    /* gh010_ps008 */
    { "PS008", "link_protetor", "", "SER_+3.5V", "Via IC413 (LP2985), gera o SER_+3.5V do servo do leitor.", "Meça a continuidade do PS008.\nMeça o SER_+3.5V na saída do IC413 com o console ligado.", "Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12", "O PS008 NÃO é o USB (o USB é protegido pelos termistores TH002/TH003).", "GH-010,GH-012,GH-013", 0x4u, -1, 1200, -1, -1, 0, 2, 2, 3 },
    /* gh010_ps009 */
    { "PS009", "link_protetor", "", "CON_+8V", "12 V para o IC414 TA7808F, que gera o CON_+8V das portas de controle (CN302).", "Meça a continuidade do PS009.\nMeça o CON_+8V na saída do IC414 com o console ligado.", "Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12 (corrente não indicada no esquema)", "", "GH-010,GH-012", 0x4u, -1, -1, -1, -1, 0, 2, 1, 5 },
    /* gh013_ps009 */
    { "PS009", "link_protetor", "", "CON_+8V", "Via IC414 TA7808F, gera o CON_+8V.", "Meça a continuidade do PS009.\nMeça o CON_+8V na saída do IC414 com o console ligado.", "Manual SCPH-30000/35000 3ª ed.: LP pPDF 31, esq. pPDF 20", "", "GH-013", 0x4u, -1, 700, -1, -1, 0, 2, 1, 6 },
    /* gh010_ps010 */
    { "PS010", "link_protetor", "", "HDD_+12V", "Via Q414 (GH-010) / Q412 (GH-013), gera o HDD_+12V.", "Meça a continuidade do PS010.\nMeça o HDD_+12V no conector da baia com o console ligado.", "Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31, esq. pPDF 20", "", "GH-010,GH-012,GH-013", 0x4u, -1, 2000, -1, -1, 0, 2, 1, 7 },
    /* gh010_ps012 */
    { "PS012", "link_protetor", "", "+8.5V da ventoinha", "12 V para o driver da ventoinha IC415/Q415, saída CN403.", "Meça a continuidade do PS012.\nMeça a tensão no CN403 com o console ligado e a ventoinha desligada do conector.", "Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 1, 8 },
    /* gh010_ps013 */
    { "PS013", "link_protetor", "", "5 V do controle do spindle", "5 V do pino VCC (25) do IC803 BA6664FM.", "Meça a continuidade do PS013.\nMeça os 5 V no pino 25 do IC803 com o console ligado.", "Manual SCPH-30000 6ª ed.: esq. pPDF 15; 3ª ed.: LP pPDF 31, esq. pPDF 23", "", "GH-010,GH-012,GH-013", 0x4u, -1, 1200, -1, -1, 0, 2, 1, 9 },
    /* gh010_ps014 */
    { "PS014", "link_protetor", "", "12 V do driver óptico", "12 V do pino POWVCC12 (8) do IC802 BA5815FM.", "Meça a continuidade do PS014.\nSe abrir, meça a resistência entre o pino 8 do IC802 e o terra antes de trocar.\nMeça os 12 V no pino 8 do IC802 com o console ligado.", "Manual SCPH-30000 6ª ed.: esq. pPDF 15; 3ª ed.: LP pPDF 31, esq. pPDF 23", "Nestas placas o driver óptico NÃO é alimentado pelo PS011/PS013.", "GH-010,GH-012,GH-013", 0x4u, -1, 2000, -1, -1, 0, 2, 3, 10 },
    /* gh013_ps005 */
    { "PS005", "link_protetor", "", "12 V do CN401", "Entrada do conversor de 1,8 V IC404 (núcleo).", "Meça a continuidade do PS005 com o console desligado.\nSe abrir, meça a saída do conversor de 1,8 V contra o terra antes de trocar.", "Manual SCPH-30000/35000 3ª ed.: LP pPDF 31, esq. pPDF 20", "No GH-013 o PS005 NÃO é a ventoinha.", "GH-013", 0x4u, -1, 2500, -1, -1, 0, 2, 1, 13 },
    /* gh010_th002 */
    { "TH002 / TH003", "termistor", "", "USB_+5V1 / USB_+5V2", "Protegem o 5 V de cada porta USB.", "Meça os 5 V em cada porta USB com o console ligado.\nMeça a resistência do termistor da porta sem 5 V com o console desligado.", "Manual SCPH-30000 6ª ed.: esq. pPDF 12; 3ª ed.: esq. pPDF 20", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 1, 14 },
    /* gh010_th001 */
    { "TH001", "termistor", "", "CON_+3.4V / CON_+3.5V", "Protege o 3,4/3,5 V dos controles e do cartão.", "Meça o 3,5 V no pino de alimentação da porta de controle com o console ligado.\nMeça a resistência do TH001 com o console desligado.", "Manual SCPH-30000 6ª ed.: esq. pPDF 12; 3ª ed.: esq. pPDF 20", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 1, 15 },
    /* gh010_ic802 */
    { "IC802", "ci_driver", "BA5815FM-E2", "", "Driver do foco/tracking/carrinho (no esquema, 'TILT DRIVER').", "Meça os 12 V no pino 8 (POWVCC12) com o console ligado.\nMeça a resistência das bobinas da unidade óptica no conector antes de trocar o CI (bobina em curto queima o CI novo).", "Manual SCPH-30000 6ª ed.: LP pPDF 23; 3ª ed.: LP pPDF 31", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 2, 16 },
    /* gh010_ic803 */
    { "IC803", "ci_driver", "BA6664FM-E2", "", "Controle do motor que gira o disco (spindle).", "Meça os 5 V no pino 25 com o console ligado.\nVerifique se o disco gira; meça o motor do spindle antes de trocar o CI.", "Manual SCPH-30000 6ª ed.: LP pPDF 23; 3ª ed.: LP pPDF 31", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 2, 18 },
    /* gh010_khs400b */
    { "Unidade óptica KHS-400B", "unidade_optica", "", "", "", "Meça (com o leitor de teste e o disco de teste) as leituras antes e depois de limpar a lente.\nMeça a resistência das bobinas de foco e tracking no conector; a faixa aceitável NÃO está nos manuais (comunidade/a confirmar).", "Manual SCPH-30000 6ª ed.: pPDF 5; 3ª ed.: pPDF 10", "", "GH-010,GH-012,GH-013", 0x4u, -1, -1, -1, -1, 0, 2, 4, 20 },
    /* khs400_bobina_colada */
    { "Bobinas da KHS-400B/C (faixa colada)", "unidade_optica", "", "", "", "Meça a resistência das bobinas no conector da unidade com o console desligado.\nCompare com uma unidade boa do mesmo modelo: a faixa abaixo veio de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026), sem fonte; nenhum manual traz resistência de bobina", "", "", 0xcu, -1, -1, 4800, 5200, 2, 2, 1, 24 },
    /* gh023_ps005 */
    { "PS005", "fusivel", "", "+8.5V da ventoinha", "Driver da ventoinha IC415/Q415, CN403.", "Meça a continuidade do PS005.\nMeça a tensão no CN403 com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 8; I (GH-026): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, 700, -1, -1, 0, 2, 1, 25 },
    /* gh023_ps007 */
    { "PS007", "fusivel", "", "CON_+8V", "IC414 (regulador), gera o CON_+8V das portas de controle. No GH-026 o destino está fora da área visível do esquema.", "Meça a continuidade do PS007.\nMeça o CON_+8V no pino de alimentação dos motores da porta de controle com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 8", "", "GH-023,GH-026", 0x8u, -1, 700, -1, -1, 0, 2, 1, 26 },
    /* gh023_ps008 */
    { "PS008", "link_protetor", "", "SER_+3.5V", "IC413, gera o SER_+3.5V do servo.", "Meça a continuidade do PS008.\nMeça o SER_+3.5V com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, 1200, -1, -1, 0, 2, 2, 27 },
    /* gh023_ps009 */
    { "PS009", "link_protetor", "", "HDD_+5V", "Q411, gera o HDD_+5V (GH-026: destino cortado no PDF).", "Meça a continuidade do PS009.\nMeça o HDD_+5V no conector da baia com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, 2000, -1, -1, 0, 2, 1, 29 },
    /* gh023_ps010 */
    { "PS010", "link_protetor", "", "HDD_+12V", "Q412, gera o HDD_+12V (GH-026: destino cortado no PDF).", "Meça a continuidade do PS010.\nMeça o HDD_+12V no conector da baia com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, 2000, -1, -1, 0, 2, 1, 30 },
    /* gh023_ps011 */
    { "PS011", "link_protetor", "", "alimentação de motor do LA6508", "Alimentação de motor do IC802 LA6508.", "Meça a continuidade do PS011.\nSe abrir, meça a resistência entre os pinos de alimentação de motor do IC802 e o terra antes de trocar.", "Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 11; I (GH-026): esq. pPDF 11", "", "GH-023,GH-026", 0x8u, -1, 2000, -1, -1, 0, 2, 3, 31 },
    /* gh023_ps012 */
    { "PS012", "link_protetor", "", "driver do spindle", "Área do IC803 LB11971 (driver do spindle).", "Meça a continuidade do PS012.\nVerifique se o disco gira com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): esq. pPDF 11", "", "GH-023,GH-026", 0x8u, -1, 1200, -1, -1, 0, 2, 1, 34 },
    /* gh023_ps013 */
    { "PS013", "fusivel", "", "SERV_+5V", "Banco de resistores até a entrada do IC807 78M05 (5 V do servo). NÃO alimenta o driver.", "Meça a continuidade do PS013.\nMeça os 5 V na saída do IC807 com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 11", "", "GH-023,GH-026", 0x8u, -1, 400, -1, -1, 0, 2, 2, 35 },
    /* gh023_ps014 */
    { "PS014", "link_protetor", "", "CON_+3.4V", "IC417, gera o CON_+3.4V dos controles e do cartão.", "Meça a continuidade do PS014.\nMeça o 3,4 V na porta de controle com o console ligado.", "Manual SCPH-50000 H (GH-023): LP pPDF 23", "", "GH-023", 0x8u, -1, 2000, -1, -1, 0, 2, 1, 37 },
    /* gh023_ps015 */
    { "PS015", "link_protetor", "", "conversor de 5,13 V", "Conversor de 5 V (Q417/IC409).", "Meça a continuidade do PS015 com o console desligado.\nSe abrir, meça a linha de 5 V contra o terra antes de trocar.", "Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, 4000, -1, -1, 0, 2, 1, 38 },
    /* gh023_th002 */
    { "TH002 / TH003", "termistor", "", "USB_+5V1 / USB_+5V2", "Protegem o 5 V de cada porta USB.", "Meça os 5 V em cada porta USB com o console ligado.\nMeça a resistência do termistor da porta sem 5 V com o console desligado.", "Manual SCPH-50000 H (GH-023): esq. pPDF 8", "", "GH-023,GH-026", 0x8u, -1, -1, -1, -1, 0, 2, 1, 39 },
    /* gh023_ic802 */
    { "IC802", "ci_driver", "LA6508H-TLM-E", "", "Driver de motor (carrinho, gaveta, foco, tracking). Pino 17 = VM1, 13 = VM2, 16 = MUTE (esq. GH-026 pPDF 11).", "Meça a alimentação nos pinos VM1 (17) e VM2 (13) com o console ligado.\nMeça a resistência das bobinas da unidade óptica antes de trocar o CI (bobina em curto queima o CI novo).", "Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23, esq. pPDF 11", "", "GH-023,GH-026", 0x8u, -1, -1, -1, -1, 0, 0, 3, 40 },
    /* la6508_romeo_colado */
    { "IC802 LA6508 (troca + 'Romeo Mod', colado)", "ci_driver", "", "", "", "Meça as bobinas antes de qualquer troca.\nA modificação no pino 17 e o limite de 4 Ω vieram de uma tabela sem fonte: nenhum manual cita; não execute sem uma fonte técnica confiável.", "tabela colada pelo usuário (13/11/2026); HSOP-36, '< 4 Ω' e 'Romeo Mod' não constam dos manuais", "", "GH-023,GH-026", 0x8u, -1, -1, -1, -1, 2, 2, 1, 43 },
    /* gh023_ic803 */
    { "IC803", "ci_driver", "LB11971H-TLM-E", "", "Driver do motor do spindle.", "Meça a alimentação do IC803 (via PS012) com o console ligado.\nVerifique se o disco gira; meça o motor do spindle antes de trocar o CI.", "Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23", "", "GH-023,GH-026", 0x8u, -1, -1, -1, -1, 0, 2, 2, 44 },
    /* gh023_khs400c */
    { "Unidade óptica KHS-400C (pickup SF-HD7/8/9/10)", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\nMeça a resistência das bobinas no conector; a faixa aceitável NÃO está nos manuais.", "Manual SCPH-50000 H (GH-023): pPDF 19; I (GH-026): pPDF 17", "", "GH-023,GH-026", 0x8u, -1, -1, -1, -1, 0, 2, 4, 46 },
    /* gh035_f0001 */
    { "F0001", "fusivel", "", "entrada DC (J4000)", "Entrada DC vinda da fonte.", "Meça a continuidade do F0001 com o console desligado.\nSe abrir, meça a resistência da entrada contra o terra antes de trocar.", "Manual SCPH-70000 1ª ed. (GH-035): LP pPDF 23, esq. pPDF 7", "", "GH-035", 0x10u, -1, 6300, -1, -1, 0, 2, 1, 50 },
    /* gh035_ps0005 */
    { "PS0005", "fusivel", "", "+8.5V da ventoinha (CN4562)", "FB4001 até o CN4562 (+8.5V / GND / PWM).", "Meça a continuidade do PS0005.\nMeça os 8,5 V no CN4562 com o console ligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 23 (TF16SN1.60T, 1,6 A) × esq. pPDF 7 (1,25 A)", "O próprio manual diverge na corrente (1,25 A no esquema, 1,6 A na lista de peças).", "GH-035", 0x10u, -1, -1, -1, -1, 2, 2, 1, 51 },
    /* gh035_ps0007 */
    { "PS0007", "fusivel", "", "CON_+8V", "CON_+8V, tirado do +8,5 V comutado por Q4562.", "Meça a continuidade do PS0007.\nMeça o CON_+8V na porta de controle com o console ligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7", "", "GH-035", 0x10u, -1, 700, -1, -1, 0, 2, 1, 52 },
    /* gh035_ps0011 */
    { "PS0011", "link_protetor", "", "alimentação do driver RS2004FS", "Linha que segue para a região do IC7201 RS2004FS (VM1 = pino 32, VM2 = pino 24); ligação ao pino não confirmada traço a traço.", "Meça a continuidade do PS0011.\nSe abrir, meça os pinos VM1/VM2 do IC7201 contra o terra antes de trocar.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10", "", "GH-035", 0x10u, -1, 2500, -1, -1, 0, 2, 2, 53 },
    /* gh035_ps0013 */
    { "PS0013", "fusivel", "", "5 V do servo", "+8.5V até a entrada do IC7001 78M05 (NÃO alimenta o driver).", "Meça a continuidade do PS0013.\nMeça os 5 V na saída do IC7001 com o console ligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10", "", "GH-035", 0x10u, -1, 400, -1, -1, 0, 2, 2, 55 },
    /* gh035_ps0014 */
    { "PS0014", "link_protetor", "", "CON_+3.4V", "IC4300 NCP631, gera o CON_+3.4V (não é a ventoinha).", "Meça a continuidade do PS0014.\nMeça o 3,4 V na porta de controle com o console ligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7", "", "GH-035", 0x10u, -1, 2000, -1, -1, 0, 2, 1, 57 },
    /* gh035_ps0015 */
    { "PS0015", "link_protetor", "", "conversor de 5,13 V", "Conversor de 5,13 V.", "Meça a continuidade do PS0015 com o console desligado.\nSe abrir, meça a linha de 5 V contra o terra antes de trocar.", "Manual SCPH-70000 1ª ed.: LP pPDF 23 (alternativa CCP2E100)", "", "GH-035", 0x10u, -1, 4000, -1, -1, 0, 2, 1, 58 },
    /* gh035_ps0017 */
    { "PS0017", "fusivel", "", "+8.5V comutado", "Q4562 (comutado por SW8.5), alimenta o +8.5V e o CON_+8V.", "Meça a continuidade do PS0017.\nMeça o +8,5 V comutado com o console ligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7", "", "GH-035", 0x10u, -1, 2500, -1, -1, 0, 2, 2, 59 },
    /* gh035_th4001 */
    { "TH4001 / TH4002", "termistor", "miniSMDC100F", "USB_+5V1 / USB_+5V2", "Protegem o 5 V de cada porta USB.", "Meça os 5 V em cada porta USB com o console ligado.\nMeça a resistência do termistor da porta sem 5 V com o console desligado.", "Manual SCPH-70000 1ª ed.: LP pPDF 26, esq. pPDF 7", "", "GH-035", 0x10u, -1, -1, -1, -1, 0, 2, 1, 61 },
    /* gh035_ic7201 */
    { "IC7201", "ci_driver", "RS2004FS-E2", "", "Driver único do leitor: spindle e atuadores.", "Meça a alimentação nos pinos VM1 (32) e VM2 (24) com o console ligado.\nMeça as bobinas da unidade óptica antes de trocar o CI.", "Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10", "", "GH-035", 0x10u, -1, -1, -1, -1, 0, 2, 3, 62 },
    /* gh035_s7301 */
    { "S7301 (OPEN_SW) e S4552 (OPEN_DETECT)", "chave", "S7301 MPU11190MLBA", "", "Chaves que detectam a tampa aberta.", "Meça a continuidade de cada chave com a tampa aberta e fechada (console desligado).\nLimpe ou troque só a chave que não muda de estado.", "Manual SCPH-70000 1ª ed.: esq. pPDF 10 e 13, LP pPDF 26", "SW301/SW302 (da tabela colada) não existem no GH-035.", "GH-035", 0x10u, -1, -1, -1, -1, 0, 2, 2, 65 },
    /* slim_unidade_colada */
    { "Unidade óptica do Slim (PVR-802W / KHS-430A, colado)", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente.\nMeça as bobinas e compare com uma unidade boa: modelo e faixa vieram de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026); o manual do GH-035 só traz 'TRAVERSE SANKYO/MITSUMI' (pPDF 16), sem modelo de pickup", "", "", 0x30u, -1, -1, 4700, 5200, 2, 2, 3, 67 },
    /* slim9_entrada_colada */
    { "Fusível de entrada do SCPH-9000x (colado)", "fusivel", "", "", "", "Meça a tensão da fonte e a continuidade do fusível de entrada com o console desligado.\nSem manual destas placas: confirme o designador na serigrafia.", "tabela colada pelo usuário (13/11/2026); sem manual do SCPH-9000x no material", "", "", 0x20u, 7500, -1, -1, -1, 2, 2, 1, 70 },
    /* slim9_ventoinha_colada */
    { "Fusível da ventoinha do SCPH-9000x (colado)", "fusivel", "", "", "", "Meça a tensão no conector da ventoinha com o console ligado.\nSem manual destas placas: confirme o designador na serigrafia.", "tabela colada pelo usuário (13/11/2026)", "", "", 0x20u, -1, -1, -1, -1, 2, 2, 1, 71 },
    /* slim9_vibracao_colada */
    { "Linha de 8 V dos controles do SCPH-9000x (colado)", "fusivel", "", "", "", "Meça a tensão dos motores na porta de controle com o console ligado.\nSem manual destas placas: confirme o designador na serigrafia.", "tabela colada pelo usuário (13/11/2026)", "", "", 0x20u, -1, -1, -1, -1, 2, 2, 1, 72 },
    /* slim9_driver_colado */
    { "Driver do leitor do SCPH-9000x (colado)", "ci_driver", "", "", "", "Meça a alimentação do driver do leitor com o console ligado.\nSem manual destas placas: confirme o CI na serigrafia.", "tabela colada pelo usuário (13/11/2026)", "", "", 0x20u, -1, -1, -1, -1, 2, 2, 2, 73 },
    /* slim9_usb_colado */
    { "Proteção do USB do SCPH-9000x (colado)", "termistor", "", "", "", "Meça os 5 V em cada porta USB com o console ligado.\nSem manual destas placas: confirme o componente na serigrafia (nos modelos com manual é um termistor).", "tabela colada pelo usuário (13/11/2026)", "", "", 0x20u, -1, -1, -1, -1, 2, 2, 1, 75 },
    /* slim9_tampa_colada */
    { "Chaves da tampa do SCPH-9000x (colado)", "chave", "", "", "", "Meça a continuidade das chaves da tampa aberta e fechada.\nSem manual destas placas: confirme as chaves na serigrafia.", "tabela colada pelo usuário (13/11/2026)", "", "", 0x20u, -1, -1, -1, -1, 2, 2, 1, 76 },
    /* ps1_ps601 */
    { "PS601", "link_protetor", "CCP2E20", "MOT +8V", "Da entrada de +8 V para o MOT +8V (motores do leitor), por L601.", "Meça a continuidade do PS601 com o console desligado.\nSe abrir, meça o MOT +8V contra o terra antes de trocar (driver ou motor em curto queima o novo).", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "A tabela colada ligava o PS601 à vibração; nos esquemas a vibração parece vir do EXT +8V (PS602).", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 2, 77 },
    /* ps1_ps602 */
    { "PS602", "link_protetor", "CCP2E20", "EXT +8V", "EXT +8V; o +8 V do conector frontal (motores do controle) parece sair dele (PU-22 pPDF 21, leitura provável).", "Meça a continuidade do PS602.\nMeça os 8 V no pino de alimentação dos motores da porta de controle com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 1, 79 },
    /* ps1_ps603 */
    { "PS603", "link_protetor", "CCP2E20", "entrada do regulador de 5 V", "Entrada do IC601 TA78M05F (regulador de 5 V). Não alimenta o driver óptico.", "Meça a continuidade do PS603.\nMeça os 5 V na saída do IC601 com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "", "PU-18,PU-22,PU-23", 0x1u, -1, 800, -1, -1, 0, 2, 2, 80 },
    /* ps1_ps604 */
    { "PS604", "link_protetor", "CCP2E50 (PU-18)", "DIG +3.3V", "Da entrada de +3,3 V para o DIG +3.3V (a alimentação principal da lógica).", "Meça a continuidade do PS604 com o console desligado.\nSe abrir, meça o DIG +3.3V contra o terra antes de trocar.\nMeça os 3,3 V com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12 (2 A no esquema, 2,3 A na LP, código 1-576-384-21); Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "O próprio manual do PU-23 diverge: 2 A no esquema e 2,3 A na lista de peças.", "PU-18,PU-22,PU-23", 0x1u, -1, 2000, -1, -1, 0, 2, 3, 82 },
    /* ps1_ps605 */
    { "PS605", "link_protetor", "CCP2F10 (PU-18)", "CTR 3.3V", "CTR 3.3V: a alimentação das portas de controle e do cartão.", "Meça a continuidade do PS605.\nMeça os 3,3 V na porta de controle com o console ligado.", "Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada", "A tabela colada trocava as funções do PS604 e do PS605.", "PU-18,PU-22,PU-23", 0x1u, -1, 600, -1, -1, 0, 2, 1, 85 },
    /* pu18_ic704 */
    { "IC704", "ci_driver", "BA6392FP-E2", "", "Driver do leitor (foco, tracking, carrinho, spindle).", "Meça a alimentação do IC704 (MOT +8V) com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-5500 (PU-18) pPDF 68, 69 e 87, página escaneada", "No PU-18 o IC702 é outro chip (NJM2904M).", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 2, 86 },
    /* pu22_ic722 */
    { "IC722", "ci_driver", "BA5977FP-E2", "", "Driver do leitor, alimentado pelo MOT +8V.", "Meça o MOT +8V no IC722 com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-9000 3ª ed. (PU-23) pPDF 21; manual SCPH-7500 (PU-22) pPDF 19, página escaneada", "", "PU-22,PU-23", 0x1u, -1, -1, -1, -1, 0, 2, 2, 88 },
    /* ps1_ksm440 */
    { "Unidade óptica KSM-440ADM (PU-18) / KSM-440AEM (PU-22, PU-23)", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\nMeça o sinal de RF no ponto de teste do manual: 0,95 a 1,35 Vp-p (SCPH-5500) ou 0,90 a 1,35 Vp-p (SCPH-7500/9000).", "Manual SCPH-5500 pPDF 4 e 65 (página escaneada); manual SCPH-9000 3ª ed. pPDF 3", "'KSM-440ACM' e 'BIAS 1,72 V' (da tabela colada) não aparecem nos manuais.", "PU-18,PU-22,PU-23", 0x1u, -1, -1, -1, -1, 0, 2, 3, 90 },
    /* ps1_bobina_colada */
    { "Bobinas da KSM-440 (faixa colada)", "unidade_optica", "", "", "", "Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina", "", "", 0x1u, -1, -1, 4400, 5000, 2, 2, 1, 93 },
    /* psone_ps600 */
    { "PS600", "link_protetor", "CCP2E63 (-21 a -61); micro-fusível 2 A (-71)", "entrada DC 7,5 V", "Perto do DC IN 7.5V nas vistas da placa (pPDF 9 a 12); a ligação não foi conferida no esquema.", "Meça a continuidade do PS600 com o console desligado.\nMeça os 7,5 V no jack J001 com a fonte ligada.\nSe o PS600 abrir, meça a entrada contra o terra antes de trocar.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31; vistas da placa pPDF 9 a 12", "Na placa -71 o PS600 é um micro-fusível de 2 A (1-576-415-11). Não existe PS001 no PSone.", "PM-41", 0x2u, -1, 2500, -1, -1, 0, 2, 1, 94 },
    /* psone_j001 */
    { "J001 (jack de entrada 7,5 V)", "conector", "", "", "", "Meça os 7,5 V no J001 com a fonte ligada e o console desligado.\nMeça a continuidade do pino central até a placa (solda trincada é comum).", "Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 30", "A tabela colada chamava o jack de CN601.", "PM-41", 0x2u, 7500, -1, -1, -1, 0, 2, 1, 95 },
    /* psone_ps601 */
    { "PS601", "link_protetor", "CCP2E20 (micro-fusível na -71)", "provável CTR7.5V", "A malha CTR7.5V existe (pPDF 6), mas a ligação do PS601 a ela não foi conferida.", "Meça a continuidade do PS601.\nMeça a tensão dos motores na porta de controle com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 96 },
    /* psone_ps603 */
    { "PS603", "link_protetor", "CCP2E20", "", "Função não conferida (esquema vetorial sem texto); não existe na placa -71.", "Meça a continuidade do PS603 (placas -11 a -61).\nSiga a trilha até o componente que ele alimenta antes de concluir.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 97 },
    /* psone_ps004_ps606 */
    { "PS004 / PS606", "link_protetor", "CCP2E20 (micro-fusível na -71)", "", "Função não conferida (esquema vetorial sem texto).", "Meça a continuidade do PS004 e do PS606.\nSiga a trilha até o componente que cada um alimenta antes de concluir.", "Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 98 },
    /* psone_ic722 */
    { "IC722", "ci_driver", "BA5947FP-E2", "", "Driver do leitor do PSone.", "Meça a alimentação do IC722 com o console ligado.\nMeça as bobinas e o motor do spindle antes de trocar o CI.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 30", "A tabela colada dizia BA5977FP (esse é o do PU-22/PU-23).", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 2, 99 },
    /* psone_s001 */
    { "S001 (liga/desliga)", "chave", "", "", "", "Meça a continuidade da chave nas duas posições com o console desligado.\nTroque só se ela não fechar o contato.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 32", "A tabela colada chamava de SW001/PB6161 (não aparece no manual).", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 1, 101 },
    /* psone_c550 */
    { "C550 / C551", "capacitor", "220 µF 4 V (ELECT CHIP)", "", "Acoplamento do vídeo composto (segundo a tabela colada; não conferido no esquema).", "Meça a capacitância e a ESR fora da placa (ou compare com um capacitor bom).\nTroque só os que estiverem fora do valor.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 29", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 1, 102 },
    /* psone_ksm440bam */
    { "Unidade óptica KSM-440BAM", "unidade_optica", "", "", "", "Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\nMeça o RF no ponto de teste do manual.", "Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 4", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 2, 3, 103 },
    /* psone_bobina_colada */
    { "Bobinas da KSM-440BAM (faixa colada)", "unidade_optica", "", "", "", "Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.", "tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina", "", "", 0x2u, -1, -1, 4500, 5000, 2, 2, 1, 106 },
    /* ps1_ic601 */
    { "IC601 (regulador de 5 V)", "regulador", "TA78M05F (TE16L)", "AUD +5V, VID +5V, DIG +5V e o Q609", "Entrada pelo PS603 (+8V do CN602); saída no AUD/VID/DIG +5V e no regulador do Q609. PU-22: entrada 7,6 V, saída 4,9 V.", "Meça o pino 1 (IN, 7,6 V no esquema do PU-22) e o pino 3 (OUT, 4,9 V) com o console ligado.\nSe a saída estiver baixa, meça as malhas de 5 V contra o terra com o console desligado antes de trocar.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas", "Código da lista do PU-18 (-11/-21); a lista do PU-22 não está no material.", "PU-18,PU-22", 0x1u, 5000, -1, -1, -1, 0, 0, 3, 107 },
    /* ps1_q609_reg35 */
    { "Q609 (regulador de 3,5 V do SER +3.5V)", "regulador", "2SB624-BV345; par Q610/Q611 (PU-18) ou Q612 FMW1 (PU-22)", "SER +3.5V", "Regulador discreto: entrada na saída do IC601, saída SER +3.5V. O destino na placa grande não foi conferido (no PSone o SER +3.5V vai ao CD DSP).", "Meça o SER +3.5V com o console ligado (PU-22: 3,5 V no coletor, 4,9 V no emissor do Q609).\nSe faltar com a entrada certa, meça o Q609 e o par de controle em teste de diodo, fora do circuito.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas", "", "PU-18,PU-22", 0x1u, 3500, -1, -1, -1, 0, 2, 2, 110 },
    /* ps1_cn602 */
    { "CN602 (conector de 5 pinos do bloco de força)", "conector", "", "+8V (pino 1), GND (2), +3.3V (3), GND (4), RESET (5)", "+8V vai a PS601/602/603; +3.3V a PS604/605. No bloco de força o cabo sai pelo CN101 (8V, GND, 3.5V, GND, MOUT).", "Meça o pino 1 (+8V) e o pino 3 (+3.3V) contra o GND com o console ligado.\nSe faltar, meça no CN101 do bloco de força e a continuidade do cabo.", "Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3 e bloco de força 1-468-176-11 pPDF 2; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15, lista de peças pPDF 30, bloco de força pPDF 18; páginas escaneadas", "", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 112 },
    /* ps1_fusivel_bloco_forca */
    { "F001 / F101 (fusível do bloco de força)", "fusivel", "2 A 250 V (1-468-176-11: SCPH-5500/7500); 2 A 125 V (1-468-218-21 e -31: SCPH-5501); 1,6 A 250 V (1-468-219-13: SCPH-5502; 1-468-243-11)", "entrada de rede (CA)", "Em série com a entrada de rede, antes do filtro e da ponte.", "Meça a continuidade com o cabo fora da tomada e os capacitores descarregados.\nSe abrir, meça o FET de chaveamento e a ponte antes de trocar; use o valor do seu bloco.", "Manual SCPH-5500 (PU-18): esquemas do bloco de força pPDF 18 (1-468-176-11), 20 (1-468-218-21), 22 (1-468-218-31), 24 (1-468-219-13) e 26 (1-468-243-11), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2", "Lado da rede: tensão perigosa. Blocos 1-468-218-11 e de PU-23 não conferidos.", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 113 },
    /* ps1_sw101_power */
    { "SW101 / SW201 (chave POWER no bloco de força)", "chave", "", "", "Chave dupla que corta os 8 V e os 3,5 V antes do CN101 (SW101 em 1-468-176-11, SW201 em 1-468-218-21).", "Meça a continuidade dos dois contatos nas duas posições com o cabo fora da tomada.", "Manual SCPH-5500 (PU-18): bloco de força pPDF 18 (1-468-176-11) e pPDF 20 (1-468-218-21), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2", "", "PU-18,PU-22", 0x1u, -1, -1, -1, -1, 0, 0, 1, 114 },
    /* pu18_s301 */
    { "S301 (provável chave da tampa)", "chave", "PUSH SWITCH (1KEY)", "", "A lista do PU-18 só diz PUSH SWITCH (1KEY); no PSone o S301 é o CD DOOR OPEN/CLOSE DET.", "Meça a continuidade da chave apertada e solta com o console desligado.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 33, página escaneada", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 1, 115 },
    /* ps1_cn701 */
    { "CN701 (conector de 4 pinos dos motores do leitor)", "conector", "PIN, CONNECTOR (1.5mm) (SMD) 4P", "motores do spindle e do carrinho", "Pinos conferidos só no PSone (mesma peça): SL-, SL+, SP+, SP-.", "Meça a resistência de cada motor pelo conector com o console desligado e compare com um leitor bom.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 2, 116 },
    /* ps1_cn702 */
    { "CN702 (conector flat de 16 pinos da unidade óptica)", "conector", "CONNECTOR, FFC/FPC (LIF(NON-ZIF)) 16P", "laser, fotodiodos, foco e tracking", "Pinos conferidos só no PSone (mesma peça): 13/16 foco, 14/15 tracking.", "Meça a continuidade das bobinas e de cada via do flat com o console desligado.", "Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26", "", "PU-18", 0x1u, -1, -1, -1, -1, 0, 2, 3, 118 },
    /* psone_ps602 */
    { "PS602 (só na PM-41 -11)", "link_protetor", "CCP2E20", "", "Um dos links depois do S001 na -11; a carga não foi conferida.", "Meça a continuidade do PS602 com o console desligado (só na placa -11).", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquema da -11 pPDF 23", "", "PM-41", 0x2u, -1, 800, -1, -1, 0, 2, 1, 121 },
    /* psone_ic601 */
    { "IC601 (regulador de 5 V)", "regulador", "MC78M05CDTRK", "AUD +5V, VID +5V, DIG +5V e a entrada do IC602", "Entrada pelo PS603 (-11 a -61; 7,4 V no esquema); saída de 5 V no áudio, vídeo e IC602.", "Meça o pino 1 (VIN, 7,4 V no esquema) e o pino 3 (VOUT, 5 V) com o console ligado.\nSe a entrada faltar, meça o PS603; se a saída estiver baixa, meça as malhas de 5 V contra o terra desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas de alimentação pPDF 23 (-11), 24 (-21 a -61) e 25 (-71)", "", "PM-41", 0x2u, 5000, -1, -1, -1, 0, 0, 3, 122 },
    /* psone_ic602 */
    { "IC602 (regulador de 3,5 V do SER +3.5V)", "regulador", "LP2985IM5X-3.5 (placas -11 a -61)", "SER +3.5V e AUD +3.5V", "Entrada de 5 V do IC601; saída 3,5 V (pino 5) no SER +3.5V, que vai ao IC732 (CD DSP, servo e SPU). Não montado na -71.", "Meça a entrada (pinos 1 e 3, 5 V) e a saída (pino 5, 3,5 V) com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 23 (-11), 24 (-21 a -61) e 26 (servo, entrada do SER +3.5V)", "", "PM-41", 0x2u, 3500, -1, -1, -1, 0, 0, 3, 125 },
    /* psone_ic607_ic606 */
    { "IC607 / IC606 (controle do regulador de 3,3 V)", "regulador", "TL594CPWR (IC607, placas -31 a -71); TL594CD-R2 (IC606, placa -21)", "DIG +3.3V e CTR 3.3V", "Controla o Q602 a partir do PS606; saída DIG +3.3V e CTR 3.3V. Na -11 o papel é do IC603/IC604 (BA00AST-V5, BA00ASFP-E2).", "Meça o DIG +3.3V e o CTR 3.3V com o console ligado.\nMeça o VCC do IC607 (pino 12) e o PS606 antes de suspeitar do CI.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 24 (-21 a -61) e 25 (-71); bloco pPDF 6", "IC606 (-21): 8-759-346-78.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 4, 128 },
    /* psone_q602 */
    { "Q602 (transistor do regulador de 3,3 V)", "regulador", "2SB1424-T100-QR (placas -21 a -71)", "DIG +3.3V e CTR 3.3V", "Transistor de passagem do regulador de 3,3 V: depois do PS606 e do L602, saída por L603.", "Meça o emissor (7,4 V no esquema) e o coletor (3,5 V) com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquemas pPDF 24 (-21 a -61) e 25 (-71)", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 1, 132 },
    /* psone_ic205_ic608 */
    { "IC205 / IC608 (regulador de 2,5 V)", "regulador", "MM1562FFBE (IC205 na -61; IC608 na -71)", "DIG 2.5V (+2.5V)", "Gera o DIG 2.5V da GPU com SG-RAM (CXD9500Q) nas placas -61 e -71.", "Meça o +2.5V na saída e a entrada do regulador com o console ligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; bloco pPDF 6 (-61) e pPDF 7 (-71); esquema da -71 pPDF 25", "", "PM-41", 0x2u, 2500, -1, -1, -1, 0, 0, 3, 133 },
    /* psone_s301 */
    { "S301 (chave da tampa do CD)", "chave", "SWITCH, PUSH (1 KEY) (CD DOOR OPEN/CLOSE DET)", "", "Ligada ao Mechacon IC304 como CD DOOR OPEN/CLOSE DET.", "Meça a continuidade da chave apertada e solta com o console desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 32; esquema do Mechacon pPDF 19", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 1, 136 },
    /* psone_cn701 */
    { "CN701 (conector de 4 pinos dos motores do leitor)", "conector", "PIN, CONNECTOR (1.5mm) (SMD) 4P", "1 SL-, 2 SL+, 3 SP+, 4 SP-", "Saídas do IC722 (por FB701 a FB704) aos motores do carrinho e do spindle.", "Meça a resistência do spindle (pinos 3-4) e do carrinho (1-2) com o console desligado e compare com um leitor bom.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26", "Servo da -71 não conferido.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 2, 137 },
    /* psone_cn702 */
    { "CN702 (conector flat de 16 pinos da unidade óptica)", "conector", "CONNECTOR, FFC/FPC 16P", "1 LD, 2 VCC, 12 LS, 13 FCS+, 14 TRK+, 15 TRK-, 16 FCS-", "Liga a unidade óptica ao IC723, ao Q701 e ao IC722.", "Meça a continuidade do foco (13-16), do tracking (14-15) e de cada via do flat com o console desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26", "Servo da -71 não conferido.", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 3, 139 },
    /* psone_cn101_cn102 */
    { "CN101 / CN102 (portas frontais: controle e cartão)", "conector", "TERMINAL BOARD (FRONT), 17 pinos", "CTR 3.3V e CTR 7.5V (bloco pPDF 6)", "Portas de controle e cartão; recebem CTR 3.3V e CTR 7.5V (diagrama de blocos).", "Meça o CTR 3.3V na porta com o console ligado e a continuidade de cada pino com ele desligado.", "Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; diagrama de blocos pPDF 6 e 7", "", "PM-41", 0x2u, -1, -1, -1, -1, 0, 0, 2, 142 },
    /* ps2_fat_bt101 */
    { "BT101", "bateria", "CR2032 (lítio)", "a reserva do relógio (Timer backup power)", "A bateria CR2032 no suporte BT101 mantém o relógio com o console desligado.", "Meça a tensão da CR2032 no BT101 com o console desligado e fora da tomada.\nCompare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma CR2032.\nCom a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do BT101 até o resto do circuito (contatos do suporte, procurando oxidação).", "Manual SCPH-30000 6ª ed.: pPDF 2 ('CR2032 lithium battery onboard ... as Timer backup power') e pPDF 25 (BT101 1-756-076-21); SCPH-35000 GH-013 3ª ed.: pPDF 2, 14 e 35; SCPH-50000 GH-023 2ª ed.: pPDF 18 e 20; SCPH-50000 GH-026 2ª ed.: pPDF 19", "", "GH-010,GH-012,GH-013,GH-023,GH-026", 0xcu, -1, -1, -1, -1, 0, 0, 2, 144 },
    /* ps2_slim_bateria_relogio */
    { "Bateria do relógio (Slim)", "bateria", "", "", "", "Meça a tensão da bateria do relógio com o console desligado e fora da tomada.\nCompare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma do mesmo tipo.\nCom a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do caminho dela (trilha e contatos, procurando oxidação).", "o manual do SCPH-70000 (GH-035) do projeto não traz bateria na lista de peças nem no esquema (procurado em 13/11); as 9000x não têm manual no projeto. O lugar, o designador e o tipo: conferir na placa (o SCPH-90006 do usuário, regra 24)", "No SCPH-90006 do usuário o console não guarda data nem hora: o caso de teste desta sonda.", "", 0x30u, -1, -1, -1, -1, 2, 2, 2, 146 },
};
const int g_BancadaComponentesN = 89;

const BancadaIdentPs2 g_BancadaIdentPs2[] = {
    { 5, 0, 255, 3, 1, "H/I/J", "Mechacon 5.x: SCPH-50000 (chassi H/I/J; GH-023, GH-026, GH-029)" },
    { 6, 0, 5, 4, 1, "K", "Mechacon 6.0 a 6.5: SCPH-70000 (chassi K; GH-032, GH-035)" },
    { 6, 6, 7, 4, 1, "L", "Mechacon 6.6 e 6.7: SCPH-75000 (chassi L; GH-037, GH-040, GH-041)" },
    { 6, 10, 11, 4, 1, "M", "Mechacon 6.10 e 6.11: SCPH-77000 (chassi M; GH-051, GH-052)" },
    { 6, 12, 255, 5, 1, "N/P/R", "Mechacon 6.x acima de 6.11: SCPH-79000/90000 (chassi N/P/R; o PS2Ident decide pelo ModelID)" },
    { 0, 0, 255, 2, 2, "A a G", "Mechacon até 4.x: FAT anterior ao SCPH-50000 (chassi A a G)" },
};
const int g_BancadaIdentPs2N = 6;

const char g_BancadaCatalogo[] =
    "CATÁLOGO DE BANCADA (PS1/PSone e PS2) - gerado de dados/bancada/componentes.json\n"
    "A bancada não afirma defeito: aponta onde MEDIR. Confiança: 'manual de serviço' (com a página), 'comunidade'\n"
    "(fonte pública) ou 'a confirmar' (sem fonte; confira na bancada antes de confiar).\n"
    "\n"
    "== PlayStation (modelo grande) PU-18, PU-22 e PU-23 (ps1_fat_pu18_pu22) ==\n"
    "Modelos: SCPH-5500, SCPH-5501, SCPH-5502, SCPH-5503, SCPH-7500, SCPH-7501, SCPH-7502, SCPH-7503, SCPH-9000, SCPH-9001, SCPH-9002, SCPH-9003\n"
    "Placas: PU-18, PU-22, PU-23\n"
    "Fonte: Manual SCPH-5500 pPDF 3 (PU-18); manual SCPH-7500 pPDF 1 e 4 (PU-22); manual SCPH-9000 3ª ed. pPDF 1, 2, 4 e 19 (PU-23). PU-7, PU-8 e PU-20 não estão nos manuais do projeto (confiança: manual de serviço)\n"
    "\n"
    "  PS601 [link_protetor] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação CCP2E20; código 1-576-123-21; 0,80 A; malha MOT +8V\n"
    "    Alimenta: Da entrada de +8 V para o MOT +8V (motores do leitor), por L601. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 3), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça a continuidade do PS601 com o console desligado.\n"
    "    - Se abrir, meça o MOT +8V contra o terra antes de trocar (driver ou motor em curto queima o novo).\n"
    "    Atenção: A tabela colada ligava o PS601 à vibração; nos esquemas a vibração parece vir do EXT +8V (PS602).\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada\n"
    "\n"
    "  PS602 [link_protetor] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação CCP2E20; código 1-576-123-21; 0,80 A; malha EXT +8V\n"
    "    Alimenta: EXT +8V; o +8 V do conector frontal (motores do controle) parece sair dele (PU-22 pPDF 21, leitura provável). (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 3)\n"
    "    - Meça a continuidade do PS602.\n"
    "    - Meça os 8 V no pino de alimentação dos motores da porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada\n"
    "\n"
    "  PS603 [link_protetor] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação CCP2E20; código 1-576-123-21; 0,80 A; malha entrada do regulador de 5 V\n"
    "    Alimenta: Entrada do IC601 TA78M05F (regulador de 5 V). Não alimenta o driver óptico. (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS603.\n"
    "    - Meça os 5 V na saída do IC601 com o console ligado.\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada\n"
    "\n"
    "  PS604 [link_protetor] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação CCP2E50 (PU-18); 2,00 A; malha DIG +3.3V\n"
    "    Alimenta: Da entrada de +3,3 V para o DIG +3.3V (a alimentação principal da lógica). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 3), Erro de cálculo (CPU/GTE/VU/FPU) (peso 1), RAM com erro (peso 1)\n"
    "    - Meça a continuidade do PS604 com o console desligado.\n"
    "    - Se abrir, meça o DIG +3.3V contra o terra antes de trocar.\n"
    "    - Meça os 3,3 V com o console ligado.\n"
    "    Atenção: O próprio manual do PU-23 diverge: 2 A no esquema e 2,3 A na lista de peças.\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12 (2 A no esquema, 2,3 A na LP, código 1-576-384-21); Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada\n"
    "\n"
    "  PS605 [link_protetor] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação CCP2F10 (PU-18); código 1-576-259-21; 0,60 A; malha CTR 3.3V\n"
    "    Alimenta: CTR 3.3V: a alimentação das portas de controle e do cartão. (ligação: a confirmar)\n"
    "    Sintomas: Controle sem resposta (peso 3)\n"
    "    - Meça a continuidade do PS605.\n"
    "    - Meça os 3,3 V na porta de controle com o console ligado.\n"
    "    Atenção: A tabela colada trocava as funções do PS604 e do PS605.\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23): LP pPDF 22, esq. pPDF 12; Manual SCPH-7500 (PU-22) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18) pPDF 39, página escaneada\n"
    "\n"
    "  IC704 [ci_driver] placas: PU-18 - confiança: manual de serviço\n"
    "    marcação BA6392FP-E2\n"
    "    Alimenta: Driver do leitor (foco, tracking, carrinho, spindle). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça a alimentação do IC704 (MOT +8V) com o console ligado.\n"
    "    - Meça as bobinas e o motor do spindle antes de trocar o CI.\n"
    "    Atenção: No PU-18 o IC702 é outro chip (NJM2904M).\n"
    "    Fonte: Manual SCPH-5500 (PU-18) pPDF 68, 69 e 87, página escaneada\n"
    "\n"
    "  IC722 [ci_driver] placas: PU-22, PU-23 - confiança: manual de serviço\n"
    "    marcação BA5977FP-E2\n"
    "    Alimenta: Driver do leitor, alimentado pelo MOT +8V. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça o MOT +8V no IC722 com o console ligado.\n"
    "    - Meça as bobinas e o motor do spindle antes de trocar o CI.\n"
    "    Fonte: Manual SCPH-9000 3ª ed. (PU-23) pPDF 21; manual SCPH-7500 (PU-22) pPDF 19, página escaneada\n"
    "\n"
    "  Unidade óptica KSM-440ADM (PU-18) / KSM-440AEM (PU-22, PU-23) [unidade_optica] placas: PU-18, PU-22, PU-23 - confiança: manual de serviço\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2)\n"
    "    - Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\n"
    "    - Meça o sinal de RF no ponto de teste do manual: 0,95 a 1,35 Vp-p (SCPH-5500) ou 0,90 a 1,35 Vp-p (SCPH-7500/9000).\n"
    "    Atenção: 'KSM-440ACM' e 'BIAS 1,72 V' (da tabela colada) não aparecem nos manuais.\n"
    "    Fonte: Manual SCPH-5500 pPDF 4 e 65 (página escaneada); manual SCPH-9000 3ª ed. pPDF 3\n"
    "\n"
    "  Bobinas da KSM-440 (faixa colada) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,4 a 5,0 Ω\n"
    "    Sintomas: Leitor sem foco (peso 1)\n"
    "    - Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina\n"
    "\n"
    "  IC601 (regulador de 5 V) [regulador] placas: PU-18, PU-22 - confiança: manual de serviço\n"
    "    marcação TA78M05F (TE16L); código 8-759-284-63; 5,0 V; malha AUD +5V, VID +5V, DIG +5V e o Q609\n"
    "    Alimenta: Entrada pelo PS603 (+8V do CN602); saída no AUD/VID/DIG +5V e no regulador do Q609. PU-22: entrada 7,6 V, saída 4,9 V. (ligação: manual de serviço)\n"
    "    Sintomas: Vídeo escuro ou sem cor (peso 2), Leitor sem foco (peso 1), Não liga (peso 1)\n"
    "    - Meça o pino 1 (IN, 7,6 V no esquema do PU-22) e o pino 3 (OUT, 4,9 V) com o console ligado.\n"
    "    - Se a saída estiver baixa, meça as malhas de 5 V contra o terra com o console desligado antes de trocar.\n"
    "    Atenção: Código da lista do PU-18 (-11/-21); a lista do PU-22 não está no material.\n"
    "    Fonte: Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas\n"
    "\n"
    "  Q609 (regulador de 3,5 V do SER +3.5V) [regulador] placas: PU-18, PU-22 - confiança: manual de serviço\n"
    "    marcação 2SB624-BV345; par Q610/Q611 (PU-18) ou Q612 FMW1 (PU-22); código 8-729-141-48; 3,5 V; malha SER +3.5V\n"
    "    Alimenta: Regulador discreto: entrada na saída do IC601, saída SER +3.5V. O destino na placa grande não foi conferido (no PSone o SER +3.5V vai ao CD DSP). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Leitura instável (peso 1)\n"
    "    - Meça o SER +3.5V com o console ligado (PU-22: 3,5 V no coletor, 4,9 V no emissor do Q609).\n"
    "    - Se faltar com a entrada certa, meça o Q609 e o par de controle em teste de diodo, fora do circuito.\n"
    "    Fonte: Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3, página escaneada; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15 e lista de peças pPDF 31, páginas escaneadas\n"
    "\n"
    "  CN602 (conector de 5 pinos do bloco de força) [conector] placas: PU-18, PU-22 - confiança: manual de serviço\n"
    "    código 1-766-278-11; malha +8V (pino 1), GND (2), +3.3V (3), GND (4), RESET (5)\n"
    "    Alimenta: +8V vai a PS601/602/603; +3.3V a PS604/605. No bloco de força o cabo sai pelo CN101 (8V, GND, 3.5V, GND, MOUT). (ligação: manual de serviço)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça o pino 1 (+8V) e o pino 3 (+3.3V) contra o GND com o console ligado.\n"
    "    - Se faltar, meça no CN101 do bloco de força e a continuidade do cabo.\n"
    "    Fonte: Manual SCPH-7500 3ª ed. (PU-22): esquema da placa (4/5) pPDF 3 e bloco de força 1-468-176-11 pPDF 2; Manual SCPH-5500 (PU-18): esquema (4/5) pPDF 15, lista de peças pPDF 30, bloco de força pPDF 18; páginas escaneadas\n"
    "\n"
    "  F001 / F101 (fusível do bloco de força) [fusivel] placas: PU-18, PU-22 - confiança: manual de serviço\n"
    "    marcação 2 A 250 V (1-468-176-11: SCPH-5500/7500); 2 A 125 V (1-468-218-21 e -31: SCPH-5501); 1,6 A 250 V (1-468-219-13: SCPH-5502; 1-468-243-11); malha entrada de rede (CA)\n"
    "    Alimenta: Em série com a entrada de rede, antes do filtro e da ponte. (ligação: manual de serviço)\n"
    "    Sintomas: Não liga (peso 3)\n"
    "    - Meça a continuidade com o cabo fora da tomada e os capacitores descarregados.\n"
    "    - Se abrir, meça o FET de chaveamento e a ponte antes de trocar; use o valor do seu bloco.\n"
    "    Atenção: Lado da rede: tensão perigosa. Blocos 1-468-218-11 e de PU-23 não conferidos.\n"
    "    Fonte: Manual SCPH-5500 (PU-18): esquemas do bloco de força pPDF 18 (1-468-176-11), 20 (1-468-218-21), 22 (1-468-218-31), 24 (1-468-219-13) e 26 (1-468-243-11), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2\n"
    "\n"
    "  SW101 / SW201 (chave POWER no bloco de força) [chave] placas: PU-18, PU-22 - confiança: manual de serviço\n"
    "    Alimenta: Chave dupla que corta os 8 V e os 3,5 V antes do CN101 (SW101 em 1-468-176-11, SW201 em 1-468-218-21). (ligação: manual de serviço)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade dos dois contatos nas duas posições com o cabo fora da tomada.\n"
    "    Fonte: Manual SCPH-5500 (PU-18): bloco de força pPDF 18 (1-468-176-11) e pPDF 20 (1-468-218-21), páginas escaneadas; Manual SCPH-7500 3ª ed.: bloco 1-468-176-11 pPDF 2\n"
    "\n"
    "  S301 (provável chave da tampa) [chave] placas: PU-18 - confiança: manual de serviço\n"
    "    marcação PUSH SWITCH (1KEY); código 1-570-953-21\n"
    "    Alimenta: A lista do PU-18 só diz PUSH SWITCH (1KEY); no PSone o S301 é o CD DOOR OPEN/CLOSE DET. (ligação: a confirmar)\n"
    "    Sintomas: Sensor da tampa/gaveta com falha (peso 3)\n"
    "    - Meça a continuidade da chave apertada e solta com o console desligado.\n"
    "    Fonte: Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 33, página escaneada\n"
    "\n"
    "  CN701 (conector de 4 pinos dos motores do leitor) [conector] placas: PU-18 - confiança: manual de serviço\n"
    "    marcação PIN, CONNECTOR (1.5mm) (SMD) 4P; código 1-573-290-21; malha motores do spindle e do carrinho\n"
    "    Alimenta: Pinos conferidos só no PSone (mesma peça): SL-, SL+, SP+, SP-. (ligação: a confirmar)\n"
    "    Sintomas: Carrinho do leitor lento ou travado (peso 2), Leitura instável (peso 1)\n"
    "    - Meça a resistência de cada motor pelo conector com o console desligado e compare com um leitor bom.\n"
    "    Fonte: Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26\n"
    "\n"
    "  CN702 (conector flat de 16 pinos da unidade óptica) [conector] placas: PU-18 - confiança: manual de serviço\n"
    "    marcação CONNECTOR, FFC/FPC (LIF(NON-ZIF)) 16P; código 1-779-071-21; malha laser, fotodiodos, foco e tracking\n"
    "    Alimenta: Pinos conferidos só no PSone (mesma peça): 13/16 foco, 14/15 tracking. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Leitura instável (peso 2), Leitura com muitas retentativas (peso 1)\n"
    "    - Meça a continuidade das bobinas e de cada via do flat com o console desligado.\n"
    "    Fonte: Manual SCPH-5500 (PU-18 -11/-21): lista de peças pPDF 30, página escaneada; pinagem pelo Manual SCPH-100 5ª ed. (PM-41) pPDF 26\n"
    "\n"
    "== PSone PM-41 (psone_pm41) ==\n"
    "Modelos: SCPH-100, SCPH-101, SCPH-102, SCPH-103\n"
    "Placas: PM-41\n"
    "Fonte: Manual SCPH-100 5ª ed. pPDF 2, 4 e 28 (PM-41 -11 a -71) (confiança: manual de serviço)\n"
    "\n"
    "  PS600 [link_protetor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CCP2E63 (-21 a -61); micro-fusível 2 A (-71); código 1-576-398-21; 2,50 A; malha entrada DC 7,5 V\n"
    "    Alimenta: Perto do DC IN 7.5V nas vistas da placa (pPDF 9 a 12); a ligação não foi conferida no esquema. (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 3)\n"
    "    - Meça a continuidade do PS600 com o console desligado.\n"
    "    - Meça os 7,5 V no jack J001 com a fonte ligada.\n"
    "    - Se o PS600 abrir, meça a entrada contra o terra antes de trocar.\n"
    "    Atenção: Na placa -71 o PS600 é um micro-fusível de 2 A (1-576-415-11). Não existe PS001 no PSone.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31; vistas da placa pPDF 9 a 12\n"
    "\n"
    "  J001 (jack de entrada 7,5 V) [conector] placas: PM-41 - confiança: manual de serviço\n"
    "    7,5 V\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça os 7,5 V no J001 com a fonte ligada e o console desligado.\n"
    "    - Meça a continuidade do pino central até a placa (solda trincada é comum).\n"
    "    Atenção: A tabela colada chamava o jack de CN601.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 30\n"
    "\n"
    "  PS601 [link_protetor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CCP2E20 (micro-fusível na -71); código 1-576-123-21; 0,80 A; malha provável CTR7.5V\n"
    "    Alimenta: A malha CTR7.5V existe (pPDF 6), mas a ligação do PS601 a ela não foi conferida. (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 2)\n"
    "    - Meça a continuidade do PS601.\n"
    "    - Meça a tensão dos motores na porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31\n"
    "\n"
    "  PS603 [link_protetor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CCP2E20; código 1-576-123-21; 0,80 A\n"
    "    Alimenta: Função não conferida (esquema vetorial sem texto); não existe na placa -71. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS603 (placas -11 a -61).\n"
    "    - Siga a trilha até o componente que ele alimenta antes de concluir.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31\n"
    "\n"
    "  PS004 / PS606 [link_protetor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CCP2E20 (micro-fusível na -71); código 1-576-123-21; 0,80 A\n"
    "    Alimenta: Função não conferida (esquema vetorial sem texto). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 1)\n"
    "    - Meça a continuidade do PS004 e do PS606.\n"
    "    - Siga a trilha até o componente que cada um alimenta antes de concluir.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): LP pPDF 31\n"
    "\n"
    "  IC722 [ci_driver] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação BA5947FP-E2\n"
    "    Alimenta: Driver do leitor do PSone. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça a alimentação do IC722 com o console ligado.\n"
    "    - Meça as bobinas e o motor do spindle antes de trocar o CI.\n"
    "    Atenção: A tabela colada dizia BA5977FP (esse é o do PU-22/PU-23).\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41) pPDF 30\n"
    "\n"
    "  S001 (liga/desliga) [chave] placas: PM-41 - confiança: manual de serviço\n"
    "    código 1-762-745-22\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade da chave nas duas posições com o console desligado.\n"
    "    - Troque só se ela não fechar o contato.\n"
    "    Atenção: A tabela colada chamava de SW001/PB6161 (não aparece no manual).\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41) pPDF 32\n"
    "\n"
    "  C550 / C551 [capacitor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação 220 µF 4 V (ELECT CHIP); código 1-126-246-11\n"
    "    Alimenta: Acoplamento do vídeo composto (segundo a tabela colada; não conferido no esquema). (ligação: a confirmar)\n"
    "    Sintomas: Vídeo escuro ou sem cor (peso 3)\n"
    "    - Meça a capacitância e a ESR fora da placa (ou compare com um capacitor bom).\n"
    "    - Troque só os que estiverem fora do valor.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41) pPDF 29\n"
    "\n"
    "  Unidade óptica KSM-440BAM [unidade_optica] placas: PM-41 - confiança: manual de serviço\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2)\n"
    "    - Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\n"
    "    - Meça o RF no ponto de teste do manual.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41) pPDF 3 e 4\n"
    "\n"
    "  Bobinas da KSM-440BAM (faixa colada) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,5 a 5,0 Ω\n"
    "    Sintomas: Leitor sem foco (peso 1)\n"
    "    - Meça as bobinas no conector com o console desligado e compare com uma unidade boa: a faixa veio de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); nenhum manual traz resistência de bobina\n"
    "\n"
    "  PS602 (só na PM-41 -11) [link_protetor] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CCP2E20; código 1-576-123-21; 0,80 A\n"
    "    Alimenta: Um dos links depois do S001 na -11; a carga não foi conferida. (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 1)\n"
    "    - Meça a continuidade do PS602 com o console desligado (só na placa -11).\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquema da -11 pPDF 23\n"
    "\n"
    "  IC601 (regulador de 5 V) [regulador] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação MC78M05CDTRK; código 8-759-391-69; 5,0 V; malha AUD +5V, VID +5V, DIG +5V e a entrada do IC602\n"
    "    Alimenta: Entrada pelo PS603 (-11 a -61; 7,4 V no esquema); saída de 5 V no áudio, vídeo e IC602. (ligação: manual de serviço)\n"
    "    Sintomas: Vídeo escuro ou sem cor (peso 2), Leitor sem foco (peso 1), Não liga (peso 1)\n"
    "    - Meça o pino 1 (VIN, 7,4 V no esquema) e o pino 3 (VOUT, 5 V) com o console ligado.\n"
    "    - Se a entrada faltar, meça o PS603; se a saída estiver baixa, meça as malhas de 5 V contra o terra desligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas de alimentação pPDF 23 (-11), 24 (-21 a -61) e 25 (-71)\n"
    "\n"
    "  IC602 (regulador de 3,5 V do SER +3.5V) [regulador] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação LP2985IM5X-3.5 (placas -11 a -61); código 8-759-598-12; 3,5 V; malha SER +3.5V e AUD +3.5V\n"
    "    Alimenta: Entrada de 5 V do IC601; saída 3,5 V (pino 5) no SER +3.5V, que vai ao IC732 (CD DSP, servo e SPU). Não montado na -71. (ligação: manual de serviço)\n"
    "    Sintomas: Leitor sem foco (peso 2), Leitura instável (peso 1), RAM de som com erro (peso 1)\n"
    "    - Meça a entrada (pinos 1 e 3, 5 V) e a saída (pino 5, 3,5 V) com o console ligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 23 (-11), 24 (-21 a -61) e 26 (servo, entrada do SER +3.5V)\n"
    "\n"
    "  IC607 / IC606 (controle do regulador de 3,3 V) [regulador] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação TL594CPWR (IC607, placas -31 a -71); TL594CD-R2 (IC606, placa -21); código 8-759-680-31; malha DIG +3.3V e CTR 3.3V\n"
    "    Alimenta: Controla o Q602 a partir do PS606; saída DIG +3.3V e CTR 3.3V. Na -11 o papel é do IC603/IC604 (BA00AST-V5, BA00ASFP-E2). (ligação: manual de serviço)\n"
    "    Sintomas: Não liga (peso 3), Controle sem resposta (peso 1), Erro de cálculo (CPU/GTE/VU/FPU) (peso 1), RAM com erro (peso 1)\n"
    "    - Meça o DIG +3.3V e o CTR 3.3V com o console ligado.\n"
    "    - Meça o VCC do IC607 (pino 12) e o PS606 antes de suspeitar do CI.\n"
    "    Atenção: IC606 (-21): 8-759-346-78.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquemas pPDF 24 (-21 a -61) e 25 (-71); bloco pPDF 6\n"
    "\n"
    "  Q602 (transistor do regulador de 3,3 V) [regulador] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação 2SB1424-T100-QR (placas -21 a -71); código 8-729-053-92; malha DIG +3.3V e CTR 3.3V\n"
    "    Alimenta: Transistor de passagem do regulador de 3,3 V: depois do PS606 e do L602, saída por L603. (ligação: manual de serviço)\n"
    "    Sintomas: Não liga (peso 3)\n"
    "    - Meça o emissor (7,4 V no esquema) e o coletor (3,5 V) com o console ligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 31; esquemas pPDF 24 (-21 a -61) e 25 (-71)\n"
    "\n"
    "  IC205 / IC608 (regulador de 2,5 V) [regulador] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação MM1562FFBE (IC205 na -61; IC608 na -71); código 8-759-837-19; 2,5 V; malha DIG 2.5V (+2.5V)\n"
    "    Alimenta: Gera o DIG 2.5V da GPU com SG-RAM (CXD9500Q) nas placas -61 e -71. (ligação: manual de serviço)\n"
    "    Sintomas: Vídeo escuro ou sem cor (peso 2), VRAM com erro (peso 1), Não liga (peso 1)\n"
    "    - Meça o +2.5V na saída e a entrada do regulador com o console ligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; bloco pPDF 6 (-61) e pPDF 7 (-71); esquema da -71 pPDF 25\n"
    "\n"
    "  S301 (chave da tampa do CD) [chave] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação SWITCH, PUSH (1 KEY) (CD DOOR OPEN/CLOSE DET); código 1-771-764-11\n"
    "    Alimenta: Ligada ao Mechacon IC304 como CD DOOR OPEN/CLOSE DET. (ligação: manual de serviço)\n"
    "    Sintomas: Sensor da tampa/gaveta com falha (peso 3)\n"
    "    - Meça a continuidade da chave apertada e solta com o console desligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 32; esquema do Mechacon pPDF 19\n"
    "\n"
    "  CN701 (conector de 4 pinos dos motores do leitor) [conector] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação PIN, CONNECTOR (1.5mm) (SMD) 4P; código 1-573-290-21; malha 1 SL-, 2 SL+, 3 SP+, 4 SP-\n"
    "    Alimenta: Saídas do IC722 (por FB701 a FB704) aos motores do carrinho e do spindle. (ligação: manual de serviço)\n"
    "    Sintomas: Carrinho do leitor lento ou travado (peso 2), Leitura instável (peso 1)\n"
    "    - Meça a resistência do spindle (pinos 3-4) e do carrinho (1-2) com o console desligado e compare com um leitor bom.\n"
    "    Atenção: Servo da -71 não conferido.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26\n"
    "\n"
    "  CN702 (conector flat de 16 pinos da unidade óptica) [conector] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação CONNECTOR, FFC/FPC 16P; código 1-779-071-21; malha 1 LD, 2 VCC, 12 LS, 13 FCS+, 14 TRK+, 15 TRK-, 16 FCS-\n"
    "    Alimenta: Liga a unidade óptica ao IC723, ao Q701 e ao IC722. (ligação: manual de serviço)\n"
    "    Sintomas: Leitor sem foco (peso 2), Leitura instável (peso 2), Leitura com muitas retentativas (peso 1)\n"
    "    - Meça a continuidade do foco (13-16), do tracking (14-15) e de cada via do flat com o console desligado.\n"
    "    Atenção: Servo da -71 não conferido.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; esquema do servo (-11 a -61) pPDF 26\n"
    "\n"
    "  CN101 / CN102 (portas frontais: controle e cartão) [conector] placas: PM-41 - confiança: manual de serviço\n"
    "    marcação TERMINAL BOARD (FRONT), 17 pinos; código 1-694-748-11; malha CTR 3.3V e CTR 7.5V (bloco pPDF 6)\n"
    "    Alimenta: Portas de controle e cartão; recebem CTR 3.3V e CTR 7.5V (diagrama de blocos). (ligação: manual de serviço)\n"
    "    Sintomas: Controle sem resposta (peso 3), Vibração não funciona (peso 1)\n"
    "    - Meça o CTR 3.3V na porta com o console ligado e a continuidade de cada pino com ele desligado.\n"
    "    Fonte: Manual SCPH-100 5ª ed. (PM-41): lista de peças pPDF 30; diagrama de blocos pPDF 6 e 7\n"
    "\n"
    "== PS2 FAT antes do SCPH-50000 (GH-001 a GH-022) (ps2_fat_v1_v8) ==\n"
    "Modelos: SCPH-10000, SCPH-15000, SCPH-18000, SCPH-30000, SCPH-35000, SCPH-37000, SCPH-39000\n"
    "Placas: GH-001, GH-003, GH-004, GH-005, GH-006, GH-007, GH-008, GH-010, GH-012, GH-013, GH-014, GH-015, GH-016, GH-017, GH-018, GH-019, GH-022\n"
    "Fonte: PS2Ident ident.c (chassis A a G por placa); GH-010/012: manual SCPH-30000 6ª ed.; GH-013: manual SCPH-30000/35000 3ª ed. (confiança: comunidade)\n"
    "\n"
    "  F001 [fusivel] placas: GH-010, GH-012 - confiança: manual de serviço\n"
    "    código 1-576-434-21; 5,10 A; malha 12 V do CN401\n"
    "    Alimenta: Entrada do conversor de 1,5 V (IC404, DIG_+1.5V1). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade do F001 com o console desligado e sem a fonte.\n"
    "    - Se abrir, meça a resistência entre a saída do conversor e o terra antes de trocar (curto adiante queima o novo).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 22; esq. pPDF 12\n"
    "\n"
    "  F003 [fusivel] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-576-434-21; 5,10 A; malha 12 V\n"
    "    Alimenta: Entrada do conversor de 5 V (IC409). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade do F003 com o console desligado.\n"
    "    - Se abrir, meça a linha de 5 V contra o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 22, esq. pPDF 12; manual SCPH-30000/35000 3ª ed.: LP pPDF 31\n"
    "\n"
    "  PS007 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha HDD_+5V\n"
    "    Alimenta: Via Q411, gera o HDD_+5V da baia de expansão. (ligação: a confirmar)\n"
    "    Sintomas: Baia de expansão / HD sem resposta (peso 2)\n"
    "    - Meça a continuidade do PS007.\n"
    "    - Meça o HDD_+5V no conector da baia com o console ligado (sem o HD).\n"
    "    Atenção: Nestas placas o PS007 NÃO é a vibração (a tabela colada errava).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31\n"
    "\n"
    "  PS008 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-940-21; 1,20 A; malha SER_+3.5V\n"
    "    Alimenta: Via IC413 (LP2985), gera o SER_+3.5V do servo do leitor. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS008.\n"
    "    - Meça o SER_+3.5V na saída do IC413 com o console ligado.\n"
    "    Atenção: O PS008 NÃO é o USB (o USB é protegido pelos termistores TH002/TH003).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12\n"
    "\n"
    "  PS009 [link_protetor] placas: GH-010, GH-012 - confiança: manual de serviço\n"
    "    código 1-533-915-41; malha CON_+8V\n"
    "    Alimenta: 12 V para o IC414 TA7808F, que gera o CON_+8V das portas de controle (CN302). (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 3)\n"
    "    - Meça a continuidade do PS009.\n"
    "    - Meça o CON_+8V na saída do IC414 com o console ligado.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12 (corrente não indicada no esquema)\n"
    "\n"
    "  PS009 [link_protetor] placas: GH-013 - confiança: manual de serviço\n"
    "    código 1-533-915-41; 0,70 A; malha CON_+8V\n"
    "    Alimenta: Via IC414 TA7808F, gera o CON_+8V. (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 3)\n"
    "    - Meça a continuidade do PS009.\n"
    "    - Meça o CON_+8V na saída do IC414 com o console ligado.\n"
    "    Fonte: Manual SCPH-30000/35000 3ª ed.: LP pPDF 31, esq. pPDF 20\n"
    "\n"
    "  PS010 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha HDD_+12V\n"
    "    Alimenta: Via Q414 (GH-010) / Q412 (GH-013), gera o HDD_+12V. (ligação: a confirmar)\n"
    "    Sintomas: Baia de expansão / HD sem resposta (peso 2)\n"
    "    - Meça a continuidade do PS010.\n"
    "    - Meça o HDD_+12V no conector da baia com o console ligado.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31, esq. pPDF 20\n"
    "\n"
    "  PS012 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-915-41; malha +8.5V da ventoinha\n"
    "    Alimenta: 12 V para o driver da ventoinha IC415/Q415, saída CN403. (ligação: a confirmar)\n"
    "    Sintomas: Ventoinha parada (peso 3)\n"
    "    - Meça a continuidade do PS012.\n"
    "    - Meça a tensão no CN403 com o console ligado e a ventoinha desligada do conector.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23, esq. pPDF 12; 3ª ed.: LP pPDF 31\n"
    "\n"
    "  PS013 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-940-21; 1,20 A; malha 5 V do controle do spindle\n"
    "    Alimenta: 5 V do pino VCC (25) do IC803 BA6664FM. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 2)\n"
    "    - Meça a continuidade do PS013.\n"
    "    - Meça os 5 V no pino 25 do IC803 com o console ligado.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: esq. pPDF 15; 3ª ed.: LP pPDF 31, esq. pPDF 23\n"
    "\n"
    "  PS014 [link_protetor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha 12 V do driver óptico\n"
    "    Alimenta: 12 V do pino POWVCC12 (8) do IC802 BA5815FM. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 3), Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça a continuidade do PS014.\n"
    "    - Se abrir, meça a resistência entre o pino 8 do IC802 e o terra antes de trocar.\n"
    "    - Meça os 12 V no pino 8 do IC802 com o console ligado.\n"
    "    Atenção: Nestas placas o driver óptico NÃO é alimentado pelo PS011/PS013.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: esq. pPDF 15; 3ª ed.: LP pPDF 31, esq. pPDF 23\n"
    "\n"
    "  PS005 [link_protetor] placas: GH-013 - confiança: manual de serviço\n"
    "    código 1-576-398-21; 2,50 A; malha 12 V do CN401\n"
    "    Alimenta: Entrada do conversor de 1,8 V IC404 (núcleo). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade do PS005 com o console desligado.\n"
    "    - Se abrir, meça a saída do conversor de 1,8 V contra o terra antes de trocar.\n"
    "    Atenção: No GH-013 o PS005 NÃO é a ventoinha.\n"
    "    Fonte: Manual SCPH-30000/35000 3ª ed.: LP pPDF 31, esq. pPDF 20\n"
    "\n"
    "  TH002 / TH003 [termistor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    malha USB_+5V1 / USB_+5V2\n"
    "    Alimenta: Protegem o 5 V de cada porta USB. (ligação: a confirmar)\n"
    "    Sintomas: USB sem energia (peso 3)\n"
    "    - Meça os 5 V em cada porta USB com o console ligado.\n"
    "    - Meça a resistência do termistor da porta sem 5 V com o console desligado.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: esq. pPDF 12; 3ª ed.: esq. pPDF 20\n"
    "\n"
    "  TH001 [termistor] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    malha CON_+3.4V / CON_+3.5V\n"
    "    Alimenta: Protege o 3,4/3,5 V dos controles e do cartão. (ligação: a confirmar)\n"
    "    Sintomas: Controle sem resposta (peso 2)\n"
    "    - Meça o 3,5 V no pino de alimentação da porta de controle com o console ligado.\n"
    "    - Meça a resistência do TH001 com o console desligado.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: esq. pPDF 12; 3ª ed.: esq. pPDF 20\n"
    "\n"
    "  IC802 [ci_driver] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    marcação BA5815FM-E2\n"
    "    Alimenta: Driver do foco/tracking/carrinho (no esquema, 'TILT DRIVER'). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça os 12 V no pino 8 (POWVCC12) com o console ligado.\n"
    "    - Meça a resistência das bobinas da unidade óptica no conector antes de trocar o CI (bobina em curto queima o CI novo).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23; 3ª ed.: LP pPDF 31\n"
    "\n"
    "  IC803 [ci_driver] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    marcação BA6664FM-E2\n"
    "    Alimenta: Controle do motor que gira o disco (spindle). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 1), Leitura com muitas retentativas (peso 1)\n"
    "    - Meça os 5 V no pino 25 com o console ligado.\n"
    "    - Verifique se o disco gira; meça o motor do spindle antes de trocar o CI.\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: LP pPDF 23; 3ª ed.: LP pPDF 31\n"
    "\n"
    "  Unidade óptica KHS-400B [unidade_optica] placas: GH-010, GH-012, GH-013 - confiança: manual de serviço\n"
    "    código 8-820-141-10\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 1)\n"
    "    - Meça (com o leitor de teste e o disco de teste) as leituras antes e depois de limpar a lente.\n"
    "    - Meça a resistência das bobinas de foco e tracking no conector; a faixa aceitável NÃO está nos manuais (comunidade/a confirmar).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: pPDF 5; 3ª ed.: pPDF 10\n"
    "\n"
    "  Bobinas da KHS-400B/C (faixa colada) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,8 a 5,2 Ω\n"
    "    Sintomas: Leitor sem foco (peso 1)\n"
    "    - Meça a resistência das bobinas no conector da unidade com o console desligado.\n"
    "    - Compare com uma unidade boa do mesmo modelo: a faixa abaixo veio de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026), sem fonte; nenhum manual traz resistência de bobina\n"
    "\n"
    "  BT101 [bateria] placas: GH-010, GH-012, GH-013, GH-023, GH-026 - confiança: manual de serviço\n"
    "    marcação CR2032 (lítio); código 1-528-174-41 (a bateria) / 1-756-076-21 (o suporte BT101); malha a reserva do relógio (Timer backup power)\n"
    "    Alimenta: A bateria CR2032 no suporte BT101 mantém o relógio com o console desligado. (ligação: manual de serviço)\n"
    "    Sintomas: Não guarda a data e a hora (peso 3), Relógio parado ou com data impossível (peso 2)\n"
    "    - Meça a tensão da CR2032 no BT101 com o console desligado e fora da tomada.\n"
    "    - Compare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma CR2032.\n"
    "    - Com a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do BT101 até o resto do circuito (contatos do suporte, procurando oxidação).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: pPDF 2 ('CR2032 lithium battery onboard ... as Timer backup power') e pPDF 25 (BT101 1-756-076-21); SCPH-35000 GH-013 3ª ed.: pPDF 2, 14 e 35; SCPH-50000 GH-023 2ª ed.: pPDF 18 e 20; SCPH-50000 GH-026 2ª ed.: pPDF 19\n"
    "\n"
    "== PS2 FAT SCPH-50000 (GH-023, GH-026, GH-029) (ps2_fat_v9_v10) ==\n"
    "Modelos: SCPH-50000, SCPH-50001, SCPH-50002, SCPH-50003, SCPH-50004\n"
    "Placas: GH-023, GH-026, GH-029\n"
    "Fonte: manual SCPH-50000 2ª ed. H-chassis (GH-023) e I-chassis (GH-026); GH-029 só pelo PS2Ident ident.c (confiança: manual de serviço)\n"
    "\n"
    "  Bobinas da KHS-400B/C (faixa colada) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,8 a 5,2 Ω\n"
    "    Sintomas: Leitor sem foco (peso 1)\n"
    "    - Meça a resistência das bobinas no conector da unidade com o console desligado.\n"
    "    - Compare com uma unidade boa do mesmo modelo: a faixa abaixo veio de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026), sem fonte; nenhum manual traz resistência de bobina\n"
    "\n"
    "  PS005 [fusivel] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-586-21; 0,70 A; malha +8.5V da ventoinha\n"
    "    Alimenta: Driver da ventoinha IC415/Q415, CN403. (ligação: a confirmar)\n"
    "    Sintomas: Ventoinha parada (peso 3)\n"
    "    - Meça a continuidade do PS005.\n"
    "    - Meça a tensão no CN403 com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 8; I (GH-026): LP pPDF 23\n"
    "\n"
    "  PS007 [fusivel] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-586-21; 0,70 A; malha CON_+8V\n"
    "    Alimenta: IC414 (regulador), gera o CON_+8V das portas de controle. No GH-026 o destino está fora da área visível do esquema. (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 3)\n"
    "    - Meça a continuidade do PS007.\n"
    "    - Meça o CON_+8V no pino de alimentação dos motores da porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 8\n"
    "\n"
    "  PS008 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-282-21; 1,20 A; malha SER_+3.5V\n"
    "    Alimenta: IC413, gera o SER_+3.5V do servo. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS008.\n"
    "    - Meça o SER_+3.5V com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23\n"
    "\n"
    "  PS009 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha HDD_+5V\n"
    "    Alimenta: Q411, gera o HDD_+5V (GH-026: destino cortado no PDF). (ligação: a confirmar)\n"
    "    Sintomas: Baia de expansão / HD sem resposta (peso 2)\n"
    "    - Meça a continuidade do PS009.\n"
    "    - Meça o HDD_+5V no conector da baia com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23\n"
    "\n"
    "  PS010 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha HDD_+12V\n"
    "    Alimenta: Q412, gera o HDD_+12V (GH-026: destino cortado no PDF). (ligação: a confirmar)\n"
    "    Sintomas: Baia de expansão / HD sem resposta (peso 2)\n"
    "    - Meça a continuidade do PS010.\n"
    "    - Meça o HDD_+12V no conector da baia com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23\n"
    "\n"
    "  PS011 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha alimentação de motor do LA6508\n"
    "    Alimenta: Alimentação de motor do IC802 LA6508. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 3), Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2)\n"
    "    - Meça a continuidade do PS011.\n"
    "    - Se abrir, meça a resistência entre os pinos de alimentação de motor do IC802 e o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 11; I (GH-026): esq. pPDF 11\n"
    "\n"
    "  PS012 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-282-21; 1,20 A; malha driver do spindle\n"
    "    Alimenta: Área do IC803 LB11971 (driver do spindle). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 2)\n"
    "    - Meça a continuidade do PS012.\n"
    "    - Verifique se o disco gira com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): esq. pPDF 11\n"
    "\n"
    "  PS013 [fusivel] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-519-21; 0,40 A; malha SERV_+5V\n"
    "    Alimenta: Banco de resistores até a entrada do IC807 78M05 (5 V do servo). NÃO alimenta o driver. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS013.\n"
    "    - Meça os 5 V na saída do IC807 com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23, esq. pPDF 11\n"
    "\n"
    "  PS014 [link_protetor] placas: GH-023 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha CON_+3.4V\n"
    "    Alimenta: IC417, gera o CON_+3.4V dos controles e do cartão. (ligação: a confirmar)\n"
    "    Sintomas: Controle sem resposta (peso 3)\n"
    "    - Meça a continuidade do PS014.\n"
    "    - Meça o 3,4 V na porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23\n"
    "\n"
    "  PS015 [link_protetor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 1-576-677-21; 4,00 A; malha conversor de 5,13 V\n"
    "    Alimenta: Conversor de 5 V (Q417/IC409). (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade do PS015 com o console desligado.\n"
    "    - Se abrir, meça a linha de 5 V contra o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23\n"
    "\n"
    "  TH002 / TH003 [termistor] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    malha USB_+5V1 / USB_+5V2\n"
    "    Alimenta: Protegem o 5 V de cada porta USB. (ligação: a confirmar)\n"
    "    Sintomas: USB sem energia (peso 3)\n"
    "    - Meça os 5 V em cada porta USB com o console ligado.\n"
    "    - Meça a resistência do termistor da porta sem 5 V com o console desligado.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): esq. pPDF 8\n"
    "\n"
    "  IC802 [ci_driver] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    marcação LA6508H-TLM-E\n"
    "    Alimenta: Driver de motor (carrinho, gaveta, foco, tracking). Pino 17 = VM1, 13 = VM2, 16 = MUTE (esq. GH-026 pPDF 11). (ligação: manual de serviço)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2), Leitor sem energia (peso 1)\n"
    "    - Meça a alimentação nos pinos VM1 (17) e VM2 (13) com o console ligado.\n"
    "    - Meça a resistência das bobinas da unidade óptica antes de trocar o CI (bobina em curto queima o CI novo).\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23, esq. pPDF 11\n"
    "\n"
    "  IC802 LA6508 (troca + 'Romeo Mod', colado) [ci_driver] placas: GH-023, GH-026 - confiança: a confirmar\n"
    "    Sintomas: Leitor sem foco (peso 1)\n"
    "    - Meça as bobinas antes de qualquer troca.\n"
    "    - A modificação no pino 17 e o limite de 4 Ω vieram de uma tabela sem fonte: nenhum manual cita; não execute sem uma fonte técnica confiável.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); HSOP-36, '< 4 Ω' e 'Romeo Mod' não constam dos manuais\n"
    "\n"
    "  IC803 [ci_driver] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    marcação LB11971H-TLM-E\n"
    "    Alimenta: Driver do motor do spindle. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 1), Leitura com muitas retentativas (peso 1)\n"
    "    - Meça a alimentação do IC803 (via PS012) com o console ligado.\n"
    "    - Verifique se o disco gira; meça o motor do spindle antes de trocar o CI.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): LP pPDF 23; I (GH-026): LP pPDF 23\n"
    "\n"
    "  Unidade óptica KHS-400C (pickup SF-HD7/8/9/10) [unidade_optica] placas: GH-023, GH-026 - confiança: manual de serviço\n"
    "    código 8-820-151-18\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 1)\n"
    "    - Meça as leituras antes e depois de limpar a lente (o próprio teste da bancada).\n"
    "    - Meça a resistência das bobinas no conector; a faixa aceitável NÃO está nos manuais.\n"
    "    Fonte: Manual SCPH-50000 H (GH-023): pPDF 19; I (GH-026): pPDF 17\n"
    "\n"
    "  BT101 [bateria] placas: GH-010, GH-012, GH-013, GH-023, GH-026 - confiança: manual de serviço\n"
    "    marcação CR2032 (lítio); código 1-528-174-41 (a bateria) / 1-756-076-21 (o suporte BT101); malha a reserva do relógio (Timer backup power)\n"
    "    Alimenta: A bateria CR2032 no suporte BT101 mantém o relógio com o console desligado. (ligação: manual de serviço)\n"
    "    Sintomas: Não guarda a data e a hora (peso 3), Relógio parado ou com data impossível (peso 2)\n"
    "    - Meça a tensão da CR2032 no BT101 com o console desligado e fora da tomada.\n"
    "    - Compare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma CR2032.\n"
    "    - Com a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do BT101 até o resto do circuito (contatos do suporte, procurando oxidação).\n"
    "    Fonte: Manual SCPH-30000 6ª ed.: pPDF 2 ('CR2032 lithium battery onboard ... as Timer backup power') e pPDF 25 (BT101 1-756-076-21); SCPH-35000 GH-013 3ª ed.: pPDF 2, 14 e 35; SCPH-50000 GH-023 2ª ed.: pPDF 18 e 20; SCPH-50000 GH-026 2ª ed.: pPDF 19\n"
    "\n"
    "== PS2 Slim SCPH-70000 a 77000 (GH-032 a GH-052) (ps2_slim_7000x) ==\n"
    "Modelos: SCPH-70000, SCPH-70001, SCPH-70002, SCPH-70003, SCPH-70004, SCPH-75000, SCPH-75001, SCPH-77000, SCPH-77001\n"
    "Placas: GH-032, GH-035, GH-037, GH-040, GH-041, GH-051, GH-052\n"
    "Fonte: manual SCPH-70000 1ª ed. (GH-035); o resto pelo PS2Ident ident.c (chassis K, L e M) (confiança: comunidade)\n"
    "\n"
    "  F0001 [fusivel] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-576-438-21; 6,30 A; malha entrada DC (J4000)\n"
    "    Alimenta: Entrada DC vinda da fonte. (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 3)\n"
    "    - Meça a continuidade do F0001 com o console desligado.\n"
    "    - Se abrir, meça a resistência da entrada contra o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-70000 1ª ed. (GH-035): LP pPDF 23, esq. pPDF 7\n"
    "\n"
    "  PS0005 [fusivel] placas: GH-035 - confiança: a confirmar\n"
    "    código 9-886-100-39; malha +8.5V da ventoinha (CN4562)\n"
    "    Alimenta: FB4001 até o CN4562 (+8.5V / GND / PWM). (ligação: a confirmar)\n"
    "    Sintomas: Ventoinha parada (peso 3)\n"
    "    - Meça a continuidade do PS0005.\n"
    "    - Meça os 8,5 V no CN4562 com o console ligado.\n"
    "    Atenção: O próprio manual diverge na corrente (1,25 A no esquema, 1,6 A na lista de peças).\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23 (TF16SN1.60T, 1,6 A) × esq. pPDF 7 (1,25 A)\n"
    "\n"
    "  PS0007 [fusivel] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-576-586-21; 0,70 A; malha CON_+8V\n"
    "    Alimenta: CON_+8V, tirado do +8,5 V comutado por Q4562. (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 3)\n"
    "    - Meça a continuidade do PS0007.\n"
    "    - Meça o CON_+8V na porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7\n"
    "\n"
    "  PS0011 [link_protetor] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-576-398-21; 2,50 A; malha alimentação do driver RS2004FS\n"
    "    Alimenta: Linha que segue para a região do IC7201 RS2004FS (VM1 = pino 32, VM2 = pino 24); ligação ao pino não confirmada traço a traço. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem energia (peso 3), Leitor sem foco (peso 2)\n"
    "    - Meça a continuidade do PS0011.\n"
    "    - Se abrir, meça os pinos VM1/VM2 do IC7201 contra o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10\n"
    "\n"
    "  PS0013 [fusivel] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-576-519-21; 0,40 A; malha 5 V do servo\n"
    "    Alimenta: +8.5V até a entrada do IC7001 78M05 (NÃO alimenta o driver). (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade do PS0013.\n"
    "    - Meça os 5 V na saída do IC7001 com o console ligado.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10\n"
    "\n"
    "  PS0014 [link_protetor] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-533-282-21; 2,00 A; malha CON_+3.4V\n"
    "    Alimenta: IC4300 NCP631, gera o CON_+3.4V (não é a ventoinha). (ligação: a confirmar)\n"
    "    Sintomas: Controle sem resposta (peso 3)\n"
    "    - Meça a continuidade do PS0014.\n"
    "    - Meça o 3,4 V na porta de controle com o console ligado.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7\n"
    "\n"
    "  PS0015 [link_protetor] placas: GH-035 - confiança: manual de serviço\n"
    "    código 1-576-677-21; 4,00 A; malha conversor de 5,13 V\n"
    "    Alimenta: Conversor de 5,13 V. (ligação: a confirmar)\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a continuidade do PS0015 com o console desligado.\n"
    "    - Se abrir, meça a linha de 5 V contra o terra antes de trocar.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23 (alternativa CCP2E100)\n"
    "\n"
    "  PS0017 [fusivel] placas: GH-035 - confiança: manual de serviço\n"
    "    código 9-886-100-38; 2,50 A; malha +8.5V comutado\n"
    "    Alimenta: Q4562 (comutado por SW8.5), alimenta o +8.5V e o CON_+8V. (ligação: a confirmar)\n"
    "    Sintomas: Vibração não funciona (peso 2), Ventoinha parada (peso 1)\n"
    "    - Meça a continuidade do PS0017.\n"
    "    - Meça o +8,5 V comutado com o console ligado.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 7\n"
    "\n"
    "  TH4001 / TH4002 [termistor] placas: GH-035 - confiança: manual de serviço\n"
    "    marcação miniSMDC100F; malha USB_+5V1 / USB_+5V2\n"
    "    Alimenta: Protegem o 5 V de cada porta USB. (ligação: a confirmar)\n"
    "    Sintomas: USB sem energia (peso 3)\n"
    "    - Meça os 5 V em cada porta USB com o console ligado.\n"
    "    - Meça a resistência do termistor da porta sem 5 V com o console desligado.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 26, esq. pPDF 7\n"
    "\n"
    "  IC7201 [ci_driver] placas: GH-035 - confiança: manual de serviço\n"
    "    marcação RS2004FS-E2\n"
    "    Alimenta: Driver único do leitor: spindle e atuadores. (ligação: a confirmar)\n"
    "    Sintomas: Leitor sem foco (peso 2), Carrinho do leitor lento ou travado (peso 2), Leitor sem energia (peso 2)\n"
    "    - Meça a alimentação nos pinos VM1 (32) e VM2 (24) com o console ligado.\n"
    "    - Meça as bobinas da unidade óptica antes de trocar o CI.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: LP pPDF 23, esq. pPDF 10\n"
    "\n"
    "  S7301 (OPEN_SW) e S4552 (OPEN_DETECT) [chave] placas: GH-035 - confiança: manual de serviço\n"
    "    marcação S7301 MPU11190MLBA\n"
    "    Alimenta: Chaves que detectam a tampa aberta. (ligação: a confirmar)\n"
    "    Sintomas: Sensor da tampa/gaveta com falha (peso 3), Leitor sem energia (peso 1)\n"
    "    - Meça a continuidade de cada chave com a tampa aberta e fechada (console desligado).\n"
    "    - Limpe ou troque só a chave que não muda de estado.\n"
    "    Atenção: SW301/SW302 (da tabela colada) não existem no GH-035.\n"
    "    Fonte: Manual SCPH-70000 1ª ed.: esq. pPDF 10 e 13, LP pPDF 26\n"
    "\n"
    "  Unidade óptica do Slim (PVR-802W / KHS-430A, colado) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,7 a 5,2 Ω\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2)\n"
    "    - Meça as leituras antes e depois de limpar a lente.\n"
    "    - Meça as bobinas e compare com uma unidade boa: modelo e faixa vieram de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); o manual do GH-035 só traz 'TRAVERSE SANKYO/MITSUMI' (pPDF 16), sem modelo de pickup\n"
    "\n"
    "  Bateria do relógio (Slim) [bateria] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Não guarda a data e a hora (peso 3), Relógio parado ou com data impossível (peso 2)\n"
    "    - Meça a tensão da bateria do relógio com o console desligado e fora da tomada.\n"
    "    - Compare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma do mesmo tipo.\n"
    "    - Com a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do caminho dela (trilha e contatos, procurando oxidação).\n"
    "    Atenção: No SCPH-90006 do usuário o console não guarda data nem hora: o caso de teste desta sonda.\n"
    "    Fonte: o manual do SCPH-70000 (GH-035) do projeto não traz bateria na lista de peças nem no esquema (procurado em 13/11); as 9000x não têm manual no projeto. O lugar, o designador e o tipo: conferir na placa (o SCPH-90006 do usuário, regra 24)\n"
    "\n"
    "== PS2 Slim SCPH-79000 e 90000 (GH-061 a GH-072) (ps2_slim_9000x) ==\n"
    "Modelos: SCPH-79000, SCPH-79001, SCPH-90000, SCPH-90001, SCPH-90006, SCPH-90010\n"
    "Placas: GH-061, GH-062, GH-070, GH-071, GH-072\n"
    "Fonte: PS2Ident ident.c (chassis N, P e R); sem manual de serviço no material; o SCPH-90006 pela etiqueta do console de teste do usuário (13/11/2026) (confiança: comunidade)\n"
    "\n"
    "  Unidade óptica do Slim (PVR-802W / KHS-430A, colado) [unidade_optica] placas: todas - confiança: a confirmar\n"
    "    bobina 4,7 a 5,2 Ω\n"
    "    Sintomas: Leitura com muitas retentativas (peso 3), Leitura instável (peso 3), Leitor sem foco (peso 2)\n"
    "    - Meça as leituras antes e depois de limpar a lente.\n"
    "    - Meça as bobinas e compare com uma unidade boa: modelo e faixa vieram de uma tabela sem fonte.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); o manual do GH-035 só traz 'TRAVERSE SANKYO/MITSUMI' (pPDF 16), sem modelo de pickup\n"
    "\n"
    "  Fusível de entrada do SCPH-9000x (colado) [fusivel] placas: todas - confiança: a confirmar\n"
    "    7,5 V\n"
    "    Sintomas: Não liga (peso 2)\n"
    "    - Meça a tensão da fonte e a continuidade do fusível de entrada com o console desligado.\n"
    "    - Sem manual destas placas: confirme o designador na serigrafia.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026); sem manual do SCPH-9000x no material\n"
    "\n"
    "  Fusível da ventoinha do SCPH-9000x (colado) [fusivel] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Ventoinha parada (peso 2)\n"
    "    - Meça a tensão no conector da ventoinha com o console ligado.\n"
    "    - Sem manual destas placas: confirme o designador na serigrafia.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026)\n"
    "\n"
    "  Linha de 8 V dos controles do SCPH-9000x (colado) [fusivel] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Vibração não funciona (peso 2)\n"
    "    - Meça a tensão dos motores na porta de controle com o console ligado.\n"
    "    - Sem manual destas placas: confirme o designador na serigrafia.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026)\n"
    "\n"
    "  Driver do leitor do SCPH-9000x (colado) [ci_driver] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Leitor sem foco (peso 1), Leitor sem energia (peso 1)\n"
    "    - Meça a alimentação do driver do leitor com o console ligado.\n"
    "    - Sem manual destas placas: confirme o CI na serigrafia.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026)\n"
    "\n"
    "  Proteção do USB do SCPH-9000x (colado) [termistor] placas: todas - confiança: a confirmar\n"
    "    Sintomas: USB sem energia (peso 2)\n"
    "    - Meça os 5 V em cada porta USB com o console ligado.\n"
    "    - Sem manual destas placas: confirme o componente na serigrafia (nos modelos com manual é um termistor).\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026)\n"
    "\n"
    "  Chaves da tampa do SCPH-9000x (colado) [chave] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Sensor da tampa/gaveta com falha (peso 2)\n"
    "    - Meça a continuidade das chaves da tampa aberta e fechada.\n"
    "    - Sem manual destas placas: confirme as chaves na serigrafia.\n"
    "    Fonte: tabela colada pelo usuário (13/11/2026)\n"
    "\n"
    "  Bateria do relógio (Slim) [bateria] placas: todas - confiança: a confirmar\n"
    "    Sintomas: Não guarda a data e a hora (peso 3), Relógio parado ou com data impossível (peso 2)\n"
    "    - Meça a tensão da bateria do relógio com o console desligado e fora da tomada.\n"
    "    - Compare com a tensão nominal impressa na própria bateria; abaixo dela, troque por uma do mesmo tipo.\n"
    "    - Com a bateria boa e o relógio ainda perdendo a hora, meça a continuidade do caminho dela (trilha e contatos, procurando oxidação).\n"
    "    Atenção: No SCPH-90006 do usuário o console não guarda data nem hora: o caso de teste desta sonda.\n"
    "    Fonte: o manual do SCPH-70000 (GH-035) do projeto não traz bateria na lista de peças nem no esquema (procurado em 13/11); as 9000x não têm manual no projeto. O lugar, o designador e o tipo: conferir na placa (o SCPH-90006 do usuário, regra 24)\n"
    "\n"
    "== Identificação do PS2 pelo Mechacon ==\n"
    "  Mechacon 5.x: SCPH-50000 (chassi H/I/J; GH-023, GH-026, GH-029) -> PS2 FAT SCPH-50000 (GH-023, GH-026, GH-029) (confiança: comunidade; PS2Ident ident.c (github.com/AKuHAK/PS2Ident))\n"
    "  Mechacon 6.0 a 6.5: SCPH-70000 (chassi K; GH-032, GH-035) -> PS2 Slim SCPH-70000 a 77000 (GH-032 a GH-052) (confiança: comunidade; PS2Ident ident.c)\n"
    "  Mechacon 6.6 e 6.7: SCPH-75000 (chassi L; GH-037, GH-040, GH-041) -> PS2 Slim SCPH-70000 a 77000 (GH-032 a GH-052) (confiança: comunidade; PS2Ident ident.c)\n"
    "  Mechacon 6.10 e 6.11: SCPH-77000 (chassi M; GH-051, GH-052) -> PS2 Slim SCPH-70000 a 77000 (GH-032 a GH-052) (confiança: comunidade; PS2Ident ident.c)\n"
    "  Mechacon 6.x acima de 6.11: SCPH-79000/90000 (chassi N/P/R; o PS2Ident decide pelo ModelID) -> PS2 Slim SCPH-79000 e 90000 (GH-061 a GH-072) (confiança: comunidade; PS2Ident ident.c (separa N, P e R pelo ModelID e pelo ROMVER))\n"
    "  Mechacon até 4.x: FAT anterior ao SCPH-50000 (chassi A a G) -> PS2 FAT antes do SCPH-50000 (GH-001 a GH-022) (confiança: a confirmar; PS2Ident ident.c (os chassis A a G são decididos pela placa, não pelo Mechacon): regra por exclusão)\n"
    "\n"
    "== Glossário ==\n"
    "  jitter: variação do tempo de leitura\n"
    "  sled: carrinho do leitor (leva a lente do centro à borda do disco)\n"
    "  focus lock: foco travado (a lente achou a superfície do disco)\n"
    "  spindle: motor que gira o disco\n"
    "  seek: busca (o carrinho vai até um setor distante)\n"
    "  tracking: acompanhamento da trilha (a lente segue a espiral do disco)\n"
    "  pickup: unidade óptica / leitor (o conjunto lente + laser)\n"
    "  LBA: endereço do setor no disco (bloco lógico)\n"
    "  CRC32: soma de conferência de 32 bits (dois blocos iguais dão o mesmo CRC)\n"
    "  March C-: teste de memória que escreve e lê padrões subindo e descendo pelos endereços\n"
    "  scratchpad: memória rápida de 16 KB dentro do EE (1 KB no PS1)\n"
    "  RDRAM: a memória principal de 32 MB do PS2\n"
    "  GS: o processador gráfico do PS2 (4 MB de memória de vídeo)\n"
    "  VU0 / VU1: as unidades vetoriais do PS2 (contas de 3D)\n"
    "  Mechacon: o microcontrolador do leitor do PS2 (versão diz a família do console)\n"
    "  NVM: a memória não volátil do Mechacon (configuração do console; a bancada só lê)\n"
    "  DEV9: a baia de expansão do PS2 (rede e HD)\n"
    "  IC LINK / RINK: link protetor: um fusível pequeno com corrente nominal\n"
    "  termistor: proteção que aumenta a resistência quando esquenta (volta sozinha)\n"
    "  ROMVER: a versão da BIOS gravada na ROM (versão, região, data)\n"
    "  OPL: Open PS2 Loader (carregador de jogos e de apps pelo pendrive, HD ou rede)\n"
    "\n";
