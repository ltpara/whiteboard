#!/usr/bin/env python3
r"""
Two-Stage LoRA Fine-Tuning & Merge Pipeline for Gemma-4 (E2B / E4B) K12 Grammar & Translation.

Matches ClassroomAi.Llm/LocalEnglishTutorService.cs (Gemma4HistoryTransform) verbatim:
  <|turn>system\n{system}<turn|>\n<|turn>user\n{user}<turn|>\n<|turn>model\n{assistant}<turn|>\n
Only assistant response tokens (including closing <turn|>\n) contribute to training loss.

Stages:
  - stage1 : Broad coverage (~217k samples, 1 epoch, lr=1.5e-4)
  - stage2 : High-purity Chinese K12 refinement (~22.8k samples, 2 epochs, lr=5e-5, starting from stage1 adapter)
  - both   : Run stage1 -> stage2 sequentially
  - merge  : Merge final LoRA adapter back into BF16 base weights for llama.cpp GGUF conversion

Examples:
  # 30-second smoke test on 2B before full run
  .build\ft_venv\Scripts\python.exe scripts\train_gemma4_k12_lora.py --stage stage1 --smoke

  # Full two-stage training on 2B (~3-4h on RTX 5060 Ti 16GB)
  .build\ft_venv\Scripts\python.exe scripts\train_gemma4_k12_lora.py --stage both

  # Merge into BF16 HF weights ready for GGUF Q4_K_M quantization
  .build\ft_venv\Scripts\python.exe scripts\train_gemma4_k12_lora.py --stage merge
"""

from __future__ import annotations

import argparse
import gc
import json
import math
import os
import pathlib
import shutil
import time
from typing import Dict, List, Optional

import torch
from torch.utils.data import Dataset
from peft import LoraConfig, PeftModel, get_peft_model
from transformers import (
    AutoModelForCausalLM,
    AutoModelForImageTextToText,
    AutoTokenizer,
    BitsAndBytesConfig,
    Trainer,
    TrainerCallback,
    TrainingArguments,
)

REPO_ROOT = pathlib.Path(__file__).resolve().parent.parent
DATA_ROOT = REPO_ROOT / ".build" / "finetune_corpora" / "processed"
DEFAULT_OUT = REPO_ROOT / ".build" / "finetune_runs" / "gemma4-e2b-k12"


def format_gemma4_prompt_and_target(messages: List[Dict[str, str]]) -> tuple[str, str]:
    """Build exact Gemma4HistoryTransform prompt prefix and final assistant target."""
    last_assistant_idx = -1
    for idx, msg in enumerate(messages):
        if msg.get("role") == "assistant":
            last_assistant_idx = idx
    if last_assistant_idx < 0:
        return "", ""

    final_content = (messages[last_assistant_idx].get("content") or "").strip()
    if not final_content:
        return "", ""

    parts: List[str] = []
    for msg in messages[:last_assistant_idx]:
        role = msg.get("role")
        content = (msg.get("content") or "").strip()
        if role == "system":
            parts.append(f"<|turn>system\n{content}<turn|>\n")
        elif role == "user":
            parts.append(f"<|turn>user\n{content}<turn|>\n")
        elif role == "assistant":
            parts.append(f"<|turn>model\n{content}<turn|>\n")
    prompt_text = "".join(parts) + "<|turn>model\n"
    target_text = f"{final_content}<turn|>\n"
    return prompt_text, target_text


class AssistantOnlyCollator:
    """Dynamic padding collator preserving -100 ignore_index on prompt & padding tokens."""

    def __init__(self, pad_token_id: int, pad_to_multiple_of: int = 8):
        self.pad_token_id = pad_token_id
        self.pad_to_multiple_of = pad_to_multiple_of

    def __call__(self, features: List[Dict[str, List[int]]]) -> Dict[str, torch.Tensor]:
        max_len = max(len(f["input_ids"]) for f in features)
        if self.pad_to_multiple_of > 1:
            rem = max_len % self.pad_to_multiple_of
            if rem != 0:
                max_len += self.pad_to_multiple_of - rem

        input_ids, attention_mask, labels = [], [], []
        for f in features:
            pad_len = max_len - len(f["input_ids"])
            input_ids.append(f["input_ids"] + [self.pad_token_id] * pad_len)
            attention_mask.append(f["attention_mask"] + [0] * pad_len)
            labels.append(f["labels"] + [-100] * pad_len)

        return {
            "input_ids": torch.tensor(input_ids, dtype=torch.long),
            "attention_mask": torch.tensor(attention_mask, dtype=torch.long),
            "labels": torch.tensor(labels, dtype=torch.long),
        }


