# Vektor Engine Lite para PS2

## Objetivo aprovado

Criar uma edição Lite separada da Vektor Engine para preparar jogos de PS2 sem executar serviços, modelos ou ferramentas de produção por IA. O usuário fornece os assets e o conteúdo; a engine importa, valida, combina os módulos, compila, testa e gera um jogo jogável. A edição Alpha com ferramentas de IA fica para uma fase posterior e separada.

## Limites do produto Lite

- Não remover nem modificar a edição completa existente para que a Lite funcione.
- Não incluir ComfyUI, modelos de IA, workflows de geração, provedores de IA, geração de texto/imagem/áudio/modelo, nem chamadas externas de IA na distribuição Lite.
- Preservar IA executada dentro do jogo (inimigos, NPCs, navegação e gameplay); ela é código da engine e não um serviço de geração de conteúdo.
- Manter os fluxos não generativos existentes para abrir/importar assets, editar Lua, montar cenas, compilar, executar em emulador e gerar a entrega PS2.
- Não prometer suporte a formatos novos sem prova. Começar pelos formatos que o Studio/CLI já importam e documentam.
- Entregar em uma pasta nova de distribuição, sem repositório Git, código-fonte legível da engine, projetos de exemplo completos, modelos de IA, BIOS ou conteúdo de usuário. A edição Lite deve ter executável próprio, configuração/documentação essencial e apenas os recursos binários necessários.
- O pacote deve localizar seus recursos e toolchain sem depender da pasta raiz deste repositório. Caso isso exija uma dependência instalada (por exemplo, toolchain ps2dev), documentar claramente e verificar antes do build. Não empacotar BIOS proprietária.
- A atualização da engine deve manter código, scripts e assets próprios do jogo, mostrar o plano de mudanças e preservar cópia de segurança dos arquivos substituídos. Reutilizar `AtualizarEngine` onde aplicável.

## Fluxo mínimo de aceite

1. Abrir o executável Lite sem abrir a edição Alpha nem a pasta do repositório.
2. Criar um projeto PS2 Lite e importar assets externos pelos formatos já suportados.
3. Montar a cena e a lógica com os módulos existentes e Lua, sem acionar IA de geração.
4. Compilar, executar em emulador, validar o resultado e gerar ISO/pasta OPL.
5. Atualizar a engine de um projeto Lite: preservar conteúdo do jogo, mostrar diferenças e permitir recuperar a cópia anterior.
6. Verificar o conteúdo publicado: nenhum código-fonte legível, projeto completo, ferramenta/modelo de IA ou dado privado do workspace.
7. A edição completa/Alpha continua separada e não perde recursos.

## Implementação

O código deve ser alterado pelo Claude Code, conforme `CLAUDE.md`. Antes de mudar arquivos já modificados no workspace, inspecionar e preservar as alterações existentes. Não limpar, resetar ou sobrescrever mudanças do usuário. Publicar a Lite num diretório novo, sem substituir `PS2VektorStudio.exe` nem a distribuição atual.

Se o fluxo sem código-fonte no pacote não puder compilar jogos sem uma mudança maior (por exemplo, biblioteca PS2 pré-compilada e API binária), parar nesse limite, registrar a arquitetura viável e entregar o melhor marco isolado que passe nos critérios. Não simular que um pacote abre ou compila sem a árvore de desenvolvimento.

## Limites técnicos verificados em 13/12/2026

- `tools/atualizar_executaveis.py` publica o Studio PS2 como executável de arquivo único, mas com `--self-contained false`: o usuário ainda precisa do runtime .NET compatível.
- `AtualizarEngine.ReferenciaPs2` localiza `engines/ps2/<modelo>` a partir da raiz do repositório. A sincronização copia `src/` e o `Makefile` da engine para o projeto e preserva arquivos próprios/gerados, guardando versões substituídas em `engine_anterior/`.
- Portanto, copiar o `PS2VektorStudio.exe` atual para outra pasta não entrega uma Lite autônoma: o programa atual ainda inclui as ferramentas de geração por IA e os builds dependem da árvore fonte/toolchain.
- Para cumprir ao mesmo tempo “sem fontes no pacote” e “compilar jogos fora do repositório”, a rota de produto a investigar é separar o runtime PS2 em bibliotecas binárias versionadas, manter uma API de módulos estável e compilar o conteúdo do jogo contra ela. O toolchain ps2dev pode ser pré-requisito instalado ou componente separado; isso precisa ser decidido e medido. Não colocar fonte legível no pacote disfarçada como recurso.
- O perfil Lite deve remover geração externa de conteúdo, não a IA de gameplay do runtime. As importações e conversões manuais já existentes devem ser preservadas; cada formato continua condicionado aos testes reais do importador.

## Estimativa revisada

O orçamento inicial de 4–7 dias cobre uma primeira entrega funcional que reaproveita os builds dependentes do repositório. Não cobre a exigência mais forte de compilar projetos de forma independente sem incluir código-fonte.

- Perfil/aplicativo Lite separado, remoção segura dos comandos de geração e teste da importação manual: **2–4 dias úteis**.
- Distribuição standalone sem árvore fonte: investigação do link estático, API/artefatos binários, provisionamento do ps2dev e atualização compatível: **5–10 dias úteis**, sujeito ao resultado de uma prova técnica inicial.
- Pacote, verificação de conteúdo, guia de instalação e regressão da edição completa: **1–3 dias úteis**.

Estimativa para a Lite que cumpre todos os requisitos: **8–17 dias úteis**. A primeira prova de viabilidade do pacote source-free deve ser um marco de **1 dia**; se falhar, revisar arquitetura e prazo antes de continuar. O prazo depende do formato de build e da forma de distribuição do toolchain, não de adicionar ferramentas de IA.
