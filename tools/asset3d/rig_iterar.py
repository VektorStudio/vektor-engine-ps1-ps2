"""As rodadas do rig (docs/jogos/HOLLOW_ATO1_PLANO.md, seção 5.3): rig_ps1.py (Blender) -> tools/glb_para_ps1.py ->
avaliar_ps1char.py, mexendo cada junta (os dois lados juntos) ao longo do osso em passos de 1 e 2 cm, até ±6 cm, e
ficando com a menor abertura nas poses dos clipes da engine. No fim, a melhor rodada fica na saída com a folha das poses.

    python tools/asset3d/rig_iterar.py <texturizado.glb> <base.json> <pasta_saida> --nome Jogador --altura 1.64
                                       --textura tcla [--rodadas 4] [--rosto grade_cabeca_pintada.png]
                                       [--virilha 0.47]

Na pasta de saída: <nome>.ps1char.json, assets/textures/tex_<textura>.tim (e o rosto), rig.glb, poses.png e
rodadas.json (a nota e as aberturas de cada tentativa).
"""
import argparse
import json
import os
import subprocess
import sys

AQUI = os.path.dirname(os.path.abspath(__file__))
RAIZ = os.path.dirname(os.path.dirname(AQUI))
BLENDER = os.environ.get("BLENDER", r"C:\Program Files\Blender Foundation\Blender 5.0\blender.exe")
JUNTAS = ["upperarm", "lowerarm", "thigh", "calf", "spine", "neck"]
LIMITE = {"parado": 1.0, "andar": 2.5, "correr": 4.0, "mirar": 4.0}


def rodar(args):
    r = subprocess.run(args, capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode != 0:
        sys.exit(f"ERRO: {os.path.basename(args[0])}: {(r.stdout + r.stderr)[-1500:]}")
    return r.stdout


def tentar(a, ajustes, pasta, fotos=False):
    aj = {}
    for j, cm in ajustes.items():
        if j in ("spine", "neck"):
            aj[j] = cm
        else:
            aj[f"{j}_l"] = cm
            aj[f"{j}_r"] = cm
    glb = os.path.join(pasta, "rig.glb")
    rel = os.path.join(pasta, "rig.json")
    rodar([BLENDER, "-b", "--factory-startup", "--python", os.path.join(AQUI, "rig_ps1.py"), "--", a.glb, glb,
           json.dumps({"ajustes": aj, "relatorio": rel, **({"rosto_grade": a.rosto} if a.rosto else {}),
                       **({"virilha": a.virilha} if a.virilha else {})})])
    char = os.path.join(pasta, f"{a.nome.lower()}.ps1char.json")
    rodar([sys.executable, os.path.join(RAIZ, "tools", "glb_para_ps1.py"), glb, a.base, pasta, "--nome", a.nome,
           "--altura", str(a.altura), "--textura", a.textura, "--saida", char,
           "--lado", str(a.lado), "--bits", str(a.bits)])
    cmd = [sys.executable, os.path.join(AQUI, "avaliar_ps1char.py"), char]
    if fotos:
        cmd += ["--fotos", os.path.join(pasta, "poses.png"), "--textura",
                os.path.join(pasta, "assets", "textures", f"tex_{a.textura}.tim")]
        tr = os.path.join(pasta, "assets", "textures", f"tex_{a.textura[:3]}r.tim")
        if os.path.exists(tr):
            cmd += ["--rosto", tr]
    out = rodar(cmd)
    res = json.loads(out.strip().splitlines()[-1])
    nota = 0.0
    for k, v in res["aberturas_cm"].items():
        pose = k.split(":")[0].rstrip("0123456789")
        nota += max(0.0, v - LIMITE.get(pose, 4.0)) * 3 + v * 0.2
    rig = json.load(open(rel, encoding="utf-8"))
    nota += sum(max(0.0, x - 0.10) * 20 for x in rig["assimetria"].values())
    return nota, res, rig


def main():
    p = argparse.ArgumentParser()
    p.add_argument("glb")
    p.add_argument("base")
    p.add_argument("pasta")
    p.add_argument("--nome", required=True)
    p.add_argument("--altura", type=float, required=True)
    p.add_argument("--textura", required=True)
    p.add_argument("--rodadas", type=int, default=4)
    p.add_argument("--rosto", help="a grade 2x2 da cabeça pintada (o quadro da frente vira a textura do rosto)")
    p.add_argument("--virilha", type=float, help="a altura da virilha em fração da altura (a roupa comprida esconde o vão)")
    p.add_argument("--lado", type=int, choices=[64, 128], default=128, help="o lado da textura do corpo (o AS3)")
    p.add_argument("--bits", type=int, choices=[4, 8], default=8, help="a paleta da textura do corpo: 4 ou 8 bits")
    a = p.parse_args()
    os.makedirs(a.pasta, exist_ok=True)
    melhor = {j: 0.0 for j in JUNTAS}
    nota, res, rig = tentar(a, melhor, a.pasta)
    hist = [{"ajustes": dict(melhor), "nota": nota}]
    print(f"RODADA 0: nota {nota:.2f}", flush=True)
    for rodada in range(1, a.rodadas + 1):
        mudou = False
        for j in JUNTAS:
            for passo in (-2.0, -1.0, 1.0, 2.0):
                aj = dict(melhor)
                aj[j] = aj[j] + passo
                if abs(aj[j]) > 6:
                    continue
                n2, r2, g2 = tentar(a, aj, a.pasta)
                hist.append({"ajustes": aj, "nota": n2})
                if n2 < nota - 0.01:
                    nota, melhor, res, rig = n2, aj, r2, g2
                    mudou = True
        print(f"RODADA {rodada}: nota {nota:.2f} ajustes {melhor}", flush=True)
        if not mudou:
            break
    nota, res, rig = tentar(a, melhor, a.pasta, fotos=True)
    json.dump({"melhor": melhor, "nota": nota, "aberturas_cm": res["aberturas_cm"], "rig": rig, "tentativas": hist},
              open(os.path.join(a.pasta, "rodadas.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    pior = sorted(res["aberturas_cm"].items(), key=lambda kv: -kv[1])[:6]
    print(f"[RIG ITERADO] nota {nota:.2f}; {res['triangulos']} triângulos; peças {rig['pecas']}")
    print("piores aberturas (cm):", pior)


if __name__ == "__main__":
    main()