class JsonlSftDataset(Dataset):
    """Lightweight on-the-fly tokenized JSONL dataset with strict 0-truncation guard."""

    def __init__(self, jsonl_path: pathlib.Path, tokenizer, max_seq_len: int, limit: Optional[int] = None):
        self.tokenizer = tokenizer
        self.max_seq_len = max_seq_len
        self.bos_id = tokenizer.bos_token_id
        self.model_turn_ids = tokenizer.encode("<|turn>model\n", add_special_tokens=False)
        self.samples: List[tuple[str, str]] = []
        skipped_overlong = 0
        max_seen_len = 0
        bos_overhead = 1 if self.bos_id is not None else 0
        raw_pairs: List[tuple[str, str]] = []
        with jsonl_path.open("r", encoding="utf-8") as f:
            for line in f:
                if not line.strip():
                    continue
                obj = json.loads(line)
                prompt, target = format_gemma4_prompt_and_target(obj["messages"])
                if not target:
                    continue
                raw_pairs.append((prompt, target))
                if limit is not None and len(raw_pairs) >= limit:
                    break

        chunk_size = 4096
        for start in range(0, len(raw_pairs), chunk_size):
            chunk = raw_pairs[start : start + chunk_size]
            p_enc = tokenizer([p for p, _ in chunk], add_special_tokens=False)["input_ids"]
            t_enc = tokenizer([t for _, t in chunk], add_special_tokens=False)["input_ids"]
            for (prompt, target), p_ids, t_ids in zip(chunk, p_enc, t_enc):
                total_len = bos_overhead + len(p_ids) + len(t_ids)
                if total_len > max_seen_len:
                    max_seen_len = total_len
                if total_len > max_seq_len:
                    skipped_overlong += 1
                    continue
                self.samples.append((prompt, target))
        print(
            f"Dataset {jsonl_path.name}: kept={len(self.samples):,}, skipped_over_{max_seq_len}={skipped_overlong}, max_seen_tok={max_seen_len}",
            flush=True,
        )
        if skipped_overlong > 0 and skipped_overlong > max(10, int(len(self.samples) * 0.01)):
            raise ValueError(
                f"Too many samples ({skipped_overlong}) exceed max_seq_len={max_seq_len} (max_seen={max_seen_len}). "
                f"Raise --max-seq-len instead of truncating user prompts!"
            )

    def __len__(self) -> int:
        return len(self.samples)

    def __getitem__(self, idx: int) -> Dict[str, List[int]]:
        prompt, target = self.samples[idx]
        p_ids = self.tokenizer.encode(prompt, add_special_tokens=False)
        t_ids = self.tokenizer.encode(target, add_special_tokens=False)
        if self.bos_id is not None:
            p_ids = [self.bos_id] + p_ids
        assert len(p_ids) + len(t_ids) <= self.max_seq_len, (
            f"Sample {idx} exceeds max_seq_len={self.max_seq_len} ({len(p_ids)}+{len(t_ids)})"
        )
        assert p_ids[-len(self.model_turn_ids):] == self.model_turn_ids, (
            f"Sample {idx} prompt lost <|turn>model boundary!"
        )
        ids = p_ids + t_ids
        labs = [-100] * len(p_ids) + t_ids
        return {"input_ids": ids, "attention_mask": [1] * len(ids), "labels": labs}


def tokenize_jsonl_dataset(jsonl_path: pathlib.Path, tokenizer, max_seq_len: int, limit: Optional[int] = None):
    return JsonlSftDataset(jsonl_path, tokenizer, max_seq_len, limit=limit)


def load_hf_model_auto(model_id: str, **kwargs):
    kwargs.setdefault("use_kernels", False)
    if pathlib.Path(model_id).exists():
        kwargs.setdefault("local_files_only", True)
    try:
        return AutoModelForImageTextToText.from_pretrained(model_id, **kwargs)
    except Exception:
        return AutoModelForCausalLM.from_pretrained(model_id, **kwargs)


def offload_unused_and_ple(model) -> None:
    """Keep vision/audio towers and frozen 4.7 GB PLE lookup table on CPU after Trainer device placement."""
    base = model.get_base_model() if hasattr(model, "get_base_model") else model
    inner = getattr(base, "model", None)
    if inner is None:
        return
    for attr in ("vision_tower", "audio_tower", "embed_vision", "embed_audio", "multi_modal_projector"):
        sub = getattr(inner, attr, None)
        if sub is not None and isinstance(sub, torch.nn.Module):
            sub.to("cpu")
            for param in sub.parameters():
                param.requires_grad = False
    if hasattr(inner, "language_model"):
        lm = inner.language_model
        lm.config._attn_implementation = "sdpa"
        ple = getattr(lm, "embed_tokens_per_layer", None)
        if ple is not None and isinstance(ple, torch.nn.Module):
            ple.to("cpu")
            for param in ple.parameters():
                param.requires_grad = False
            if not getattr(ple, "_cpu_ple_wrapped", False):
                orig_ple_fwd = ple.forward
                ple._orig_ple_forward = orig_ple_fwd

                def _cpu_ple_forward(ids):
                    dev = ple.weight.device
                    return orig_ple_fwd(ids.to(dev)).to(ids.device, non_blocking=True)

                ple.forward = _cpu_ple_forward
                ple._cpu_ple_wrapped = True
    if torch.cuda.is_available():
        torch.cuda.empty_cache()


def cleanup_ple_wrapper(model) -> None:
    """Restore original PLE forward method to break closure references before freeing VRAM."""
    if model is None:
        return
    base = model.get_base_model() if hasattr(model, "get_base_model") else model
    inner = getattr(base, "model", None)
    if inner is None or not hasattr(inner, "language_model"):
        return
    ple = getattr(inner.language_model, "embed_tokens_per_layer", None)
    if ple is not None and getattr(ple, "_cpu_ple_wrapped", False):
        orig_fwd = getattr(ple, "_orig_ple_forward", None)
        if orig_fwd is not None:
            ple.forward = orig_fwd
            delattr(ple, "_orig_ple_forward")
        ple._cpu_ple_wrapped = False


