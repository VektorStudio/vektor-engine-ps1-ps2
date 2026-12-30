---
name: spec-driven-development
description: Guia executável e metodológico de Specification-Driven Development (SDD). Aplica a inversão de poder onde especificações e planos técnicos governam o código, fazendo cumprir os Nove Artigos Constitucionais (Library-First, CLI Mandate, Test-First TDD, Simplicidade, Anti-Abstração e Testes Reais de Integração). Utilize para guiar a especificação, planejamento, tarefas e construção da engine e de jogos com máxima disciplina e zero alucinação.
---

# Skill: Specification-Driven Development (SDD)

Esta skill formaliza o fluxo e os princípios operacionais de desenvolvimento governado por especificações e planos de implementação.

---

## 1. A Inversão de Poder (The Power Inversion)

1. **A Especificação é a Verdade (Source of Truth):**
   - O código não manda na especificação; o código é apenas a expressão gerada da especificação.
   - Manter ou alterar um software significa evoluir a especificação e o plano de implementação, e então regenerar/atualizar o código.
2. **Eliminação do Abismo (Zero Gap):**
   - O abismo entre documentação e código é eliminado porque a especificação e o plano são **executáveis**.
3. **Intent-Driven Development:**
   - O desenvolvedor atua como arquiteto e revisor crítico do *O QUÊ* e *POR QUÊ*. A IA atua na tradução rigorosa do *COMO*.

---

## 2. A Constituição Arquitetural (Os Nove Artigos)

Toda feature, módulo ou código construído através desta skill DEVE obrigatoriamente satisfazer os **Nove Artigos Constitucionais**:

### Artigo I: Princípio Library-First
- Toda funcionalidade DEVE iniciar como uma biblioteca/módulo independente e reutilizável (`Ps1Engine.Core`).
- Nenhuma regra de negócio ou conversor de baixo nível deve ser escrito diretamente acoplado à interface gráfica (`Ps1Engine.Studio`).

### Artigo II: Mandato de Interface CLI / Texto
- Toda biblioteca deve expor sua funcionalidade via interface de linha de comando (`Ps1Engine.Cli`) aceitando argumentos e gerando saídas estruturadas em JSON (`--json`).
- Garante observabilidade, testabilidade isolada e automação para agentes autônomos de IA.

### Artigo III: Imperativo Test-First (TDD Estrito)
- **NÃO NEGOCIÁVEL:** Nenhum código de produção deve ser escrito antes de:
  1. Os testes unitários/contratuais serem definidos.
  2. Os testes serem validados contra a especificação.
  3. Os testes confirmarem falha (Fase Vermelha - *Red Phase*).

### Artigo IV: Governança de Hardware e Recursos
- Todo módulo deve respeitar estritamente os tetos de memória:
  - PS1: 2 MB de RAM principal, 1 MB VRAM, 512 KB SPU RAM.
  - PS2: 32 MB RDRAM, 4 MB eDRAM (máximo 1.96 MB para buffers de vídeo, mínimo 2.0 MB livres para texturas).
- Zero alocações dinâmicas com `malloc`/`free` no loop principal de gameplay (uso obrigatório de arenas contíguas e pools estáticos).

### Artigo V: Observabilidade e Logs Estruturados
- Nenhuma funcionalidade deve depender de scripts `.bat` soltos ou saídas opacas de terminal.
- Logs e status de compilação devem emitir códigos de erro padronizados e sugestões de correção (`fix_suggestion`).

### Artigo VI: Contratos de Dados Estáveis
- Modelos de dados e formatos intermediários (`IntermediateModel`, `.MDL`, `.TIM`, `.TM2`, `ASSETS.PAK`) devem possuir esquemas tipados estritos com `Pack = 1` ou alinhamento a 128 bits.

### Artigo VII: Portão da Simplicidade (Anti-Overengineering)
- Estrutura mínima de projeto: comece com o menor número de camadas possível.
- Proibido implementar funcionalidades especulativas ("talvez precise no futuro"). Se não está no plano de implementação, não existe no código.

### Artigo VIII: Portão da Anti-Abstração
- Confie nas APIs de baixo nível nativas (intrinsics do GTE, assembly MIPS inline, microcódigo da VU1, registradores do GS) em vez de criar camadas de encapsulamento abstratas que custem ciclos de clock.

### Artigo IX: Testes de Integração Reais
- Testes devem validar ambientes e hardware reais (compilação com `mipsel-none-elf-gcc`, emulação no DuckStation e PCSX2 sem desvios numéricos), evitando mocks artificiais que mascarem falhas reais de silício.

---

## 3. O Fluxo de Trabalho Operacional (Os 4 Passos do SDD)

```text
[Requisito / Feature]
         │
         ▼
┌────────────────────────┐
│  Passo 1: ESPECIFICAR  │ ──► O QUÊ e POR QUÊ (Sem detalhes prematuros)
└────────────────────────┘     Marcadores [NEEDS CLARIFICATION]
         │
         ▼
┌────────────────────────┐
│  Passo 2: PLANEJAR     │ ──► COMO (Arquitetura, Portões de Memória, Contratos)
└────────────────────────┘
         │
         ▼
┌────────────────────────┐
│  Passo 3: TAREFAS      │ ──► Lista de tarefas atômicas e sequenciais
└────────────────────────┘     Identificação de paralelismo [P]
         │
         ▼
┌────────────────────────┐
│  Passo 4: IMPLEMENTAR  │ ──► TDD (Testes falhando ➔ Código ➔ Testes verdes)
└────────────────────────┘
```

---

## 4. Checklists de Validação de Qualidade (Quality Gates)

Antes de considerar uma feature concluída:
- [ ] Nenhum marcador `[NEEDS CLARIFICATION]` pendente sem resposta.
- [ ] Os testes unitários e de integração foram executados e passaram com 100% de sucesso.
- [ ] O código respeita estritamente o orçamento de RAM e VRAM do console alvo.
- [ ] Toda nova operação de CLI suporta saída estruturada com a flag `--json`.
- [ ] No PS1: Nenhuma variável `float` ou chamada a `<math.h>` na lógica de gameplay/física.
- [ ] Todas as decisões arquiteturais são rastreáveis diretamente ao documento de planejamento.
