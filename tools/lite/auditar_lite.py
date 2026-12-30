"""Auditoria automatizada dos pacotes Vektor Engine Lite (PS1, PS2 e Distribuicao)."""
import hashlib
import json
import os
import shutil
import subprocess
import sys

REPO_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
LITE_ROOT = os.path.join(REPO_ROOT, "VektorEngineLite")

ALLOWED_STUBS = {
    "fonte_ps2.c",
    "script_jogo.c",
    "video_intro.c",
    "vazio_ia.c",
    "icone_ia.c",
    "jogo2d_dados.c",
    "video_data.c",
}
FORBIDDEN_EXTS = {".pdb", ".xml", ".gguf", ".safetensors", ".onnx", ".ckpt"}
FORBIDDEN_NAMES = {"voices-v1.0.bin"}
FORBIDDEN_ROOT_DIRS = {"engines", "projects", "projects_ps2", "sdk"}


def sha256_file(path: str) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        while True:
            chunk = f.read(1024 * 1024)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest().lower()


def is_allowed_starter_stub(rel: str) -> bool:
    norm = rel.replace("\\", "/")
    # Amostras e headers upstream oficiais do ps2sdk dentro da toolchain empacotada (não são fontes da engine).
    if norm.startswith("tools/ps2/ps2dev/"):
        return True
    if norm.startswith("templates/starter/codigo/"):
        return os.path.splitext(norm)[1].lower() in {".c", ".h"}
    if not (norm.startswith("templates/starter/") or norm.startswith("templates/starter_2d/")):
        return False
    name = os.path.basename(norm).lower()
    if name in ALLOWED_STUBS or name.endswith("_data.c") or name.endswith("_ia.c"):
        return True
    return False


