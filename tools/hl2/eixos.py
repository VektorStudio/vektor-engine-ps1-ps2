"""A conversão de eixo e de escala do Source para o porte, num lugar só (docs/ps2/HL2_PROMPT_MESTRE.md, regra 2).

O Source usa X para a frente, Y para a esquerda e Z para cima, em polegadas. O porte usa Y para cima, em metros:
    (x, y, z) do Source  ->  (x, z, -y) * 0,0254
É uma rotação pura (o determinante da matriz é +1): não espelha nada, então a ordem das faces (o "winding") fica
como está. Quem precisar espelhar um eixo (o leitor de OBJ do PS2 vira o Y das malhas do Studio do PS1) declara isso
no objeto.json ("eixo") e o Core faz a troca e a ordem das faces juntas (o item HL2 da fila); aqui nada é escondido.
"""
from __future__ import annotations

POLEGADA_EM_METROS = 0.0254

# as linhas da matriz que leva o vetor do Source ao do porte (sem a escala)
MATRIZ = (
    (1.0, 0.0, 0.0),
    (0.0, 0.0, 1.0),
    (0.0, -1.0, 0.0),
)


def determinante(m=MATRIZ) -> float:
    (a, b, c), (d, e, f), (g, h, i) = m
    return a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g)


def ponto(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Um ponto do Source (polegadas) no espaço do porte (metros, Y para cima)."""
    s = POLEGADA_EM_METROS
    return (x * s, z * s, -y * s)


def direcao(x: float, y: float, z: float) -> tuple[float, float, float]:
    """Uma direção (normal) do Source no espaço do porte, sem escala."""
    return (x, z, -y)


def triangulo(a: int, b: int, c: int) -> tuple[int, int, int]:
    """A ordem das faces depois da conversão: a rotação não espelha, então fica igual."""
    return (a, b, c) if determinante() > 0 else (a, c, b)
