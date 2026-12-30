"""A música por IA da Produção IA (item 42a, a DT-111): o ACE-Step 1.5 (MIT; a música gerada pode ser usada
comercialmente, pelo cartão do modelo) gera uma faixa de áudio pela descrição, sem letra (instrumental), no DiT turbo e
sem o LM (o "thinking" fica desligado: a descrição e os números já dizem o que tocar). Roda no Python de
tools/ia/acestep/py, com o código em tools/ia/acestep/codigo e os pesos em codigo/checkpoints (fora do git).

Uso: python acestep_musica.py pedido.json saida.wav
pedido.json: {"descricao": "...", "segundos": 60, "bpm": 90, "tom": "A minor", "semente": 1, "passos": 8,
              "dispositivo": "auto"}
Escreve o .wav (48000 Hz estéreo, como o ACE-Step gera) e imprime "ACESTEP OK <segundos> s em <tempo> s".
"""
import json
import os
import shutil
import sys
import tempfile
import time

AQUI = os.path.dirname(os.path.abspath(__file__))
IA = os.environ.get("PS1_IA_DIR") or os.environ.get("VEKTOR_IA_DIR") or os.path.join(AQUI, "..", "ia")
CODIGO = os.path.join(IA, "acestep", "codigo")


def main() -> int:
    if len(sys.argv) != 3:
        print("uso: acestep_musica.py pedido.json saida.wav", file=sys.stderr)
        return 2
    with open(sys.argv[1], encoding="utf-8") as f:
        p = json.load(f)
    saida = os.path.abspath(sys.argv[2])
    codigo = os.path.abspath(CODIGO)
    if not os.path.isdir(os.path.join(codigo, "checkpoints", "acestep-v15-turbo")):
        print("ACESTEP FALTA os pesos em tools/ia/acestep/codigo/checkpoints (sh tools/ia_workers/instalar_acestep.sh)", file=sys.stderr)
        return 3
    sys.path.insert(0, codigo)
    os.chdir(codigo)
    from acestep.handler import AceStepHandler  # noqa: E402
    from acestep.inference import GenerationConfig, GenerationParams, generate_music  # noqa: E402

    t0 = time.time()
    dit = AceStepHandler()
    msg, ok = dit.initialize_service(project_root=codigo, config_path="acestep-v15-turbo", device=p.get("dispositivo", "auto"),
                                     offload_to_cpu=False)
    if not ok:
        print("ACESTEP FALHOU ao carregar o modelo: " + str(msg), file=sys.stderr)
        return 1
    print(f"ACESTEP modelo carregado em {time.time() - t0:.0f} s", flush=True)
    params = GenerationParams(
        task_type="text2music",
        thinking=False,
        use_cot_caption=False,
        use_cot_language=False,
        use_cot_metas=False,
        caption=str(p.get("descricao", ""))[:512],
        lyrics="[Instrumental]",
        instrumental=True,
        bpm=int(p["bpm"]) if p.get("bpm") else None,
        keyscale=str(p.get("tom", "")),
        timesignature="4",
        duration=float(p.get("segundos", 60)),
        inference_steps=int(p.get("passos", 8)),
        guidance_scale=1.0,
        shift=3.0,
        seed=int(p.get("semente", 1)),
    )
    config = GenerationConfig(batch_size=1, use_random_seed=False, seeds=[int(p.get("semente", 1))], audio_format="wav")
    pasta = tempfile.mkdtemp(prefix="acestep_")
    t1 = time.time()
    r = generate_music(dit, None, params=params, config=config, save_dir=pasta)
    if not r.success or not r.audios:
        print("ACESTEP FALHOU: " + str(r.status_message), file=sys.stderr)
        return 1
    caminho = r.audios[0].get("path")
    if not caminho or not os.path.exists(caminho):
        import soundfile as sf
        t = r.audios[0]["tensor"].numpy().T
        sf.write(saida, t, int(r.audios[0].get("sample_rate", 48000)))
    else:
        shutil.copyfile(caminho, saida)
    shutil.rmtree(pasta, ignore_errors=True)
    print(f"ACESTEP OK {params.duration:.0f} s em {time.time() - t1:.0f} s", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
