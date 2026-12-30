# Biblioteca de samplers (E-mu, Fairlight, Roland)

As bibliotecas de fábrica do **E-mu Emax**, **E-mu Emulator II**, **Fairlight CMI** e **Roland S-50/550/770** (convertidas para o Akai S5000: WAV PCM 16 bits mono + programas `.akp`) são de terceiros: ficam **só no seu computador**, em `biblioteca/samplers/` (fora do git, no `.gitignore`). Só os sons escolhidos viram VAG para o jogo (`projects/*/assets/audio/m_*.vag`, também fora do git); o `sounds.json` do projeto guarda só a escolha.

## Organizar

```bash
ps1cli samplers simular
```

Mostra para onde cada arquivo iria, sem mover nada. Depois:

```bash
ps1cli samplers organizar
```

Move de `DocumentaçãoExterna/sounds/samples` para `biblioteca/samplers/<Categoria>/<Sampler>/<programa>/` e grava `manifesto.json` (cada mudança, para desfazer) e `catalogo.json` (o catálogo: categoria, sampler, programa, uso, estilo, duração e taxa). Para voltar tudo:

```bash
ps1cli samplers desfazer
```

Para ver o resumo por categoria, uso e estilo:

```bash
ps1cli samplers listar
```

- **Programa junto:** o `.akp` e os WAV que ele usa (lidos dos blocos `zone` do AKP) vão para a mesma pasta, para o programa continuar valendo no sampler. As pastas de programa do Emax e do Emulator II vão inteiras.
- **Categoria** (em etapas): o nome do programa; a pasta de categoria do Emulator II (BASS, DRUMS, ETHNIC, SFX, SYNTHS, CLASSICAL); os nomes das amostras do programa; o nome do arquivo. Palavras de 4 letras ou mais valem em qualquer parte do nome (BowdBass → Baixo); as curtas (tom, hat, sax, pad) só como palavra, para "Custom" não virar bateria. Categorias: Bateria e percussão, Baixo, Piano e teclas, Órgão, Cordas e orquestra, Metais, Sopros e madeiras, Vozes e coros, Guitarra e dedilhados, Sinos e mallets, Synth e pads, Étnico, Efeitos sonoros, Outros.
- **Estilo (gênero):** as amostras não marcam gênero; o estilo vem da época do sampler (Fairlight: new wave / art pop; Emulator II: synth-pop / trilha de filme; Emax: pop / house; Roland S: pop / orquestral digital) e vira **Terror / suspense** para sons de clima (atmosferas, coros, sinos, trovão, rangidos).
- **Uso no jogo:** efeitos e bateria = efeito; efeitos longos, coros e pads longos = ambiente; vozes curtas = voz; o resto = instrumento (nota).

Resultado nesta cópia: 17.562 amostras (Synth e pads 3.478, Bateria 3.054, Cordas 2.278, Outros 1.673, Étnico 1.074, Baixo 1.072, Efeitos 1.069, Piano 910, Metais 694, Guitarra 593, Vozes 540, Sopros 380, Órgão 374, Sinos 373).

## Usar no jogo

Na aba **🔊 Sons**, as amostras aparecem com a família **"Sampler: &lt;categoria&gt;"** (o tipo mostra o sampler e o programa): filtre, ouça e escolha para um espaço de som. No build, o som é cortado, suavizado, reamostrado da taxa do sampler (27.778, 30.000, 31.250 Hz…) para a taxa do espaço com filtro seno janelado e codificado em VAG. Sem a biblioteca no computador, vale o VAG já convertido (ou o som sintetizado de reserva do espaço).

O MeuJogoPS1 usa três: **porta** = rangido (Emulator II, "House Goes Crazy"), **jogador morre** = coro masculino (Emax), **menu: confirmar** = sino digital (Emax "DIGICHIME").
