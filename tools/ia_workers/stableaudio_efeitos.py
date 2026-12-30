"""Os efeitos sonoros por IA da Produção IA (aval de 2026-10-16): o Stable Audio Open 1.0 (Stability AI Community License:
comercial grátis abaixo de US$ 1 milhão de receita por ano, com o registro em stability.ai/community-license; os sons
gerados são de quem gerou) gera um som pela descrição em inglês. Roda no Python de tools/ia/rocm (o PyTorch da AMD, ROCm
7.2.1, na placa de vídeo), com os pesos em tools/ia/modelos/stable-audio-open-1.0 (fora do git), pelo diffusers, sem
internet.

Uso: python stableaudio_efeitos.py pedido.json saida.wav
pedido.json: {"descricao": "...", "segundos": 2.0, "semente": 1, "passos": 100, "negativo": "Low quality."}
Escreve o .wav (44100 Hz estéreo, como o modelo gera) e imprime "STABLEAUDIO OK <segundos> s em <tempo> s".
A esteira do console converte depois (o VAG mono em 11025 Hz no PS1 e em 24000 Hz no PS2).
"""
import json
import os
import sys
import time

AQUI = os.path.dirname(os.path.abspath(__file__))
IA = os.path.abspath(os.environ.get("PS1_IA_DIR") or os.environ.get("VEKTOR_IA_DIR") or os.path.join(AQUI, "..", "ia"))
PESOS = os.path.join(IA, "modelos", "stable-audio-open-1.0")


def main() -> int:
    if len(sys.argv) != 3:
        print("uso: stableaudio_efeitos.py pedido.json saida.wav", file=sys.stderr)
        return 2
    with open(sys.argv[1], encoding="utf-8") as f:
        p = json.load(f)
    pesos = os.path.abspath(PESOS)
    if not os.path.isfile(os.path.join(pesos, "model_index.json")):
        print("STABLEAUDIO FALTA os pesos em tools/ia/modelos/stable-audio-open-1.0 (aceite a licença no Hugging Face e rode "
              "sh tools/ia_workers/instalar_amd.sh)", file=sys.stderr)
        return 3
    os.environ["HF_HUB_OFFLINE"] = "1"
    os.environ["TRANSFORMERS_OFFLINE"] = "1"
    import soundfile as sf  # noqa: E402
    import torch  # noqa: E402
    from diffusers import StableAudioPipeline  # noqa: E402

    t0 = time.time()
    placa = torch.cuda.is_available()
    pipe = StableAudioPipeline.from_pretrained(pesos, torch_dtype=torch.float16 if placa else torch.float32)
    # 25/10: o ruído do agendador (o BrownianTree do torchsde) é criado de sigma_min (0,3) a sigma_max (500), mas o
    # agendador pede de 0 (o último passo) a 500,00006 (o 500 arredondado): fora do intervalo a árvore se dividia sem fim
    # (RecursionError; o aviso "Should have ta>=t0 but got ta=0.0 and t0=0.3"). O ruído passa a cobrir de 0 a um pouco
    # acima do máximo; o agendador fica como o modelo pede (termina em 0)
    from diffusers.schedulers import scheduling_cosine_dpmsolver_multistep as cosseno  # noqa: E402

    class _RuidoInteiro(cosseno.BrownianTreeNoiseSampler):
        def __init__(self, x, sigma_min, sigma_max, seed=None, transform=lambda v: v):
            super().__init__(x, 0.0, float(sigma_max) * 1.001, seed, transform)

    cosseno.BrownianTreeNoiseSampler = _RuidoInteiro
    pipe = pipe.to("cuda" if placa else "cpu")
    print(f"STABLEAUDIO modelo carregado em {time.time() - t0:.0f} s ({'placa' if placa else 'processador'})", flush=True)
    segundos = max(0.5, min(47.0, float(p.get("segundos", 2.0))))
    gerador = torch.Generator("cuda" if placa else "cpu").manual_seed(int(p.get("semente", 1)))
    t1 = time.time()
    latente = pipe(str(p.get("descricao", ""))[:400], negative_prompt=str(p.get("negativo", "Low quality.")),
                   num_inference_steps=int(p.get("passos", 100)), audio_end_in_s=segundos, num_waveforms_per_prompt=1,
                   generator=gerador, output_type="latent").audios
    # 25/10: a decodificação (o VAE) no processador: na RX 9060 XT (ROCm no Windows) a convolução transposta do VAE não
    # terminava (o processo ficava parado minutos depois dos passos); no processador leva poucos segundos
    vae = pipe.vae.to("cpu", dtype=torch.float32)
    with torch.no_grad():
        audio = vae.decode(latente.to("cpu", dtype=torch.float32)).sample[0]
    dados = audio.T.float().numpy()
    taxa = pipe.vae.sampling_rate
    # o modelo gera blocos: corta no tamanho pedido
    dados = dados[: int(segundos * taxa)]
    # 25/10: o VAE devolve picos acima de 1,0 nos sons fortes (um grito): o PCM de 16 bits cortava tudo no máximo (34% dos
    # pontos estourados); o som é baixado até o pico ficar em 0,95
    pico = float(abs(dados).max()) if len(dados) else 0.0
    if pico > 0.95:
        dados = dados * (0.95 / pico)
    sf.write(os.path.abspath(sys.argv[2]), dados, taxa, subtype="PCM_16")
    print(f"STABLEAUDIO OK {len(dados) / taxa:.2f} s em {time.time() - t1:.0f} s", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
