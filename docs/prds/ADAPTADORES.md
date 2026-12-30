# Os adaptadores dos ambientes (PRDS11, 28/11/2026)

Onde o PRDS roda no PS2 e onde não roda. A declaração que as ferramentas leem é `tools/prds/adaptadores.json` (as
capacidades são as do `PROTOCOLO_V1.md`); o teste `tools/verify/tests/test_prds_adaptadores.py` reprova o adaptador sem
a classe, sem a evidência, UNSUPPORTED sem o motivo ou SUPPORTED no console antes de rodar nele.

**A verdade técnica:** o PRDS só roda dentro de um ELF nosso (a Central, o jogo da engine). Quando a BIOS abre o Browser
ou a Configuração do Sistema, o `ExecPS2` tira o nosso código da memória do EE. Ficar por perto pediria um módulo
residente no IOP ou um remendo do núcleo do EE, que mexe no que a BIOS carrega: não foi tentado (a regra da bancada: nada
que grave a NVM nem a ROM). Esses dois ficam UNSUPPORTED.

| Ambiente | PCSX2 | SCPH-90006 | O que falta |
|---|---|---|---|
| A Central pelo OPL | SUPPORTED | PARTIAL | a rede no aparelho (o roteiro da `CENTRAL_PRDS.md`) |
| O jogo da engine aberto pela Central | SUPPORTED | NOT TESTED | o mesmo roteiro, passo 7 |
| O jogo com o agente (o PRDS10) | NOT TESTED | NOT TESTED | ligar o SDK na engine (a sessão principal) |
| Um homebrew de outra pessoa | NOT TESTED | NOT TESTED | abre sem telemetria |
| Um jogo comercial | UNSUPPORTED | UNSUPPORTED | fora do escopo (é o OPL pelo SMB) |
| O Browser da BIOS | UNSUPPORTED | UNSUPPORTED | sem código residente |
| A Configuração do Sistema | UNSUPPORTED | UNSUPPORTED | o mesmo |
| O Memory Card (só ler a lista) | NOT TESTED | NOT TESTED | a Central manda `PRDS:MC` (o slot 1 e as pastas da raiz, só leitura, 04/12); falta rodar o gate `central` e o console |

**Espera o usuário:** o roteiro da Central no SCPH-90006 muda as classes do console.