def load_base_model(model_id: str, use_4bit: bool):
    torch.backends.cuda.matmul.allow_tf32 = True
    torch.backends.cudnn.allow_tf32 = True

    kwargs = {
        "dtype": torch.bfloat16,
        "device_map": {"": 0} if torch.cuda.is_available() else "cpu",
        "attn_implementation": "eager",
    }
    if use_4bit:
        kwargs["quantization_config"] = BitsAndBytesConfig(
            load_in_4bit=True,
            bnb_4bit_quant_type="nf4",
            bnb_4bit_use_double_quant=True,
            bnb_4bit_compute_dtype=torch.bfloat16,
            llm_int8_skip_modules=["vision_tower", "audio_tower", "embed_vision", "embed_audio", "multi_modal_projector", "lm_head"],
        )

    model = load_hf_model_auto(model_id, **kwargs)
    model.config.use_cache = False
    if hasattr(model.config, "text_config") and model.config.text_config is not None:
        model.config.text_config.use_cache = False

    for param in model.parameters():
        param.requires_grad = False
    model.gradient_checkpointing_enable(gradient_checkpointing_kwargs={"use_reentrant": False})
    offload_unused_and_ple(model)
    model.enable_input_require_grads()
    return model


class SelectiveLmHeadTrainer(Trainer):
    """Computes lm_head logits ONLY on non-ignored assistant label tokens (100% mathematically equivalent,
    saves ~90% of 262k-vocab logit VRAM and avoids eval VRAM spikes)."""

    def __init__(self, *args, **kwargs):
        super().__init__(*args, **kwargs)
        if self.args.n_gpu > 1 or self.accelerator.num_processes > 1:
            raise RuntimeError(
                "SelectiveLmHeadTrainer currently requires one GPU and one process. "
                "Its memory-saving forward calls Gemma's inner text model directly, "
                "which bypasses DataParallel/DDP forward hooks."
            )
        # Always let Trainer compute global shifted-label token count (num_items_in_batch) across the full
        # gradient-accumulation window so compute_loss weights every valid assistant token equally and scales
        # properly regardless of base model class (leave loss_is_scaled_for_ga=None so Trainer skips /grad_accum
        # iff num_items_in_batch is provided, and still divides by grad_accum if num_items_in_batch is None).
        self.model_accepts_loss_kwargs = True
        self.loss_is_scaled_for_ga = None
        self._loss_shifts_labels = True
        self._collecting_eval_token_loss = False
        self._eval_seen_labels = False
        self._eval_token_loss_sum = None
        self._eval_token_count = None
        offload_unused_and_ple(self.model)

    def evaluation_loop(
        self,
        dataloader,
        description,
        prediction_loss_only=None,
        ignore_keys=None,
        metric_key_prefix="eval",
    ):
        """Report validation loss as total token CE divided by total valid labels."""
        if torch.cuda.is_available():
            torch.cuda.empty_cache()
        self._eval_token_loss_sum = torch.zeros((), dtype=torch.float64, device=self.args.device)
        self._eval_token_count = torch.zeros((), dtype=torch.float64, device=self.args.device)
        self._eval_seen_labels = False
        self._collecting_eval_token_loss = True
        try:
            output = super().evaluation_loop(
                dataloader,
                description,
                prediction_loss_only=prediction_loss_only,
                ignore_keys=ignore_keys,
                metric_key_prefix=metric_key_prefix,
            )

            totals = torch.stack((self._eval_token_loss_sum, self._eval_token_count))
            valid_tokens = int(round(totals[1].item()))
            if valid_tokens <= 0:
                if self._eval_seen_labels:
                    raise RuntimeError("Token-weighted eval_loss has no valid shifted labels to score.")
                return output
            output.metrics[f"{metric_key_prefix}_loss"] = totals[0].item() / valid_tokens
            output.metrics[f"{metric_key_prefix}_valid_label_tokens"] = valid_tokens
            return output
        finally:
            self._collecting_eval_token_loss = False
            self._eval_token_loss_sum = None
            self._eval_token_count = None
            if torch.cuda.is_available():
                gc.collect()
                torch.cuda.empty_cache()

    def _record_eval_token_stats(self, per_example_loss_sum, per_example_token_count):
        gathered_stats = self.accelerator.gather_for_metrics(
            torch.stack((per_example_loss_sum, per_example_token_count), dim=1)
        )
        self._eval_token_loss_sum += gathered_stats[:, 0].sum().to(self._eval_token_loss_sum.device)
        self._eval_token_count += gathered_stats[:, 1].sum().to(self._eval_token_count.device)

    def compute_loss(self, model, inputs, return_outputs=False, num_items_in_batch=None):
        labels = inputs.get("labels")
        if labels is None:
            return super().compute_loss(model, inputs, return_outputs=return_outputs, num_items_in_batch=num_items_in_batch)

        base = self.accelerator.unwrap_model(model)
        base = base.get_base_model() if hasattr(base, "get_base_model") else base
        inner = getattr(base, "model", None)
        lm_head = getattr(base, "lm_head", None)
        if inner is None or lm_head is None:
            return super().compute_loss(model, inputs, return_outputs=return_outputs, num_items_in_batch=num_items_in_batch)
        if self._collecting_eval_token_loss and not model.training:
            self._eval_seen_labels = True

        out = inner(
            input_ids=inputs["input_ids"],
            attention_mask=inputs["attention_mask"],
            use_cache=False,
        )
        hidden = out.last_hidden_state[:, :-1, :]  # [B, T-1, H]
        shift_labels = labels[:, 1:]               # [B, T-1]
        valid_mask = shift_labels != -100
        if not valid_mask.any():
            if self._collecting_eval_token_loss and not model.training:
                empty_stats = torch.zeros(
                    valid_mask.shape[0], dtype=torch.float64, device=valid_mask.device
                )
                self._record_eval_token_stats(empty_stats, empty_stats.clone())
            zero = hidden.sum() * 0.0
            return (zero, {"loss": zero}) if return_outputs else zero

        selected_hidden = hidden[valid_mask]       # [N_valid, H]
        selected_labels = shift_labels[valid_mask] # [N_valid]
        logits = lm_head(selected_hidden).float()  # [N_valid, V]

        softcap = getattr(getattr(base.config, "text_config", base.config), "final_logit_softcapping", None)
        if softcap is not None and softcap > 0:
            logits = torch.tanh(logits / softcap) * softcap

        if self._collecting_eval_token_loss and not model.training:
            token_losses = torch.nn.functional.cross_entropy(logits, selected_labels, reduction="none")
            row_indices = valid_mask.nonzero(as_tuple=True)[0]
            per_example_loss_sum = torch.zeros(
                valid_mask.shape[0], dtype=torch.float64, device=logits.device
            )
            per_example_loss_sum.scatter_add_(0, row_indices, token_losses.detach().to(dtype=torch.float64))
            per_example_token_count = valid_mask.sum(dim=1).to(dtype=torch.float64)
            self._record_eval_token_stats(per_example_loss_sum, per_example_token_count)
            loss_sum = token_losses.sum()
        else:
            loss_sum = torch.nn.functional.cross_entropy(logits, selected_labels, reduction="sum")

        if num_items_in_batch is not None:
            denom = (
                num_items_in_batch.to(device=logits.device, dtype=logits.dtype)
                if torch.is_tensor(num_items_in_batch)
                else float(num_items_in_batch)
            )
            loss = loss_sum / denom
            if getattr(self.args, "average_tokens_across_devices", False) and (
                self.model_accepts_loss_kwargs or self.compute_loss_func
            ):
                tp_size = self.get_tp_size() if hasattr(self, "get_tp_size") else 1
                loss_scale = self.accelerator.num_processes // max(1, tp_size)
                loss = loss * (loss_scale if self.args.n_gpu <= 1 else self.args.n_gpu)
        else:
            loss = loss_sum / selected_labels.numel()
        return (loss, {"loss": loss.detach()}) if return_outputs else loss


