# Economia de tokens (regra 32, 28/11/2026)

Vale para toda sessão e subagente. O cofre é `<TEMP_DIR>\context_vault` (o `.claude_vault` do protocolo, no D: pela regra 28).

## Resposta
- Sem saudação, sem "Entendido", sem narrar o que vai fazer, sem resumo repetido. Tópicos curtos.
- Código: aplicar pela ferramenta e reportar `arquivo:linhas` + 1 linha. Nunca o arquivo no chat.
- Pedido novo do usuário que mexe em mais de 3 arquivos ou é refatoração grande: plano de 3 a 5 linhas antes de varrer o repositório. Item já aprovado na fila segue sem esperar (memória "fila: seguir sem perguntar").
- Correção que falhou 2 vezes seguidas: parar, hipótese em 2 linhas, pedir direção.
- Fim de etapa ou 3+ ciclos de depuração: terminar com `[Sugestão: rodar /compact ou /clear]`.

## Leitura
- Grep (nomes ou números de linha) antes do Read; Read sempre com `offset`/`limit`, 60 a 100 linhas.
- Não reler o que foi editado nos últimos 5 turnos, salvo erro de compilação apontando a divergência.
- Nunca ler: lockfiles, `*.min.js`, `*.map`, `node_modules`, `build`, `bin`, `obj`, `.git`, dumps, CSV grande, binários.

## Edição
- `Edit` no trecho; `Write` só para arquivo novo. Juntar as edições do mesmo arquivo em poucas chamadas.

## Terminal (filtrar na fonte)
- Build e teste: `cmd > D:/PSX_TEMP/context_vault/last_cmd.log 2>&1; RC=$?; echo "EXIT:$RC"; [ $RC -ne 0 ] && grep -iE "error|fail|fatal|exception|undefined" D:/PSX_TEMP/context_vault/last_cmd.log | tail -n 30`
- PowerShell: `cmd *> <TEMP_DIR>\context_vault\last_cmd.log; "EXIT:$LASTEXITCODE"; if ($LASTEXITCODE -ne 0) { Select-String -Path <TEMP_DIR>\context_vault\last_cmd.log -Pattern "error|fail|fatal|exception" | Select-Object -Last 30 }`
- Git: só `git status -s`, `git diff --stat`, `git diff --unified=1 <arq>`, `git log -n 3 --oneline`.
- JSON e logs: `head`/`tail -n 25`, `sed -n 'a,bp'`, `jq -c 'keys'`, `jq -c '.[0:2]'`. Nunca `cat`/`Get-Content` sem limite.
- Pastas: `find . -maxdepth 2 -not -path '*/.*'`; nunca `ls -R`.
- Instalação: `--quiet`/`-q`/`--no-progress`.

## Cofre
- O protocolo genérico (em inglês, para todo repositório) está em `~/.claude/CLAUDE.md`; este arquivo é o do projeto.
- Saída acima de 35 linhas vai para o cofre; no chat: status (OK/ERRO + código), 3 linhas de causa ou número, o caminho.
- Marco concluído: 5 linhas em `<TEMP_DIR>\context_vault\handoff.md` (ou `state_<sessão>.md`) e o aviso `[MARCO: nova sessão ou /clear, depois /retomar-estado]`.

## Subagentes e sessões
- Varredura de vários arquivos ou log grande: subagente que devolve no máximo 10 linhas, com caminhos e números de linha.
- Sessão filha: não termina o turno só para dizer "esperando a trava"; relatório final de até 3 linhas.
