"""python -m captura_pc gerar <sessão> <saída.glb> [--alvo malha.obj] [--sem-blender] [--sem-ia] [--lado 256]
python -m captura_pc sintetico <pasta> [--vistas 24]
python -m captura_pc exato <sessão> <pasta de saída> [--nivel 1] [--faces-leve 60000] [--centro auto|app|malha] [--sem-recorte] [--rosto-riscado] [--espelhar-rosto esquerdo|direito]   (item 57: a fotogrametria)
python -m captura_pc sintetico-fotos <pasta> [--por-volta 24]   (a sessão sintética do jeito 1, com as poses)
python -m captura_pc ditado <sessão>   (o Whisper refaz o texto do ditado e monta o ai_manifest_whisper.json)
python -m captura_pc freemocap enviar <sessão> [--video x.mp4] [--sincronizar som|brilho] | trazer <gravação> <sessão> [--clipe andar]"""
import argparse
import sys


def main() -> int:
    ap = argparse.ArgumentParser(prog="captura_pc")
    sub = ap.add_subparsers(dest="cmd", required=True)
    g = sub.add_parser("gerar")
    g.add_argument("sessao")
    g.add_argument("saida")
    g.add_argument("--alvo")
    g.add_argument("--sem-blender", action="store_true")
    g.add_argument("--sem-ia", action="store_true")
    g.add_argument("--sem-anny", action="store_true")
    g.add_argument("--lado", type=int, default=256)
    s = sub.add_parser("sintetico")
    s.add_argument("pasta")
    s.add_argument("--vistas", type=int, default=24)
    ex = sub.add_parser("exato")
    ex.add_argument("sessao")
    ex.add_argument("saida")
    ex.add_argument("--nivel", type=int, default=1)
    ex.add_argument("--faces-leve", type=int, default=60000)
    ex.add_argument("--centro", choices=["auto", "app", "malha"], default="auto")
    ex.add_argument("--sem-recorte", action="store_true", help="as fotos do jeito 1 inteiras, sem a máscara da pessoa")
    ex.add_argument("--rosto-riscado", action="store_true", help="os riscos de caneta do rosto saem da textura")
    ex.add_argument("--espelhar-rosto", choices=["esquerdo", "direito"], help="o lado riscado da pessoa: a forma dele vai para o outro lado")
    sf = sub.add_parser("sintetico-fotos")
    sf.add_argument("pasta")
    sf.add_argument("--por-volta", type=int, default=24)
    d = sub.add_parser("ditado")
    d.add_argument("sessao")
    fm = sub.add_parser("freemocap")
    fsub = fm.add_subparsers(dest="acao", required=True)
    fe = fsub.add_parser("enviar")
    fe.add_argument("sessao")
    fe.add_argument("--video", action="append", default=[])
    fe.add_argument("--sincronizar", choices=["som", "brilho"])
    fe.add_argument("--nome")
    fe.add_argument("--fps", type=float, default=30.0)
    ft = fsub.add_parser("trazer")
    ft.add_argument("gravacao")
    ft.add_argument("sessao")
    ft.add_argument("--clipe", default="andar")
    ft.add_argument("--sem-laco", action="store_true")
    ft.add_argument("--fps", type=float, default=30.0)
    a = ap.parse_args()
    if a.cmd == "freemocap":
        from . import freemocap as FM
        try:
            if a.acao == "enviar":
                r = FM.enviar(a.sessao, a.video, a.sincronizar, a.nome, fps=a.fps)
                print(f"FREEMOCAP OK gravação {r['gravacao']} ({r['videos']} vídeo(s){', calibrada' if r['calibracao'] else ', sem calibração'})", flush=True)
            else:
                r = FM.trazer(a.gravacao, a.sessao, a.clipe, not a.sem_laco, a.fps)
                for av in r["avisos"]:
                    print("FREEMOCAP AVISO " + av, flush=True)
                print(f"FREEMOCAP OK clipe {a.clipe}: {r['quadros']} quadros ({r['segundos']} s) em {r['arquivo']}", flush=True)
        except (FM.FreeMoCapErro, OSError, ValueError) as e:
            print("FREEMOCAP FALHOU " + str(e), file=sys.stderr, flush=True)
            return 1
        return 0
    if a.cmd == "exato":
        from . import fotogrametria as FG
        try:
            r = FG.gerar_exato(a.sessao, a.saida, nivel=a.nivel, faces_leve=a.faces_leve, centro=a.centro, recorte=not a.sem_recorte,
                               rosto_riscado=a.rosto_riscado, espelhar=a.espelhar_rosto)
        except (FG.FotogrametriaErro, ValueError, OSError) as e:
            print("EXATO FALHOU " + str(e), file=sys.stderr, flush=True)
            return 1
        for av in r["avisos"]:
            print("EXATO AVISO " + av, flush=True)
        print(f"EXATO OK {r['exato']['triangulos']} triângulos ({r['exato']['altura_m']:.3f} m) em {r['tempos_s']['total']} s", flush=True)
        return 0
    if a.cmd == "sintetico-fotos":
        from . import sintetico_fotos
        r = sintetico_fotos.gerar(a.pasta, por_volta=a.por_volta)
        print(f"CAPTURA sintetico-fotos: {r['fotos']} fotos em {a.pasta}")
        return 0
    if a.cmd == "ditado":
        from . import ditado
        try:
            m = ditado.processar(a.sessao)
        except (ValueError, OSError) as e:
            print("DITADO FALHOU " + str(e), file=sys.stderr, flush=True)
            return 1
        print(f"DITADO OK {len(m['pedidos'])} pedido(s)", flush=True)
        return 0
    if a.cmd == "sintetico":
        from . import sintetico
        sintetico.gerar(a.pasta, vistas=a.vistas)
        print("CAPTURA sintetico em", a.pasta)
        return 0
    from . import pipeline
    ia = None
    if not a.sem_ia:
        from . import ia_modelos
        ia = ia_modelos.carregar()
        if ia is not None:
            print("CAPTURA IA dos acessórios: " + ia.descricao, flush=True)
        elif not ia_modelos.disponivel():
            print("CAPTURA IA dos acessórios: sem a placa de vídeo no PyTorch; ficam as regiões do manual (as orelhas e o peito)", flush=True)
    try:
        pipeline.gerar(a.sessao, a.saida, alvo=a.alvo, blender=not a.sem_blender, lado=a.lado, ia=ia, anny=not a.sem_anny)
    except (ValueError, OSError) as e:
        print("CAPTURA FALHOU " + str(e), file=sys.stderr, flush=True)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