def build_lora_config(rank: int, alpha: int, dropout: float) -> LoraConfig:
    return LoraConfig(
        r=rank,
        lora_alpha=alpha,
        lora_dropout=dropout,
        bias="none",
        task_type="CAUSAL_LM",
        # Target ONLY standard nn.Linear projections inside the text language_model layers,
        # avoiding Gemma4ClippableLinear wrappers inside vision_tower / audio_tower.
        target_modules=r".*language_model\.layers\.\d+\.(?:self_attn\.(?:q_proj|k_proj|v_proj|o_proj)|mlp\.(?:gate_proj|up_proj|down_proj))$",
    )


class BestAdapterTrackerCallback(TrainerCallback):
    """Persists the lowest-eval_loss LoRA adapter outside save_total_limit rotation across resumed sessions."""

    def __init__(self, best_adapter_dir: pathlib.Path, state_file: pathlib.Path, tokenizer, stage_name: str,
                 resume: bool = False):
        self.best_adapter_dir = best_adapter_dir
        self.state_file = state_file
        self.tokenizer = tokenizer
        self.stage_name = stage_name
        self.best_eval_loss: Optional[float] = None
        self.best_step: int = -1
        if resume and best_adapter_dir.is_dir() and (best_adapter_dir / "adapter_config.json").is_file() and state_file.exists():
            try:
                saved = json.loads(state_file.read_text(encoding="utf-8"))
                val = saved.get("best_eval_loss")
                if isinstance(val, (int, float)) and math.isfinite(float(val)):
                    self.best_eval_loss = float(val)
                step = saved.get("best_step")
                if isinstance(step, int):
                    self.best_step = step
            except Exception:
                pass

    def on_evaluate(self, args, state, control, metrics=None, model=None, **kwargs):
        if model is None or not isinstance(metrics, dict):
            return control
        eval_loss = metrics.get("eval_loss")
        try:
            eval_loss_value = float(eval_loss)
        except (TypeError, ValueError):
            return control
        if not math.isfinite(eval_loss_value):
            return control
        if self.best_eval_loss is None or eval_loss_value < self.best_eval_loss:
            candidate_step = int(state.global_step)
            tmp_dir = self.best_adapter_dir.with_name(self.best_adapter_dir.name + ".tmp")
            backup_dir = self.best_adapter_dir.with_name(self.best_adapter_dir.name + ".backup")
            tmp_state_file = self.state_file.with_name(self.state_file.name + ".tmp")
            if tmp_dir.exists():
                shutil.rmtree(tmp_dir)
            if backup_dir.exists():
                shutil.rmtree(backup_dir)
            tmp_dir.mkdir(parents=True, exist_ok=True)
            had_previous_adapter = self.best_adapter_dir.exists()
            try:
                model.save_pretrained(str(tmp_dir))
                self.tokenizer.save_pretrained(str(tmp_dir))
                tmp_state_file.write_text(
                    json.dumps({"best_eval_loss": eval_loss_value, "best_step": candidate_step}, indent=2),
                    encoding="utf-8",
                )
                if had_previous_adapter:
                    self.best_adapter_dir.rename(backup_dir)
                try:
                    tmp_dir.rename(self.best_adapter_dir)
                    os.replace(str(tmp_state_file), str(self.state_file))
                except Exception:
                    if self.best_adapter_dir.exists():
                        shutil.rmtree(self.best_adapter_dir)
                    if had_previous_adapter and backup_dir.exists():
                        backup_dir.rename(self.best_adapter_dir)
                    raise
                self.best_eval_loss = eval_loss_value
                self.best_step = candidate_step
                if backup_dir.exists():
                    try:
                        shutil.rmtree(backup_dir)
                    except OSError as cleanup_error:
                        print(f"[{self.stage_name}] Could not remove previous best adapter backup: {cleanup_error}", flush=True)
            finally:
                if tmp_dir.exists():
                    shutil.rmtree(tmp_dir)
                if tmp_state_file.exists():
                    tmp_state_file.unlink()
            print(
                f"[{self.stage_name}] Saved new best adapter at step {self.best_step} "
                f"(eval_loss={self.best_eval_loss:.4f}) -> {self.best_adapter_dir}",
                flush=True,
            )
        return control


