#!/usr/bin/env python3
r"""
Exact Model Soup (WiSE-FT / linear delta interpolation) for two Gemma-4 LoRA adapters
sharing the same base model:
    W_soup = W_base + w1 * (alpha1/r1) * (B1 @ A1) + w2 * (alpha2/r2) * (B2 @ A2)

Merges directly in BF16/FP32 weight space (exact bilinear sum, NOT naive A/B averaging),
converts to F16 GGUF via llama.cpp, and quantizes to Q4_K_M.gguf.
"""

from __future__ import annotations

import argparse
import json
import pathlib
import subprocess
import sys

import torch
from safetensors.torch import load_file
from transformers import AutoTokenizer

import train_gemma4_k12_lora as trainer_mod

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
FT_PYTHON = REPO_ROOT / ".build" / "ft_venv" / "Scripts" / "python.exe"
CONVERTER = REPO_ROOT / ".build" / "tools" / "llama_cpp_src" / "convert_hf_to_gguf.py"
QUANTIZER = REPO_ROOT / ".build" / "tools" / "llama_cpp" / "llama-quantize.exe"


def load_lora_deltas(adapter_dir: pathlib.Path) -> tuple[float, dict[str, tuple[torch.Tensor, torch.Tensor]]]:
    cfg = json.loads((adapter_dir / "adapter_config.json").read_text(encoding="utf-8"))
    scale = float(cfg["lora_alpha"]) / float(cfg["r"])
    sd = load_file(str(adapter_dir / "adapter_model.safetensors"), device="cpu")
    pairs: dict[str, dict[str, torch.Tensor]] = {}
    for k, v in sd.items():
        if ".lora_A." in k:
            mod = k.split(".lora_A.", 1)[0]
            if mod.startswith("base_model.model."):
                mod = mod[len("base_model.model."):]
            pairs.setdefault(mod, {})["A"] = v
        elif ".lora_B." in k:
            mod = k.split(".lora_B.", 1)[0]
            if mod.startswith("base_model.model."):
                mod = mod[len("base_model.model."):]
            pairs.setdefault(mod, {})["B"] = v
    out = {m: (d["A"], d["B"]) for m, d in pairs.items() if "A" in d and "B" in d}
    return scale, out


def run_step(cmd: list[str], title: str) -> None:
    print(f"\n=== {title} ===", flush=True)
    res = subprocess.run(cmd)
    if res.returncode != 0:
        raise RuntimeError(f"{title} failed with exit code {res.returncode}")


def main() -> None:
    p = argparse.ArgumentParser()
    p.add_argument("--model-id", default=str(REPO_ROOT / ".build" / "hf_models" / "gemma-4-E2B-it"))
    p.add_argument("--adapter1", type=pathlib.Path, required=True)
    p.add_argument("--adapter2", type=pathlib.Path, required=True)
    p.add_argument("--w1", type=float, default=0.5)
    p.add_argument("--w2", type=float, default=0.5)
    p.add_argument("--work-dir", type=pathlib.Path, required=True)
    p.add_argument("--out-gguf", type=pathlib.Path, required=True)
    p.add_argument("--quant", default="Q4_K_M")
    args = p.parse_args()

    print(f"=== Exact LoRA Soup Merge: w1={args.w1} ({args.adapter1.name}) + w2={args.w2} ({args.adapter2.name}) ===", flush=True)
    s1, d1 = load_lora_deltas(args.adapter1)
    s2, d2 = load_lora_deltas(args.adapter2)
    print(f"Loaded adapter1={len(d1)} layers (scale={s1}), adapter2={len(d2)} layers (scale={s2})", flush=True)

    tokenizer = AutoTokenizer.from_pretrained(args.model_id)
    base_model = trainer_mod.load_hf_model_auto(
        args.model_id,
        dtype=torch.bfloat16,
        device_map="cpu",
        attn_implementation="eager",
    )

    modules = dict(base_model.named_modules())
    all_keys = sorted(set(d1.keys()) | set(d2.keys()))
    merged_count = 0
    with torch.no_grad():
        for name in all_keys:
            if name not in modules:
                raise KeyError(f"Module {name} not found in base model!")
            mod = modules[name]
            w_fp32 = mod.weight.data.to(torch.float32)
            if name in d1 and args.w1 != 0.0:
                A1, B1 = d1[name]
                w_fp32 += (args.w1 * s1) * (B1.to(torch.float32) @ A1.to(torch.float32))
            if name in d2 and args.w2 != 0.0:
                A2, B2 = d2[name]
                w_fp32 += (args.w2 * s2) * (B2.to(torch.float32) @ A2.to(torch.float32))
            mod.weight.data.copy_(w_fp32.to(mod.weight.dtype))
            merged_count += 1
    print(f"Applied exact bilinear LoRA soup across {merged_count} modules.", flush=True)

    merged_dir = args.work_dir / "merged_soup_bf16"
    f16_gguf = args.work_dir / "gemma-4-E2B-soup-f16.gguf"
    merged_dir.mkdir(parents=True, exist_ok=True)
    args.out_gguf.parent.mkdir(parents=True, exist_ok=True)

    base_model.save_pretrained(str(merged_dir), safe_serialization=True, max_shard_size="4GB")
    tokenizer.save_pretrained(str(merged_dir))
    print(f"Saved merged BF16 -> {merged_dir}", flush=True)

    py = str(FT_PYTHON if FT_PYTHON.exists() else sys.executable)
    try:
        run_step([py, str(CONVERTER), str(merged_dir), "--outfile", str(f16_gguf), "--outtype", "f16"], "Step 2/3: Convert Soup BF16 -> F16 GGUF")
        run_step([str(QUANTIZER), str(f16_gguf), str(args.out_gguf), args.quant], f"Step 3/3: Quantize F16 -> {args.quant}")
    finally:
        if f16_gguf.exists():
            f16_gguf.unlink()
    print(f"\nSOUP_EXPORT_SUCCESS: {args.out_gguf} ({args.out_gguf.stat().st_size / 1024**3:.2f} GB)", flush=True)


if __name__ == "__main__":
    main()
