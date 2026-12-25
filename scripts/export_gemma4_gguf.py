#!/usr/bin/env python3
r"""
Merge trained Gemma-4 LoRA adapter into BF16 weights, convert to GGUF (F16),
and quantize to Q4_K_M.gguf ready for D:\Models\ClassroomAi\Tutor\.

Usage:
  .build\ft_venv\Scripts\python.exe scripts\export_gemma4_gguf.py \
      --run-root .build\finetune_runs\gemma4-e2b-k12 \
      --out-gguf D:\Models\ClassroomAi\Tutor_FT\gemma-4-E2B-it-k12-Q4_K_M.gguf
"""

from __future__ import annotations

import argparse
import pathlib
import subprocess
import sys

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
FT_PYTHON = REPO_ROOT / ".build" / "ft_venv" / "Scripts" / "python.exe"
CONVERTER = REPO_ROOT / ".build" / "tools" / "llama_cpp_src" / "convert_hf_to_gguf.py"
QUANTIZER = REPO_ROOT / ".build" / "tools" / "llama_cpp" / "llama-quantize.exe"
TRAIN_SCRIPT = REPO_ROOT / "scripts" / "train_gemma4_k12_lora.py"


def run_step(cmd: list[str], title: str) -> None:
    print(f"\n=== {title} ===", flush=True)
    print("CMD:", " ".join(cmd), flush=True)
    res = subprocess.run(cmd)
    if res.returncode != 0:
        raise RuntimeError(f"{title} failed with exit code {res.returncode}")


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--model-id", default=str(REPO_ROOT / ".build" / "hf_models" / "gemma-4-E2B-it"))
    p.add_argument("--run-root", type=pathlib.Path, default=REPO_ROOT / ".build" / "finetune_runs" / "gemma4-e2b-k12")
    p.add_argument("--out-gguf", type=pathlib.Path, default=pathlib.Path(r"D:\Models\ClassroomAi\Tutor_FT\gemma-4-E2B-it-k12-Q4_K_M.gguf"))
    p.add_argument("--quant", default="Q4_K_M")
    p.add_argument("--keep-f16", action="store_true")
    args = p.parse_args()

    py = str(FT_PYTHON if FT_PYTHON.exists() else sys.executable)
    if not CONVERTER.exists():
        raise FileNotFoundError(f"Missing llama.cpp converter at {CONVERTER}")
    if not QUANTIZER.exists():
        raise FileNotFoundError(f"Missing llama-quantize.exe at {QUANTIZER}")

    merged_dir = args.run_root / "merged_bf16"
    f16_gguf = args.run_root / "gemma-4-E2B-it-k12-f16.gguf"
    args.out_gguf.parent.mkdir(parents=True, exist_ok=True)

    # 1. Merge LoRA into BF16 HF weights
    run_step(
        [py, str(TRAIN_SCRIPT), "--model-id", args.model_id, "--stage", "merge", "--output-root", str(args.run_root)],
        "Step 1/3: Merge LoRA adapter into BF16 HF model",
    )

    # 2. Convert merged HF model to F16 GGUF & 3. Quantize F16 GGUF -> Q4_K_M GGUF
    try:
        run_step(
            [py, str(CONVERTER), str(merged_dir), "--outfile", str(f16_gguf), "--outtype", "f16"],
            "Step 2/3: Convert BF16 HF model to F16 GGUF",
        )

        run_step(
            [str(QUANTIZER), str(f16_gguf), str(args.out_gguf), args.quant],
            f"Step 3/3: Quantize F16 GGUF -> {args.quant}",
        )
    finally:
        if not args.keep_f16 and f16_gguf.exists():
            f16_gguf.unlink()
            print(f"Cleaned up temporary {f16_gguf.name}", flush=True)

    sz_gb = args.out_gguf.stat().st_size / 1024**3
    print(f"\nEXPORT_SUCCESS: {args.out_gguf} ({sz_gb:.2f} GB)", flush=True)


if __name__ == "__main__":
    main()
