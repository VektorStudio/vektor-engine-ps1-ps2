# Notas de campo do hardware (item 56d)

O que se aprendeu do PS1 e do PS2 trabalhando nesta engine: um arquivo por assunto
(`<console>-<assunto>.md`, ex.: `ps1-sprites-atlas.md`, `ps2-vu1-microprograma.md`). Ficam só neste repositório.
A skill `notas-de-campo` (`claude/plugin-engine-ps/skills/notas-de-campo/SKILL.md`) manda ler antes e escrever depois.

## O modelo de uma nota

```markdown
# <console>: <assunto>

## <o fato, curto>
- **O fato:** o que se descobriu, em uma ou duas frases.
- **A prova:** o gate, o teste ou o marcador do autoteste que mostrou, com a data. Sem prova: "não provado".
- **Onde:** os arquivos e as funções do código.
- **A armadilha:** o que deu errado antes e como reconhecer.
- **Fonte:** a documentação ou o código livre consultado (com as suas palavras, sem copiar texto com direitos).
```

## Regras

- Uma dívida (o que falta fazer) vai para `docs/DIVIDAS_TECNICAS.md`, não para cá.
- Nada de texto copiado de manual da Sony ou de outra fonte com direitos.
- Quando o código mudar e a nota deixar de valer, corrija ou apague a nota.
