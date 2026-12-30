# O servidor do jogo online do PS2, sozinho (item 55, E9)

O mesmo servidor do `ps1cli ps2 servidor` (as salas, o lobby, o cooperativo e, para a luta do Mesh Depth, o repasse dos
botões de cada quadro), num programa pequeno que só precisa do .NET 8: nada do Studio (sem o SkiaSharp nem o Avalonia).
Roda no Windows e no Linux (o container Linux).

## Compilar

```
dotnet publish src/Ps2Servidor -c Release -o saida_servidor
```

A pasta `saida_servidor` tem o `ps2servidor.dll` (o mesmo para Windows e Linux) e os arquivos dele.

## Rodar

```
dotnet ps2servidor.dll --porta 27200 --tick 60
```

| Opção | O que faz |
|---|---|
| `--porta 27200` | A porta UDP (a padrão do jogo) |
| `--tick 60` | As trocas por segundo com cada jogador. Para a luta por botões, 60 (os botões de cada quadro chegam no quadro seguinte); para o cooperativo, 20 basta |
| `--max-salas 25`, `--paginas 10` | O tamanho do lobby |
| `--upnp` | Tenta abrir a porta no roteador (só na rede de casa) |
| `--segundos S` | Para sozinho depois de S segundos (para testes) |
| `--json` | Cada acontecimento numa linha JSON (para um painel ou um log) |

No container Linux: a imagem com o runtime do .NET 8 (`mcr.microsoft.com/dotnet/runtime:8.0`), a pasta `saida_servidor`
copiada para dentro, a porta UDP 27200 aberta para a rede de casa e o comando acima. O `docker stop` (SIGTERM) para limpo.
O container é feito pela sessão do Mesh Depth; a prova com 2 PCSX2 jogando pelo servidor espera a rede do PCSX2 ligada
(DT-160).
