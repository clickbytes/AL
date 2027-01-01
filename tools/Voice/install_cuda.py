"""Install the optional, isolated NVIDIA worker next to an existing AL Voice CPU package."""
import argparse
import hashlib
import json
from pathlib import Path
import shutil
import tarfile
import tempfile
import urllib.request
import zipfile

SDK = "sherpa-onnx-v2.0.4-cuda-12.x-cudnn-9.x-onnxruntime1.28.2-win-x64-cuda.tar.bz2"
SDK_HASH = "86a80e72f1decb73cd287c811d95c9bacbd604c3957eefa51f53346484ec42e3"
RUNTIME = {"sherpa-onnx-c-api.dll", "onnxruntime.dll", "onnxruntime_providers_shared.dll",
           "onnxruntime_providers_cuda.dll"}
WHEELS = {
    "nvidia-cudnn-cu12": ("9.29.0.40", "69e3b98a4307d9981cdb9503e252a9c7d1d760ded838b5728db98b714ba97088"),
    "nvidia-cublas-cu12": ("12.9.2.10", "623f43027d40d44ceadf0043f002bd25cf353e8f13ce90b9a87057019f560661"),
    "nvidia-cuda-runtime-cu12": ("12.9.79", "8e018af8fa02363876860388bd10ccb89eb9ab8fb0aa749aaf58430a9f7c4891"),
    "nvidia-cufft-cu12": ("11.4.1.4", "8e5bfaac795e93f80611f807d42844e8e27e340e0cde270dcb6c65386d795b80"),
    "nvidia-nvjitlink-cu12": ("12.9.86", "cc6fcec260ca843c10e34c936921a1c426b351753587fdd638e8cff7b16bb9db"),
    "nvidia-cuda-nvrtc-cu12": ("12.9.86", "72972ebdcf504d69462d3bcd67e7b81edd25d0fb85a2c46d3ea3517666636349"),
}
MODEL = {
    "encoder.fp16.onnx": ("fyychs/parakeet-tdt-0.6b-v3-fp16-sherpa-onnx/resolve/4c53e7a50711c44c8a695fbff58346f011a74748",
                     "87cf402a4c970dbed231d8aa34eab2e280ef3114daf64406c34ad3619d61c5a4"),
    "decoder.onnx": ("csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3/resolve/af7aa55bc3d5b541b3de3d9fe60d4da1b11c1313",
                     "e092c9be5f8d9311dbdbc78da67908adc88fd09f5399525c8aa180349c6bb82f"),
    "joiner.onnx": ("csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3/resolve/af7aa55bc3d5b541b3de3d9fe60d4da1b11c1313",
                     "3bf9d09c88298ce62d373b9d4a3e08a871e4c7576250eecc06aa24ad0b4d2103"),
}
TOKENS = "d58544679ea4bc6ac563d1f545eb7d474bd6cfa467f0a6e2c1dc1c7d37e3c35d"


def checked(path, expected):
    if not path.is_file():
        return False
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest() == expected


def fetch(cache, name, url, digest):
    target = cache / name
    if not checked(target, digest):
        print(f"Downloading {name}", flush=True)
        request = urllib.request.Request(url, headers={"User-Agent": "AL-Voice-installer"})
        with urllib.request.urlopen(request, timeout=180) as source, target.open("wb") as out:
            shutil.copyfileobj(source, out, 1024 * 1024)
        if not checked(target, digest):
            raise ValueError(f"Unexpected SHA-256 for {name}. Installation stopped.")
    return target


def unpack_runtime(archive, dest):
    needed = set(RUNTIME)
    with tarfile.open(archive, "r|bz2") as sdk:
        for member in sdk:
            path = Path(member.name)
            if member.isfile() and path.parent.name == "lib" and path.name in needed:
                with sdk.extractfile(member) as src, (dest / path.name).open("wb") as out:
                    shutil.copyfileobj(src, out, 1024 * 1024)
                needed.remove(path.name)
                if not needed:
                    return
    raise ValueError(f"Missing runtime files: {needed}")


def unpack_wheel(cache, dest, name, version, digest):
    filename = f"{name.replace('-', '_')}-{version}-py3-none-win_amd64.whl"
    path = cache / filename
    if not checked(path, digest):
        with urllib.request.urlopen(f"https://pypi.org/pypi/{name}/{version}/json", timeout=30) as data:
            url = next(item["url"] for item in json.load(data)["urls"] if item["filename"] == filename)
        path = fetch(cache, filename, url, digest)
    with zipfile.ZipFile(path) as wheel:
        for item in wheel.namelist():
            leaf = Path(item).name
            if leaf.lower() in ("license.txt", "license"):
                leaf = f"{name}-license.txt"
            elif not leaf.endswith(".dll"):
                continue
            with wheel.open(item) as src, (dest / leaf).open("wb") as out:
                shutil.copyfileobj(src, out, 1024 * 1024)


def install(voice, cache):
    target = voice / "cuda"
    worker = voice / "al-voice.exe"
    tokens = voice / "parakeet" / "tokens.txt"
    if not worker.is_file() or not checked(tokens, TOKENS):
        raise ValueError("Install the AL Voice CPU package with the Parakeet v3 vocabulary first.")
    if target.exists():
        raise FileExistsError("Use a fresh AL application copy without a cuda directory.")
    cache.mkdir(parents=True, exist_ok=True)
    stage = Path(tempfile.mkdtemp(prefix="cuda-staging-", dir=voice))
    try:
        archive = fetch(cache, SDK, f"https://github.com/k2-fsa/sherpa-onnx/releases/download/v2.0.4/{SDK}", SDK_HASH)
        unpack_runtime(archive, stage)
        for name, (version, digest) in WHEELS.items():
            unpack_wheel(cache, stage, name, version, digest)
        model = stage / "parakeet"
        model.mkdir(exist_ok=True)
        for name, (repo, digest) in MODEL.items():
            source = fetch(cache, name, f"https://huggingface.co/{repo}/{name}?download=true", digest)
            shutil.copyfile(source, model / name)
        shutil.copyfile(tokens, model / tokens.name)
        shutil.copyfile(worker, stage / worker.name)
        (stage / "model-credits.txt").write_text(
            "NVIDIA Parakeet TDT 0.6B v3, ONNX export by csukuangfj, FP16 encoder conversion by fyychs.\n"
            "https://huggingface.co/nvidia/parakeet-tdt-0.6b-v3\n"
            "https://huggingface.co/csukuangfj/sherpa-onnx-nemo-parakeet-tdt-0.6b-v3\n"
            "https://huggingface.co/fyychs/parakeet-tdt-0.6b-v3-fp16-sherpa-onnx\n"
            "CC BY 4.0 https://creativecommons.org/licenses/by/4.0/\n", encoding="utf-8")
        stage.rename(target)
    except Exception:
        print(f"Incomplete installation retained at {stage}")
        raise
    print(f"Installed {target}. Restart AL and run the voice benchmark.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("voice", type=Path, help="Voice directory inside a private AL installation")
    parser.add_argument("--cache", required=True, type=Path, help="Download directory on the build drive")
    args = parser.parse_args()
    install(args.voice.resolve(), args.cache.resolve())
