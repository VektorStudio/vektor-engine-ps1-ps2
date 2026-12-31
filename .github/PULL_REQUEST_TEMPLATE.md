## Resumo das alterações
Descreva o que foi feito e qual problema/issue resolve.

## Provas reais de verificação
Cole abaixo os comandos executados e o resultado real (lembrando: `SKIP` não é aprovação):
- [ ] `dotnet build Ps1EngineStudio.sln -c Release` (0 erros, 0 avisos)
- [ ] Testes automatizados relevantes (`dotnet test` / `python tools/verify/verify.py`)
- [ ] Validação em emulador ou console físico (quando aplicável)

## Checklist obrigatório
- [ ] **Licença:** concordo em contribuir sob **GNU GPL v3.0** (`LICENSE`).
- [ ] **PS1:** sem `float`/`double` e sem `malloc` no laço do jogo (quando aplicável).
- [ ] **PS2:** respeita modo entrega (`PS2_ENTREGA`) e limites de VRAM do GS (quando aplicável).
- [ ] **Segurança e higiene:** sem `.pdf`, sem BIOS (`bios/`, `*.BIN`, `SCPH*`), sem `.exe`/`.dll`/`.apk`, sem `local.properties`, sem caminhos pessoais (`<USER_HOME>`) e sem IPs/tokens reais.
