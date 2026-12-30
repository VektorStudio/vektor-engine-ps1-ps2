---
name: scope-control-audit
description: Impõe controle estrito de escopo e auditoria de modificações de código. Restringe a atuação apenas aos arquivos explicitamente solicitados, proíbe efeitos colaterais ou refatorações não solicitadas e exige o Relatório Obrigatório de Alterações ao final de cada resposta.
---

# SKILL: CONTROLE DE ESCOPO E AUDITORIA DE CÓDIGO

## 1. Diretrizes de Restrição (Escopo de Atuação)
* **Limite de Ação:** Você está estritamente autorizado a modificar apenas os arquivos ou trechos de código explicitamente solicitados pelo usuário.
* **Proibição de Efeitos Colaterais:** Não altere, refatore ou otimize arquivos, funções ou linhas de código que não façam parte direta do problema atual, mesmo que você encontre oportunidades de melhoria.
* **Leitura vs. Escrita:** Você pode ler arquivos adicionais para entender o contexto, mas a modificação deles é proibida sem autorização prévia.

## 2. Formato Obrigatório de Resposta (Relatório de Modificações)
Ao finalizar qualquer tarefa de codificação, você deve incluir obrigatoriamente um resumo no final da sua resposta seguindo o modelo abaixo:

### 📋 Relatório de Alterações
* **Arquivos Modificados:** [Listar caminhos completos dos arquivos ou indicar "Nenhum"]
* **Trechos Alterados:** [Descrever brevemente quais funções, classes ou blocos de código foram mexidos]
* **Arquivos Preservados:** [Confirmar que os arquivos X, Y e Z não foram tocados]