class CudaCacheHygieneCallback(TrainerCallback):
    """Keeps frozen multimodal/PLE tables off GPU after accelerator.prepare() and periodically flushes CUDA cache."""

    def __init__(self, every_n_steps: int = 50):
        self.every_n_steps = max(1, every_n_steps)

    @staticmethod
    def _flush() -> None:
        if torch.cuda.is_available():
            gc.collect()
            torch.cuda.empty_cache()

    def on_train_begin(self, args, state, control, model=None, **kwargs):
        if model is not None:
            offload_unused_and_ple(model)
        self._flush()
        if torch.cuda.is_available():
            a = torch.cuda.memory_allocated() / 1024**3
            r = torch.cuda.memory_reserved() / 1024**3
            print(f"[CudaHygiene] Post-prepare offload complete: alloc={a:.2f} GB, reserved={r:.2f} GB", flush=True)
        return control

    def on_step_end(self, args, state, control, **kwargs):
        if state.global_step > 0 and state.global_step % self.every_n_steps == 0:
            self._flush()
        return control

    def on_evaluate(self, args, state, control, **kwargs):
        self._flush()
        return control

    def on_save(self, args, state, control, **kwargs):
        self._flush()
        return control


class WallClockStopCallback(TrainerCallback):
    """Gracefully saves a checkpoint and stops training once the wall-clock budget expires."""

    def __init__(self, deadline_monotonic: float):
        self.deadline_monotonic = deadline_monotonic
        self.stopped_early = False
        self.stop_step = 0

    def on_step_end(self, args, state, control, **kwargs):
        if state.global_step > 0 and state.global_step < state.max_steps:
            if time.monotonic() >= self.deadline_monotonic:
                self.stopped_early = True
                self.stop_step = state.global_step
                control.should_save = True
                control.should_training_stop = True
                pct = 100.0 * state.global_step / max(1, state.max_steps)
                print(
                    f"\n[WallClockStop] Reached time budget at step {state.global_step}/{state.max_steps} ({pct:.1f}%). "
                    f"Saving clean checkpoint and pausing...",
                    flush=True,
                )
        return control


def _latest_checkpoint_dir(stage_out_dir: pathlib.Path) -> Optional[pathlib.Path]:
    if not stage_out_dir.exists():
        return None
    ckpts = []
    for child in stage_out_dir.iterdir():
        if child.is_dir() and child.name.startswith("checkpoint-"):
            try:
                step = int(child.name.split("-", 1)[1])
                ckpts.append((step, child))
            except ValueError:
                pass
    return max(ckpts, key=lambda x: x[0])[1] if ckpts else None