def audit_package(plat: str, folder: str) -> list[str]:
    errors: list[str] = []
    if not os.path.isdir(folder):
        return [f"[{folder}] Pasta ausente."]

    exe = "PS1VektorStudioLite.exe" if plat == "ps1" else "PS2VektorStudioLite.exe"
    for req in (exe, "LICENSES_THIRD_PARTY.md", "lite-manifesto.json", "tools/fonts", "tools/ia_workers/workers-manifesto.json"):
        p = os.path.join(folder, req.replace("/", os.sep))
        if not os.path.exists(p):
            errors.append(f"[{folder}] Obrigatório ausente: {req}")

    if plat == "ps1":
        for req in (
            "lib/libvektor_ps1.a", "lib/libvektor_ps1_final.a", "lib/libvektor_ps1_diario.a",
            "lib/libvektor_ps1_vivo.a", "lib/libvektor_ps1_gravar.a", "lib/libvektor_ps1_repetir.a",
            "lib/libvektor_ps1_dev_demo.a", "lib/libvektor_ps1_final_demo.a",
            "lib/libvektor_ps1_diario_demo.a", "lib/libvektor_ps1_vivo_demo.a", "lib/libvektor_ps1_2d.a",
            "bin/elf2exe.exe", "bin/cdrom_master.py", "bin/bin_para_vcd.py", "bin/ps1cli.exe",
            "templates/Makefile", "templates/ps1_custom.ld", "templates/starter_2d/Makefile",
            "tools/toolchains/ps1/bin/mipsel-none-elf-gcc.exe",
            "tools/make/make.exe", "tools/make/busybox.exe",
            "tools/python/python.exe",
            "tools/psxavenc/bin/psxavenc.exe",
            "tools/ffmpeg/bin/ffmpeg.exe",
            "tools/openbios/openbios.bin",
            "tools/soundfonts/FluidR3_GM.sf2",
            "tools/emuladores/duckstation/duckstation-qt-x64-ReleaseLTCG.exe",
            "tools/texture_packs", "tools/modelos_padrao", "tools/biblioteca", "tools/sprites",
            "tools/captura_pc", "tools/captura_webcam",
            "tools/fotogrametria_setup",
            "tools/ps2_captura_android/apk/app-release.apk",
            "INSTALAR_DEPENDENCIAS.bat",
            "docs/manuais/Manual_Hardware_PS1.pdf", "docs/manuais/Manual_Uso_PS1.pdf", "docs/manuais/Manual_Principal_PS1_e_PS2.pdf",
        ):
            if not os.path.exists(os.path.join(folder, req.replace("/", os.sep))):
                errors.append(f"[{folder}] Artefato PS1 ausente: {req}")
        # Garante que nenhuma BIOS proprietária Sony vazou no DuckStation portátil
        ds_dir = os.path.join(folder, "tools", "emuladores", "duckstation")
        if os.path.isdir(ds_dir):
            for r_ds, _, fs_ds in os.walk(ds_dir):
                for fn_ds in fs_ds:
                    if fn_ds.upper().startswith("SCPH") and fn_ds.lower().endswith((".bin", ".rom")):
                        errors.append(f"[{folder}] BIOS proprietária proibida no DuckStation portátil: {fn_ds}")
        # Garante que .runtimeconfig.json não sobrou solto em Distribuicao/PS1
        if "Distribuicao" in folder.replace("\\", "/") and os.path.exists(os.path.join(folder, "Ps1Engine.Studio.runtimeconfig.json")):
            errors.append(f"[{folder}] Resíduo Ps1Engine.Studio.runtimeconfig.json encontrado na raiz single-file.")
    else:
        for req in (
            "lib/variantes.json", "lib/vu1/vu1_mc.o", "lib/ee/libvektor_ps2_2d.a",
            "lib/iop/libvektor_ps2_iop_base.a", "lib/iop/libvektor_ps2_iop_disco.a",
            "lib/iop/libvektor_ps2_iop_rede.a", "lib/iop/libvektor_ps2_iop_mtap.a",
            "bin/ps1cli.exe", "bin/ps2servidor.exe",
            "templates/starter/Makefile", "templates/starter/linkfile", "templates/starter_2d/Makefile",
            "tools/ps2/ps2dev/ps2dev/ee/bin/mips64r5900el-ps2-elf-gcc.exe",
            "tools/ps2/ps2dev/ps2dev/ee/bin/libgcc_s_dw2-1.dll",
            "tools/ps2/play/Play.exe",
            "tools/ps2/ps2link/PS2LINK.ELF",
            "tools/ps2/ulaunchelf",
            "tools/ps2/lua_pc/lua.exe", "tools/ps2_lua/validar.lua",
            "tools/make/make.exe", "tools/make/busybox.exe",
            "tools/python/python.exe",
            "tools/ffmpeg/bin/ffmpeg.exe", "tools/ffmpeg/bin/ffprobe.exe",
            "tools/soundfonts/FluidR3_GM.sf2",
            "tools/ps2_opl_arte", "tools/ps2_musica", "tools/ps2_personagem",
            "tools/texture_packs", "tools/modelos_padrao", "tools/sprites",
            "tools/captura_pc", "tools/captura_webcam", "tools/blender",
            "tools/ps2_captura_android/apk/app-release.apk",
            "tools/ps2_setup", "tools/fotogrametria_setup",
            "INSTALAR_DEPENDENCIAS.bat",
            "docs/manuais/Manual_Hardware_PS2.pdf", "docs/manuais/Manual_Uso_PS2.pdf", "docs/manuais/Manual_Principal_PS1_e_PS2.pdf",
        ):
            if not os.path.exists(os.path.join(folder, req.replace("/", os.sep))):
                errors.append(f"[{folder}] Artefato PS2 ausente: {req}")
        # Garante que não sobraram resíduos em templates/ nem runtimeconfig solto na Distribuicao
        for orphan in ("templates/Makefile", "templates/linkfile", "tools/ps2/fontes"):
            if os.path.exists(os.path.join(folder, orphan.replace("/", os.sep))):
                errors.append(f"[{folder}] Arquivo/pasta órfã ou indevida encontrada: {orphan}")
        if "Distribuicao" in folder.replace("\\", "/") and os.path.exists(os.path.join(folder, "Ps1Engine.Studio.runtimeconfig.json")):
            errors.append(f"[{folder}] Resíduo Ps1Engine.Studio.runtimeconfig.json encontrado na raiz single-file.")

    total_bytes = 0
    file_count = 0
    for root_d, dirs, files in os.walk(folder):
        if root_d == folder:
            for d in dirs:
                if d.lower() in FORBIDDEN_ROOT_DIRS:
                    errors.append(f"[{folder}] Diretório proibido do workspace encontrado: {d}")
        for fn in files:
            full = os.path.join(root_d, fn)
            rel = os.path.relpath(full, folder).replace("\\", "/")
            ext = os.path.splitext(fn)[1].lower()
            file_count += 1
            total_bytes += os.path.getsize(full)

            if ext in FORBIDDEN_EXTS or fn.lower() in FORBIDDEN_NAMES:
                errors.append(f"[{folder}] Arquivo proibido ({ext or fn}): {rel}")
            if ext in {".c", ".s", ".vsm"} and not is_allowed_starter_stub(rel):
                errors.append(f"[{folder}] Código-fonte da engine não permitido na Lite: {rel}")

    # Verifica workers-manifesto.json
    w_man = os.path.join(folder, "tools", "ia_workers", "workers-manifesto.json")
    if os.path.isfile(w_man):
        with open(w_man, encoding="utf-8") as f:
            wm = json.load(f)
        for item in wm.get("workers", []):
            wp = os.path.join(folder, "tools", "ia_workers", item["caminho"])
            if not os.path.isfile(wp) or sha256_file(wp) != item["sha256"].lower():
                errors.append(f"[{folder}] Hash divergente em worker: {item['caminho']}")

    # Verifica lite-manifesto.json
    l_man = os.path.join(folder, "lite-manifesto.json")
    if os.path.isfile(l_man):
        with open(l_man, encoding="utf-8") as f:
            lm = json.load(f)
        for item in lm.get("arquivos", []):
            fp = os.path.join(folder, item["caminho"].replace("/", os.sep))
            if not os.path.isfile(fp):
                errors.append(f"[{folder}] Arquivo ausente do lite-manifesto.json: {item['caminho']}")
            elif os.path.getsize(fp) != item["tamanho"] or sha256_file(fp) != item["sha256"].lower():
                errors.append(f"[{folder}] Hash/tamanho divergente em lite-manifesto.json: {item['caminho']}")

    # Verifica lib/variantes.json no PS2
    if plat == "ps2":
        v_man = os.path.join(folder, "lib", "variantes.json")
        if os.path.isfile(v_man):
            with open(v_man, encoding="utf-8") as f:
                vm = json.load(f)
            entries = list(vm.get("variantes", []))
            iop_val = vm.get("iop", {})
            if isinstance(iop_val, dict):
                entries.extend(iop_val.values())
            elif isinstance(iop_val, list):
                entries.extend(iop_val)
            if isinstance(vm.get("vu1"), dict):
                entries.append(vm["vu1"])
            for entry in entries:
                if not isinstance(entry, dict):
                    continue
                rel_lib = entry.get("arquivo")
                exp_sha = entry.get("sha256", "").lower()
                if rel_lib and exp_sha:
                    lp = os.path.join(folder, rel_lib.replace("/", os.sep))
                    if not os.path.isfile(lp) or sha256_file(lp) != exp_sha:
                        errors.append(f"[{folder}] Hash divergente em variantes.json: {rel_lib}")

    print(f"OK AUDIT SCAN [{os.path.relpath(folder, LITE_ROOT)}]: {file_count} arquivos, {total_bytes / (1024*1024):.2f} MiB")
    return errors


