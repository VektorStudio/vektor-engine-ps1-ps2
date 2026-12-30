# Política de Segurança — Vektor Engine (PS1 & PS2)

## Como reportar uma vulnerabilidade
Se você encontrar uma falha de segurança, exposição acidental de dados sensíveis ou bug crítico de rede/parsing neste repositório:
- **Não** abra uma Issue pública contendo dados privados ou exploits ativos.
- Use o recurso **Security Advisories** do GitHub (*Security → Advisories → Report a vulnerability*) ou entre em contato pelos canais oficiais em [https://vektorstudios.blogspot.com/](https://vektorstudios.blogspot.com/).

## Arquitetura de rede local (Wi-Fi / cabo / OTA)
- O envio de capturas e atualizações OTA do aplicativo Android complementar (`tools/ps2_captura_android/`) opera **exclusivamente na rede local do usuário** (descoberta mDNS `_ps2scan3d._tcp` / broadcast UDP `47323` ou IP informado manualmente pelo usuário no aparelho).
- Nenhum IP pessoal, DNS doméstico, SSID ou credencial do mantenedor é gravado no código-fonte ou no APK.
- As atualizações OTA locais validam o **SHA-256** do pacote antes da instalação.
- **Boa prática ao hospedar/usar:** execute o servidor de captura/OTA apenas em redes locais confiáveis (LAN doméstica ou de laboratório), não o exponha diretamente à internet pública.

## Proteções automatizadas no repositório
O pipeline [`.github/workflows/ci.yml`](.github/workflows/ci.yml) bloqueia automaticamente:
- Arquivos proibidos (`*.pdf`, `bios/`, `*.BIN`, `SCPH*`, `*.exe`, `*.dll`, `*.apk`, `local.properties`).
- Padrões comuns de tokens/chaves privadas e caminhos locais de usuário (`C:\Users\...`).