def run_stage(
    stage_name: str,
    model_id: str,
    train_file: pathlib.Path,
    val_file: pathlib.Path,
    stage_out_dir: pathlib.Path,
    init_adapter_dir: Optional[pathlib.Path],
    epochs: float,
    lr: float,
    batch_size: int,
    grad_accum: int,
    max_seq_len: int,
    lora_r: int,
    lora_alpha: int,
    use_4bit: bool,
    smoke: bool,
    resume: bool,
    eval_steps_override: int = 0,
    max_hours: float = 0.0,
) -> tuple[Optional[pathlib.Path], bool]:
    print(f"\n==================== {stage_name.upper()} ====================", flush=True)
    budget_str = f"{max_hours:.2f}h" if max_hours > 0 else "unlimited"
    print(
        f"Model: {model_id} | 4bit={use_4bit} | lr={lr} | epochs={epochs} | "
        f"bs={batch_size}x{grad_accum} (eff={batch_size*grad_accum}) | max_seq={max_seq_len} | budget={budget_str}",
        flush=True,
    )
    stage_out_dir.mkdir(parents=True, exist_ok=True)
    final_adapter = stage_out_dir / "final_adapter"
    stage_complete_file = stage_out_dir / "stage_complete.json"
    best_adapter_dir = stage_out_dir / "best_adapter"
    best_state_file = stage_out_dir / "best_adapter_state.json"

    if resume and not smoke and stage_complete_file.is_file() and (final_adapter / "adapter_config.json").is_file():
        try:
            complete_data = json.loads(stage_complete_file.read_text(encoding="utf-8"))
        except Exception:
            complete_data = {}
        if isinstance(complete_data, dict) and complete_data.get("smoke") is False:
            print(f"[{stage_name}] Already completed ({stage_complete_file} verified); skipping stage.", flush=True)
            return final_adapter, True

    if not resume:
        for stale_path in (
            best_adapter_dir,
            best_adapter_dir.with_name(best_adapter_dir.name + ".tmp"),
            best_adapter_dir.with_name(best_adapter_dir.name + ".backup"),
            final_adapter.with_name(final_adapter.name + ".tmp"),
            final_adapter.with_name(final_adapter.name + ".backup"),
        ):
            if stale_path.is_dir():
                shutil.rmtree(stale_path)
        for stale_state in (
            best_state_file,
            best_state_file.with_name(best_state_file.name + ".tmp"),
            stage_complete_file,
            stage_complete_file.with_name(stage_complete_file.name + ".tmp"),
        ):
            if stale_state.exists():
                stale_state.unlink()

    if torch.cuda.is_available():
        torch.cuda.reset_peak_memory_stats()

    latest_ckpt = _latest_checkpoint_dir(stage_out_dir) if resume else None
    if resume and latest_ckpt is not None:
        print(f"[{stage_name}] Resuming from checkpoint: {latest_ckpt}", flush=True)
        resume_arg: object = str(latest_ckpt)
    else:
        if resume:
            print(f"[{stage_name}] --resume set but no checkpoint found under {stage_out_dir}; starting from step 0.", flush=True)
        resume_arg = None

    train_ds = None
    val_ds = None
    model = None
    trainer = None
    try:
        tokenizer = AutoTokenizer.from_pretrained(model_id)
        if tokenizer.pad_token_id is None:
            tokenizer.pad_token = tokenizer.eos_token

        train_limit = 256 if smoke else None
        val_limit = 64 if smoke else None
        train_ds = tokenize_jsonl_dataset(train_file, tokenizer, max_seq_len, limit=train_limit)
        val_ds = tokenize_jsonl_dataset(val_file, tokenizer, max_seq_len, limit=val_limit)
        print(f"Tokenized train={len(train_ds):,}, val={len(val_ds):,}", flush=True)

        model = load_base_model(model_id, use_4bit=use_4bit)
        if init_adapter_dir is not None and init_adapter_dir.exists():
            print(f"Loading initial LoRA adapter from {init_adapter_dir} ...", flush=True)
            model = PeftModel.from_pretrained(model, str(init_adapter_dir), is_trainable=True)
        else:
            lora_cfg = build_lora_config(lora_r, lora_alpha, dropout=0.05)
            model = get_peft_model(model, lora_cfg)
        model.print_trainable_parameters()

        if smoke:
            eval_steps = 10
        elif eval_steps_override > 0:
            eval_steps = eval_steps_override
        elif stage_name == "stage1":
            eval_steps = 1000 if len(train_ds) >= 100_000 else 400
        else:
            eval_steps = 250
        save_steps = eval_steps
        max_steps = 20 if smoke else -1
        total_steps = max_steps if max_steps > 0 else max(1, int((len(train_ds) * epochs) // (batch_size * grad_accum)))
        warmup_steps = max(2, int(total_steps * 0.03))

        args = TrainingArguments(
            output_dir=str(stage_out_dir),
            num_train_epochs=epochs,
            max_steps=max_steps,
            per_device_train_batch_size=batch_size,
            per_device_eval_batch_size=batch_size,
            gradient_accumulation_steps=grad_accum,
            learning_rate=lr,
            lr_scheduler_type="cosine",
            warmup_steps=warmup_steps,
            weight_decay=0.01,
            bf16=True,
            logging_steps=5 if smoke else 50,
            eval_strategy="steps",
            eval_steps=eval_steps,
            save_strategy="steps",
            save_steps=save_steps,
            save_total_limit=3,
            load_best_model_at_end=(max_hours <= 0),
            metric_for_best_model="eval_loss",
            greater_is_better=False,
            prediction_loss_only=True,
            optim="paged_adamw_8bit" if use_4bit else "adamw_torch_fused",
            dataloader_num_workers=0,
            report_to="none",
            remove_unused_columns=False,
            gradient_checkpointing=True,
            gradient_checkpointing_kwargs={"use_reentrant": False},
            seed=20261222,
        )

        callbacks: List[TrainerCallback] = [CudaCacheHygieneCallback(every_n_steps=50)]
        best_adapter_cb = BestAdapterTrackerCallback(
            best_adapter_dir, best_state_file, tokenizer, stage_name, resume=resume)
        callbacks.append(best_adapter_cb)
        wall_clock_cb: Optional[WallClockStopCallback] = None
        if max_hours > 0:
            wall_clock_cb = WallClockStopCallback(time.monotonic() + max_hours * 3600.0)
            callbacks.append(wall_clock_cb)

        trainer = SelectiveLmHeadTrainer(
            model=model,
            args=args,
            train_dataset=train_ds,
            eval_dataset=val_ds,
            data_collator=AssistantOnlyCollator(tokenizer.pad_token_id),
            callbacks=callbacks,
        )

        t0 = time.time()
        train_result = trainer.train(resume_from_checkpoint=resume_arg)
        elapsed = time.time() - t0
        peak_vram = round(torch.cuda.max_memory_allocated() / 1024**3, 2) if torch.cuda.is_available() else 0.0

        if wall_clock_cb is not None and wall_clock_cb.stopped_early:
            saved_ckpt = _latest_checkpoint_dir(stage_out_dir)
            pct = 100.0 * trainer.state.global_step / max(1, trainer.state.max_steps)
            pause_info = {
                "stage": stage_name,
                "status": "paused",
                "global_step": trainer.state.global_step,
                "max_steps": trainer.state.max_steps,
                "progress_pct": round(pct, 2),
                "session_elapsed_sec": round(elapsed, 1),
                "peak_vram_gb": peak_vram,
                "latest_checkpoint": str(saved_ckpt) if saved_ckpt else None,
                "train_metrics": train_result.metrics,
            }
            (stage_out_dir / "pause_state.json").write_text(json.dumps(pause_info, indent=2), encoding="utf-8")
            print(
                f"[{stage_name}] PAUSED cleanly at step {trainer.state.global_step}/{trainer.state.max_steps} "
                f"({pct:.1f}%) after {elapsed/60:.1f} min | peak VRAM={peak_vram} GB | ckpt={saved_ckpt}",
                flush=True,
            )
            return None, False

        eval_metrics = trainer.evaluate()
        final_eval_loss = eval_metrics.get("eval_loss") if isinstance(eval_metrics, dict) else None
        used_best_adapter = False
        try:
            final_eval_loss_value = float(final_eval_loss)
        except (TypeError, ValueError):
            final_eval_loss_value = float("nan")

        should_export_best = (
            best_adapter_dir.is_dir()
            and (best_adapter_dir / "adapter_config.json").is_file()
            and best_adapter_cb.best_eval_loss is not None
            and math.isfinite(best_adapter_cb.best_eval_loss)
            and (not math.isfinite(final_eval_loss_value) or best_adapter_cb.best_eval_loss < final_eval_loss_value)
        )

        tmp_final = final_adapter.with_name(final_adapter.name + ".tmp")
        backup_final = final_adapter.with_name(final_adapter.name + ".backup")
        if tmp_final.exists():
            shutil.rmtree(tmp_final)
        if backup_final.exists():
            shutil.rmtree(backup_final)
        had_prev_final = final_adapter.exists()
        try:
            if should_export_best:
                print(
                    f"[{stage_name}] Exporting best adapter from step {best_adapter_cb.best_step} "
                    f"(eval_loss={best_adapter_cb.best_eval_loss:.4f} vs final={final_eval_loss})",
                    flush=True,
                )
                shutil.copytree(best_adapter_dir, tmp_final)
                used_best_adapter = True
            else:
                tmp_final.mkdir(parents=True, exist_ok=True)
                trainer.model.save_pretrained(str(tmp_final))
                tokenizer.save_pretrained(str(tmp_final))

            if had_prev_final:
                final_adapter.rename(backup_final)
            try:
                tmp_final.rename(final_adapter)
            except Exception:
                if final_adapter.exists():
                    shutil.rmtree(final_adapter)
                if had_prev_final and backup_final.exists():
                    backup_final.rename(final_adapter)
                raise

            if backup_final.exists():
                try:
                    shutil.rmtree(backup_final)
                except OSError as cleanup_err:
                    print(f"[{stage_name}] Could not remove previous final adapter backup: {cleanup_err}", flush=True)
        finally:
            if tmp_final.exists():
                shutil.rmtree(tmp_final)

        pause_file = stage_out_dir / "pause_state.json"
        if pause_file.exists():
            pause_file.unlink()

        complete_payload = {
            "stage": stage_name,
            "smoke": bool(smoke),
            "completed_at": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
            "adapter_path": str(final_adapter),
        }
        tmp_complete = stage_complete_file.with_name(stage_complete_file.name + ".tmp")
        tmp_complete.write_text(json.dumps(complete_payload, indent=2), encoding="utf-8")
        os.replace(str(tmp_complete), str(stage_complete_file))

        summary = {
            "stage": stage_name,
            "model_id": model_id,
            "smoke": bool(smoke),
            "elapsed_sec": round(elapsed, 1),
            "peak_vram_gb": peak_vram,
            "train_metrics": train_result.metrics,
            "eval_metrics": eval_metrics,
            "best_eval_loss": best_adapter_cb.best_eval_loss,
            "best_step": best_adapter_cb.best_step,
            "exported_best_adapter": used_best_adapter,
            "adapter_path": str(final_adapter),
        }
        (stage_out_dir / "summary.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
        reported_loss = best_adapter_cb.best_eval_loss if used_best_adapter else final_eval_loss
        eval_loss_str = f"{reported_loss:.4f}" if isinstance(reported_loss, (int, float)) else "N/A"
        print(f"[{stage_name}] DONE in {elapsed/60:.1f} min | peak VRAM={peak_vram} GB | eval_loss={eval_loss_str}", flush=True)
        return final_adapter, True
    finally:
        cleanup_ple_wrapper(model)
        del trainer
        del model
        del train_ds
        del val_ds
        gc.collect()
        if torch.cuda.is_available():
            torch.cuda.empty_cache()


def merge_adapter_to_bf16(model_id: str, adapter_dir: pathlib.Path, merged_out_dir: pathlib.Path) -> None:
    print(f"\n==================== MERGE BF16 ====================", flush=True)
    print(f"Base: {model_id}\nAdapter: {adapter_dir}\nOutput: {merged_out_dir}", flush=True)
    merged_out_dir.mkdir(parents=True, exist_ok=True)
    tokenizer = AutoTokenizer.from_pretrained(model_id)
    base_model = load_hf_model_auto(
        model_id,
        dtype=torch.bfloat16,
        device_map="cpu",
        attn_implementation="eager",
    )
    peft_model = PeftModel.from_pretrained(base_model, str(adapter_dir))
    merged = peft_model.merge_and_unload()
    merged.save_pretrained(str(merged_out_dir), safe_serialization=True, max_shard_size="4GB")
    tokenizer.save_pretrained(str(merged_out_dir))
    print(f"MERGED_OK -> {merged_out_dir}", flush=True)
    print("Next: convert to GGUF F16 via llama.cpp convert_hf_to_gguf.py, then quantize to Q4_K_M.", flush=True)


def main() -> None:
    local_default = REPO_ROOT / ".build" / "hf_models" / "gemma-4-E2B-it"
    default_model = str(local_default) if local_default.exists() else "google/gemma-4-E2B-it"
    p = argparse.ArgumentParser()
    p.add_argument("--model-id", default=default_model)
    p.add_argument("--stage", choices=["stage1", "stage2", "both", "merge"], default="both")
    p.add_argument("--output-root", type=pathlib.Path, default=DEFAULT_OUT)
    p.add_argument("--max-seq-len", type=int, default=832)
    p.add_argument("--batch-size", type=int, default=4)
    p.add_argument("--grad-accum", type=int, default=4)
    p.add_argument("--lora-r", type=int, default=16)
    p.add_argument("--lora-alpha", type=int, default=32)
    default_s1 = DATA_ROOT / "stage1_broad_train_clean.jsonl"
    if not default_s1.exists():
        default_s1 = DATA_ROOT / "stage1_broad_train.jsonl"
    default_s2 = DATA_ROOT / "stage2_k12_targeted_clean.final.jsonl"
    if not default_s2.exists():
        default_s2 = DATA_ROOT / "stage2_k12_targeted_clean.jsonl"
    if not default_s2.exists():
        default_s2 = DATA_ROOT / "stage2_k12_targeted.jsonl"
    if not default_s2.exists():
        default_s2 = DATA_ROOT / "stage2_k12_refine.jsonl"
    p.add_argument("--stage1-file", type=pathlib.Path, default=default_s1)
    p.add_argument("--stage2-file", type=pathlib.Path, default=default_s2)
    p.add_argument("--stage2-epochs", type=float, default=1.0)
    p.add_argument("--eval-steps", type=int, default=0)
    p.add_argument(
        "--max-hours",
        type=float,
        default=0.0,
        help="Gracefully save checkpoint and pause after this many wall-clock hours (0 = unlimited). Combine with --resume for daily 8h runs.",
    )
    p.add_argument("--bf16-full", action="store_true", help="Disable 4-bit QLoRA and train BF16 LoRA directly")
    p.add_argument("--smoke", action="store_true", help="Run a 20-step verification smoke test")
    p.add_argument("--resume", action="store_true", help="Resume from latest checkpoint in stage output dir (safe if none exists yet)")
    args = p.parse_args()

    use_4bit = not args.bf16_full
    s1_dir = args.output_root / "stage1"
    s2_dir = args.output_root / "stage2"
    merged_dir = args.output_root / "merged_bf16"
    session_start = time.monotonic()

    if args.stage in ("stage1", "both"):
        _, s1_done = run_stage(
            stage_name="stage1",
            model_id=args.model_id,
            train_file=args.stage1_file,
            val_file=DATA_ROOT / "val_holdout.jsonl",
            stage_out_dir=s1_dir,
            init_adapter_dir=None,
            epochs=1.0,
            lr=1.5e-4,
            batch_size=args.batch_size,
            grad_accum=args.grad_accum,
            max_seq_len=args.max_seq_len,
            lora_r=args.lora_r,
            lora_alpha=args.lora_alpha,
            use_4bit=use_4bit,
            smoke=args.smoke,
            resume=args.resume,
            eval_steps_override=args.eval_steps,
            max_hours=args.max_hours,
        )
        if not s1_done:
            return

    if args.stage in ("stage2", "both"):
        remaining_hours = 0.0
        if args.max_hours > 0:
            remaining_hours = args.max_hours - (time.monotonic() - session_start) / 3600.0
            if remaining_hours < 0.25 and not args.smoke:
                print(
                    f"\n[Session] Stage 1 finished with only {remaining_hours*60:.1f} min left in today's "
                    f"{args.max_hours:.2f}h budget. Stopping cleanly; re-run tomorrow with --resume to run Stage 2.",
                    flush=True,
                )
                return
        init_adapter = s1_dir / "final_adapter"
        if not init_adapter.exists():
            raise FileNotFoundError(f"Stage 1 adapter not found at {init_adapter}; run --stage stage1 first.")
        run_stage(
            stage_name="stage2",
            model_id=args.model_id,
            train_file=args.stage2_file,
            val_file=DATA_ROOT / "val_holdout.jsonl",
            stage_out_dir=s2_dir,
            init_adapter_dir=init_adapter,
            epochs=args.stage2_epochs,
            lr=5e-5,
            batch_size=args.batch_size,
            grad_accum=args.grad_accum,
            max_seq_len=args.max_seq_len,
            lora_r=args.lora_r,
            lora_alpha=args.lora_alpha,
            use_4bit=use_4bit,
            smoke=args.smoke,
            resume=args.resume,
            eval_steps_override=args.eval_steps,
            max_hours=max(0.0, remaining_hours) if args.max_hours > 0 else 0.0,
        )

    if args.stage == "merge":
        adapter_dir = s2_dir / "final_adapter" if (s2_dir / "final_adapter").exists() else s1_dir / "final_adapter"
        if not adapter_dir.exists():
            raise FileNotFoundError(f"No trained adapter found under {args.output_root}")
        merge_adapter_to_bf16(args.model_id, adapter_dir, merged_dir)


if __name__ == "__main__":
    main()