def generate_self_sufficiency_matrix() -> dict:
    rel_dir = os.path.join(LITE_ROOT, "Distribuicao", "releases")
    os.makedirs(rel_dir, exist_ok=True)

    def check_win(plat: str, folder: str) -> dict:
        if plat == "ps1":
            checks = {
                "executavel_studio": "PS1VektorStudioLite.exe",
                "compilador_gcc": "tools/toolchains/ps1/bin/mipsel-none-elf-gcc.exe",
                "make": "tools/make/make.exe",
                "python_embutido": "tools/python/python.exe",
                "ffmpeg": "tools/ffmpeg/bin/ffmpeg.exe",
                "encoder_video": "tools/psxavenc/bin/psxavenc.exe",
                "emulador": "tools/emuladores/duckstation/duckstation-qt-x64-ReleaseLTCG.exe",
                "bios_livre": "tools/openbios/openbios.bin",
                "soundfont": "tools/soundfonts/FluidR3_GM.sf2",
                "apk_captura": "tools/ps2_captura_android/apk/app-release.apk",
                "ia_workers": "tools/ia_workers/workers-manifesto.json",
                "instalador_1clique": "INSTALAR_DEPENDENCIAS.bat",
            }
        else:
            checks = {
                "executavel_studio": "PS2VektorStudioLite.exe",
                "compilador_gcc": "tools/ps2/ps2dev/ps2dev/ee/bin/mips64r5900el-ps2-elf-gcc.exe",
                "make": "tools/make/make.exe",
                "python_embutido": "tools/python/python.exe",
                "ffmpeg": "tools/ffmpeg/bin/ffmpeg.exe",
                "validador_lua": "tools/ps2/lua_pc/lua.exe",
                "emulador": "tools/ps2/play/Play.exe",
                "bios_livre": "tools/ps2/play/Play.exe",
                "soundfont": "tools/soundfonts/FluidR3_GM.sf2",
                "apk_captura": "tools/ps2_captura_android/apk/app-release.apk",
                "ia_workers": "tools/ia_workers/workers-manifesto.json",
                "instalador_1clique": "INSTALAR_DEPENDENCIAS.bat",
            }
        itens = {k: os.path.exists(os.path.join(folder, v.replace("/", os.sep))) for k, v in checks.items()}
        ok = sum(1 for x in itens.values() if x)
        pct = round((ok / len(itens)) * 100)
        return {"alvo": f"{plat.upper()}-win-x64", "presentes": ok, "total": len(itens), "pct": pct, "itens": itens}

    def check_deb(plat: str) -> dict | None:
        deb_name = f"vektor-engine-{plat}-lite_1.0.0_amd64.deb"
        deb_path = os.path.join(rel_dir, deb_name)
        if not os.path.isfile(deb_path) or not shutil.which("wsl"):
            return None
        wsl_path = "/mnt/" + deb_path[0].lower() + deb_path[2:].replace("\\", "/")
        proc = subprocess.run(["wsl", "dpkg-deb", "-c", wsl_path], capture_output=True, text=True, check=False)
        if proc.returncode != 0:
            return None
        listing = proc.stdout
        if plat == "ps1":
            checks = {
                "executavel_studio": "/PS1VektorStudioLite",
                "compilador_gcc": "mipsel-none-elf-gcc",
                "make": "/usr/bin/make",
                "python_embutido": "/python3",
                "ffmpeg": "/ffmpeg",
                "encoder_video": "psxavenc",
                "emulador": "duckstation",
                "bios_livre": "openbios.bin",
                "soundfont": "FluidR3_GM.sf2",
                "apk_captura": "app-release.apk",
                "ia_workers": "workers-manifesto.json",
                "instalador_1clique": "vektor-ps1-lite-setup",
            }
        else:
            checks = {
                "executavel_studio": "/PS2VektorStudioLite",
                "compilador_gcc": "mips64r5900el-ps2-elf-gcc",
                "make": "/usr/bin/make",
                "python_embutido": "/python3",
                "ffmpeg": "/ffmpeg",
                "validador_lua": "validar.lua",
                "emulador": "/Play",
                "bios_livre": "/Play",
                "soundfont": "FluidR3_GM.sf2",
                "apk_captura": "app-release.apk",
                "ia_workers": "workers-manifesto.json",
                "instalador_1clique": "vektor-ps2-lite-setup",
            }
        itens = {k: (needle in listing) for k, needle in checks.items()}
        ok = sum(1 for x in itens.values() if x)
        pct = round((ok / len(itens)) * 100)
        return {"alvo": f"{plat.upper()}-deb-amd64", "presentes": ok, "total": len(itens), "pct": pct, "itens": itens}

    linhas = [
        check_win("ps1", os.path.join(LITE_ROOT, "Distribuicao", "PS1")),
        check_win("ps2", os.path.join(LITE_ROOT, "Distribuicao", "PS2")),
    ]
    for p in ("ps1", "ps2"):
        d = check_deb(p)
        if d is not None:
            linhas.append(d)

    matriz = {"schemaVersion": 1, "alvos": linhas}
    out_path = os.path.join(rel_dir, "matriz-autossuficiencia.json")
    with open(out_path, "w", encoding="utf-8") as f:
        json.dump(matriz, f, indent=2, ensure_ascii=False)

    print("\nMATRIZ DE AUTOSSUFICIÊNCIA LITE (itens empacotados offline):")
    for row in linhas:
        faltantes = [k for k, v in row["itens"].items() if not v]
        falta_txt = f" | faltam: {', '.join(faltantes)}" if faltantes else " | completo!"
        print(f"  {row['alvo']:<14} {row['presentes']:2d}/{row['total']:2d} ({row['pct']:3d}%){falta_txt}")
    print(f"  Salvo em: {out_path}")
    return matriz


def main() -> int:
    plat_arg = "todas"
    for i, a in enumerate(sys.argv[1:]):
        if a == "--plataforma" and i + 2 < len(sys.argv):
            plat_arg = sys.argv[i + 2].lower()
    all_targets = [
        ("ps1", os.path.join(LITE_ROOT, "PS1")),
        ("ps2", os.path.join(LITE_ROOT, "PS2")),
        ("ps1", os.path.join(LITE_ROOT, "Distribuicao", "PS1")),
        ("ps2", os.path.join(LITE_ROOT, "Distribuicao", "PS2")),
    ]
    targets = [t for t in all_targets if plat_arg == "todas" or t[0] == plat_arg]
    all_errors: list[str] = []
    for plat, folder in targets:
        all_errors.extend(audit_package(plat, folder))

    if all_errors:
        print("\nFALHAS NA AUDITORIA LITE:", file=sys.stderr)
        for err in all_errors:
            print("  ✖", err, file=sys.stderr)
        return 1

    print("\nAUDITORIA LITE 100% APROVADA (0 violações).")
    if plat_arg == "todas":
        generate_self_sufficiency_matrix()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
