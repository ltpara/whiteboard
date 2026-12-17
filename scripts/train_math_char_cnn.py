import math
import os
import random
import time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
import torch
import torch.nn as nn
from torch.utils.data import TensorDataset, DataLoader

# Fixed 29-class math character vocabulary (mirrored identically in C# OnnxMathCharClassifier)
MATH_CLASSES = [
    "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",  # 0..9
    "x", "y", "a", "b", "c", "k",                      # 10..15
    "s", "i", "n", "o", "t",                           # 16..20
    "+", "-", "=", "(", ")", ".", "/", "pi",           # 21..28
]

GRID = 48
PAD = 4.0
SPAN = 40.0  # GRID - 2 * PAD


def rasterize_char_strokes(strokes):
    """
    Deterministic 2-channel 48x48 character rasterizer preserving aspect ratio.
    EXACT formula mirrored in C# OnnxMathCharClassifier.Rasterize().
    """
    ch0 = np.zeros((GRID, GRID), dtype=np.float32)
    ch1 = np.zeros((GRID, GRID), dtype=np.float32)

    all_x, all_y = [], []
    for s in strokes:
        for x, y in s:
            all_x.append(x)
            all_y.append(y)
    if len(all_x) == 0:
        return np.stack([ch0, ch1], axis=0)

    min_x, max_x = min(all_x), max(all_x)
    min_y, max_y = min(all_y), max(all_y)
    cx = (min_x + max_x) * 0.5
    cy = (min_y + max_y) * 0.5
    scale = max(max_x - min_x, max_y - min_y, 1e-3)

    mapped = []
    for s in strokes:
        if len(s) == 0:
            continue
        ms = [(PAD + ((x - cx) / scale + 0.5) * SPAN, PAD + ((y - cy) / scale + 0.5) * SPAN) for x, y in s]
        if len(ms) == 1:
            ms.append((ms[0][0] + 0.5, ms[0][1] + 0.5))
        mapped.append(ms)

    # Channel 0: Anti-aliased line raster (radius=1.55)
    for ms in mapped:
        for i in range(len(ms) - 1):
            u0, v0 = ms[i]
            u1, v1 = ms[i + 1]
            x0 = max(0, int(math.floor(min(u0, u1) - 2)))
            x1 = min(GRID - 1, int(math.ceil(max(u0, u1) + 2)))
            y0 = max(0, int(math.floor(min(v0, v1) - 2)))
            y1 = min(GRID - 1, int(math.ceil(max(v0, v1) + 2)))
            if x0 > x1 or y0 > y1:
                continue
            xs = np.arange(x0, x1 + 1, dtype=np.float32) + 0.5
            ys = np.arange(y0, y1 + 1, dtype=np.float32) + 0.5
            gx, gy = np.meshgrid(xs, ys)
            dx, dy = u1 - u0, v1 - v0
            len_sq = dx * dx + dy * dy
            if len_sq < 1e-6:
                dist = np.hypot(gx - u0, gy - v0)
            else:
                t = np.clip(((gx - u0) * dx + (gy - v0) * dy) / len_sq, 0.0, 1.0)
                dist = np.hypot(gx - (u0 + t * dx), gy - (v0 + t * dy))
            val = np.clip(1.55 - dist, 0.0, 1.0)
            sub = ch0[y0:y1 + 1, x0:x1 + 1]
            np.maximum(sub, val, out=sub)

    # Channel 1: Endpoints & sharp turning corners (radius=2.1)
    keypoints = []
    for ms in mapped:
        keypoints.append(ms[0])
        keypoints.append(ms[-1])
        res = [ms[0]]
        acc = 0.0
        px, py = ms[0]
        for nx, ny in ms[1:]:
            seg = math.hypot(nx - px, ny - py)
            if seg < 1e-4:
                continue
            while acc + seg >= 3.0:
                t = (3.0 - acc) / seg
                px += (nx - px) * t
                py += (ny - py) * t
                res.append((px, py))
                seg = math.hypot(nx - px, ny - py)
                acc = 0.0
            acc += seg
            px, py = nx, ny
        if math.hypot(res[-1][0] - ms[-1][0], res[-1][1] - ms[-1][1]) > 0.8:
            res.append(ms[-1])
        for i in range(1, len(res) - 1):
            ax, ay = res[i][0] - res[i - 1][0], res[i][1] - res[i - 1][1]
            bx, by = res[i + 1][0] - res[i][0], res[i + 1][1] - res[i][1]
            la, lb = math.hypot(ax, ay), math.hypot(bx, by)
            if la > 1e-4 and lb > 1e-4:
                if (ax * bx + ay * by) / (la * lb) < 0.72:
                    keypoints.append(res[i])

    for ku, kv in keypoints:
        x0 = max(0, int(math.floor(ku - 3)))
        x1 = min(GRID - 1, int(math.ceil(ku + 3)))
        y0 = max(0, int(math.floor(kv - 3)))
        y1 = min(GRID - 1, int(math.ceil(kv + 3)))
        if x0 > x1 or y0 > y1:
            continue
        xs = np.arange(x0, x1 + 1, dtype=np.float32) + 0.5
        ys = np.arange(y0, y1 + 1, dtype=np.float32) + 0.5
        gx, gy = np.meshgrid(xs, ys)
        dist = np.hypot(gx - ku, gy - kv)
        val = np.clip((2.1 - dist) / 2.1, 0.0, 1.0)
        sub = ch1[y0:y1 + 1, x0:x1 + 1]
        np.maximum(sub, val, out=sub)

    return np.stack([ch0, ch1], axis=0)


# === Realistic Hand-Written Glyph Primitives ===

def bezier2(p0, p1, p2, steps=12):
    pts = []
    for k in range(steps + 1):
        t = k / steps
        mt = 1.0 - t
        pts.append((mt * mt * p0[0] + 2 * mt * t * p1[0] + t * t * p2[0],
                    mt * mt * p0[1] + 2 * mt * t * p1[1] + t * t * p2[1]))
    return pts


def bezier3(p0, p1, p2, p3, steps=16):
    pts = []
    for k in range(steps + 1):
        t = k / steps
        mt = 1.0 - t
        pts.append((mt**3 * p0[0] + 3 * mt**2 * t * p1[0] + 3 * mt * t**2 * p2[0] + t**3 * p3[0],
                    mt**3 * p0[1] + 3 * mt**2 * t * p1[1] + 3 * mt * t**2 * p2[1] + t**3 * p3[1]))
    return pts


def line_pts(p0, p1, steps=10):
    return [(p0[0] + (p1[0] - p0[0]) * k / steps, p0[1] + (p1[1] - p0[1]) * k / steps) for k in range(steps + 1)]


def arc_pts(cx, cy, rx, ry, a0, a1, steps=18):
    return [(cx + math.cos(a0 + (a1 - a0) * k / steps) * rx,
             cy + math.sin(a0 + (a1 - a0) * k / steps) * ry) for k in range(steps + 1)]


def augment_strokes(rng, strokes, max_rot=14.0, max_shear=0.20, jitter=0.028):
    ang = math.radians(rng.uniform(-max_rot, max_rot))
    ca, sa = math.cos(ang), math.sin(ang)
    shx = rng.uniform(-max_shear, max_shear)
    sx = rng.uniform(0.84, 1.18)
    sy = rng.uniform(0.86, 1.16)
    out = []
    for st in strokes:
        bow_x = rng.uniform(-0.04, 0.04)
        bow_y = rng.uniform(-0.04, 0.04)
        n = max(1, len(st) - 1)
        pts = []
        for idx, (x, y) in enumerate(st):
            t = idx / n
            b = math.sin(math.pi * t)
            x1 = (x + bow_x * b + rng.gauss(0, jitter)) * sx
            y1 = (y + bow_y * b + rng.gauss(0, jitter)) * sy
            x2 = x1 + shx * y1
            xr = x2 * ca - y1 * sa
            yr = x2 * sa + y1 * ca
            pts.append((xr, yr))
        out.append(pts)
    return out


# === 29-Class Handwritten Math Glyph Generators (coords roughly in [-1, 1]) ===

def gen_char(rng, token):
    if token == "0":
        rx = rng.uniform(0.42, 0.65)
        ry = rng.uniform(0.82, 1.05)
        a0 = rng.uniform(-math.pi / 2 - 0.5, -math.pi / 2 + 0.5)
        span = (2 * math.pi + rng.uniform(-0.35, 0.40)) * rng.choice([-1, 1])
        st = [arc_pts(0, 0, rx, ry, a0, a0 + span, 24)]
        return augment_strokes(rng, st, max_rot=14)

    if token == "o":
        rx = rng.uniform(0.68, 0.96)
        ry = rng.uniform(0.66, 0.96)
        a0 = rng.uniform(0, 2 * math.pi)
        span = (2 * math.pi + rng.uniform(-0.35, 0.35)) * rng.choice([-1, 1])
        st = [arc_pts(0, 0, rx, ry, a0, a0 + span, 24)]
        return augment_strokes(rng, st, max_rot=18)

    if token == "1":
        style = rng.random()
        if style < 0.50:
            st = [line_pts((rng.uniform(-0.05, 0.08), -0.9), (rng.uniform(-0.08, 0.05), 0.9), 12)]
        elif style < 0.80:
            st = [line_pts((-0.30, -0.55), (0.04, -0.9), 6) + line_pts((0.04, -0.9), (0.0, 0.9), 12)]
        else:
            st = [
                line_pts((-0.28, -0.55), (0.04, -0.9), 6) + line_pts((0.04, -0.9), (0.0, 0.9), 12),
                line_pts((-0.32, 0.9), (0.35, 0.9), 8),
            ]
        return augment_strokes(rng, st, max_rot=10, max_shear=0.14)

    if token == "2":
        style = rng.random()
        if style < 0.65:
            top = arc_pts(0.0, -0.45, 0.52, 0.45, math.radians(-160), math.radians(35), 14)
            diag = bezier2(top[-1], (0.20, 0.25), (-0.58, 0.88), 10)
            base = line_pts((-0.58, 0.88), (0.62, 0.88 + rng.uniform(-0.1, 0.08)), 10)
            st = [top + diag[1:] + base[1:]]
        elif style < 0.85:
            # Looped bottom 2
            top = arc_pts(0.0, -0.45, 0.50, 0.45, math.radians(-155), math.radians(40), 14)
            diag = line_pts(top[-1], (-0.52, 0.85), 10)
            loop = arc_pts(-0.36, 0.72, 0.20, 0.18, math.radians(150), math.radians(-20), 10)
            base = bezier2(loop[-1], (0.1, 0.92), (0.64, 0.84), 8)
            st = [top + diag[1:] + loop[1:] + base[1:]]
        else:
            # Sharp Z-like 2
            st = [line_pts((-0.48, -0.82), (0.50, -0.82), 8) +
                  line_pts((0.50, -0.82), (-0.52, 0.86), 12)[1:] +
                  line_pts((-0.52, 0.86), (0.58, 0.86), 8)[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "3":
        a1 = arc_pts(-0.05, -0.46, 0.52, 0.42, math.radians(-150), math.radians(85), 14)
        a2 = arc_pts(-0.02, 0.42, 0.56, 0.46, math.radians(-85), math.radians(160), 14)
        st = [a1 + a2[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "4":
        if rng.random() < 0.55:
            # Open-top 4
            s1 = line_pts((-0.48, -0.88), (-0.52, 0.14), 10) + line_pts((-0.52, 0.14), (0.62, 0.12), 10)[1:]
            s2 = line_pts((0.22, -0.88), (0.20, 0.92), 12)
            st = [s1, s2]
        else:
            # Closed triangle 4
            s1 = line_pts((0.24, -0.88), (-0.58, 0.18), 10) + line_pts((-0.58, 0.18), (0.64, 0.16), 10)[1:]
            s2 = line_pts((0.24, -0.88), (0.22, 0.92), 12)
            st = [s1, s2]
        return augment_strokes(rng, st, max_rot=12)

    if token == "5":
        if rng.random() < 0.65:
            # 2-stroke 5 (most common in China!)
            belly = line_pts((-0.38, -0.82), (-0.44, -0.05), 8) + \
                    arc_pts(-0.04, 0.36, 0.54, 0.52, math.radians(-120), math.radians(165), 16)[1:]
            bar = line_pts((-0.40, -0.84), (0.55, -0.84 + rng.uniform(-0.08, 0.08)), 8)
            st = [belly, bar]
        else:
            # 1-stroke 5
            st = [line_pts((0.52, -0.84), (-0.42, -0.84), 8) +
                  line_pts((-0.42, -0.84), (-0.45, -0.04), 8)[1:] +
                  arc_pts(-0.02, 0.36, 0.54, 0.52, math.radians(-120), math.radians(165), 16)[1:]]
        return augment_strokes(rng, st, max_rot=12)

    if token == "6":
        stem = bezier2((0.32, -0.88), (-0.52, -0.50), (-0.50, 0.35), 14)
        loop = arc_pts(0.0, 0.36, 0.50, 0.48, math.radians(180), math.radians(-175), 18)
        st = [stem + loop[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "7":
        s1 = line_pts((-0.52, -0.84), (0.54, -0.84), 8) + line_pts((0.54, -0.84), (-0.12, 0.90), 14)[1:]
        st = [s1]
        if rng.random() < 0.35:
            st.append(line_pts((-0.24, 0.05), (0.42, 0.02), 8))
        elif rng.random() < 0.35:
            # Small top-left hook
            st = [line_pts((-0.54, -0.58), (-0.52, -0.84), 5) + s1[1:]]
        return augment_strokes(rng, st, max_rot=12)

    if token == "8":
        if rng.random() < 0.70:
            # Continuous figure-8
            pts = []
            for k in range(36):
                t = 2 * math.pi * k / 35.0
                pts.append((math.sin(t) * 0.52, -math.cos(t) * 0.46 + (0.44 if t > math.pi else -0.44) * 0.0 + math.sin(2 * t) * 0.0))
            # True Lissajous figure-8: x = 0.52*sin(2t), y = -0.88*cos(t)
            pts = [(0.52 * math.sin(2 * math.pi * k / 35.0 * 1.0) * math.cos(math.pi * k / 35.0),
                    -0.88 * math.cos(2 * math.pi * k / 35.0)) for k in range(37)]
            # Cleaner two-circle continuous 8
            top = arc_pts(0.0, -0.44, 0.44, 0.42, math.radians(90), math.radians(450), 16)
            bot = arc_pts(0.0, 0.44, 0.50, 0.44, math.radians(-90), math.radians(-450), 16)
            st = [top + bot[1:]]
        else:
            st = [arc_pts(0.0, -0.44, 0.44, 0.42, 0, 2 * math.pi, 18),
                  arc_pts(0.0, 0.44, 0.50, 0.44, 0, 2 * math.pi, 18)]
        return augment_strokes(rng, st, max_rot=12)

    if token == "9":
        loop = arc_pts(-0.04, -0.40, 0.46, 0.44, math.radians(0), math.radians(-360), 18)
        tail = bezier2((0.42, -0.40), (0.34, 0.35), (-0.15 if rng.random() < 0.5 else 0.15, 0.90), 12)
        st = [loop + tail[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "x":
        style = rng.random()
        if style < 0.55:
            # Classic cross x
            st = [line_pts((-0.62, -0.68), (0.62, 0.68), 10),
                  line_pts((0.62, -0.68), (-0.62, 0.68), 10)]
        else:
            # Cursive math x: )(
            left_c = arc_pts(-0.46, 0.0, 0.42, 0.68, math.radians(-75), math.radians(75), 14)
            right_c = arc_pts(0.46, 0.0, 0.42, 0.68, math.radians(105), math.radians(255), 14)
            st = [left_c, right_c]
        return augment_strokes(rng, st, max_rot=14)

    if token == "y":
        style = rng.random()
        if style < 0.55:
            # 2-stroke y
            st = [line_pts((-0.55, -0.78), (0.04, 0.12), 10),
                  line_pts((0.55, -0.78), (-0.36, 0.92), 14)]
        else:
            # Cursive U-shaped y with tail
            u_part = bezier3((-0.52, -0.72), (-0.50, 0.25), (0.28, 0.25), (0.42, -0.72), 16)
            tail = bezier2((0.42, -0.72), (0.28, 0.55), (-0.32, 0.92), 14)
            st = [u_part + tail[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "a":
        # Single-story math 'a' (circle + right vertical tail with small hook)
        loop = arc_pts(-0.06, 0.05, 0.48, 0.54, math.radians(-30), math.radians(-370), 18)
        tail = bezier2((0.40, -0.45), (0.38, 0.35), (0.58, 0.60), 10)
        if rng.random() < 0.5:
            st = [loop + tail[1:]]
        else:
            st = [loop, tail]
        return augment_strokes(rng, st, max_rot=14)

    if token == "b":
        stem = line_pts((-0.42, -0.92), (-0.42, 0.84), 12)
        belly = arc_pts(0.0, 0.32, 0.48, 0.50, math.radians(-135), math.radians(150), 18)
        if rng.random() < 0.5:
            st = [stem + belly[1:]]
        else:
            st = [stem, belly]
        return augment_strokes(rng, st, max_rot=12)

    if token == "c":
        a0 = math.radians(rng.uniform(-62, -28))
        a1 = math.radians(rng.uniform(-330, -292))
        st = [arc_pts(0.08, 0.0, 0.58, 0.68, a0, a1, 20)]
        return augment_strokes(rng, st, max_rot=16)

    if token == "k":
        stem = line_pts((-0.44, -0.92), (-0.44, 0.88), 12)
        if rng.random() < 0.55:
            arm = line_pts((0.48, -0.35), (-0.38, 0.18), 8) + line_pts((-0.38, 0.18), (0.54, 0.86), 10)[1:]
            st = [stem, arm]
        else:
            st = [stem, line_pts((0.46, -0.32), (-0.38, 0.22), 8), line_pts((-0.24, 0.14), (0.54, 0.86), 10)]
        return augment_strokes(rng, st, max_rot=12)

    if token == "s":
        p0 = (0.46, -0.58)
        p1 = (-0.58, -0.82)
        p2 = (-0.48, -0.05)
        p3 = (0.04, 0.02)
        p4 = (0.58, 0.12)
        p5 = (0.52, 0.86)
        p6 = (-0.52, 0.66)
        st = [bezier3(p0, p1, p2, p3, 12) + bezier3(p3, p4, p5, p6, 12)[1:]]
        return augment_strokes(rng, st, max_rot=14)

    if token == "i":
        stem = line_pts((0.0, -0.22), (0.02, 0.84), 10)
        if rng.random() < 0.35:
            stem = stem + line_pts((0.02, 0.84), (0.24, 0.74), 4)[1:]
        dot_x = rng.uniform(-0.14, 0.16)
        dot_y = rng.uniform(-0.88, -0.56)
        dot = arc_pts(dot_x, dot_y, 0.08, 0.08, 0, 2 * math.pi, 8) if rng.random() < 0.5 else \
              line_pts((dot_x - 0.04, dot_y - 0.05), (dot_x + 0.05, dot_y + 0.05), 4)
        st = [stem, dot]
        return augment_strokes(rng, st, max_rot=12)

    if token == "n":
        stem = line_pts((-0.46, -0.56), (-0.46, 0.68), 10)
        arch = bezier3((-0.44, -0.22), (-0.12, -0.78), (0.48, -0.68), (0.48, 0.68), 16)
        if rng.random() < 0.6:
            st = [stem + arch[1:]]
        else:
            st = [stem, arch]
        return augment_strokes(rng, st, max_rot=14)

    if token == "t":
        stem = line_pts((-0.06, -0.88), (-0.06, 0.66), 12) + bezier2((-0.06, 0.66), (0.02, 0.90), (0.42, 0.72), 8)[1:]
        bar_y = rng.uniform(-0.46, -0.18)
        bar = line_pts((-0.48, bar_y), (0.46, bar_y + rng.uniform(-0.08, 0.08)), 8)
        st = [stem, bar]
        return augment_strokes(rng, st, max_rot=12)

    if token == "+":
        st = [line_pts((-0.72, 0.0), (0.72, 0.0), 10),
              line_pts((0.0, -0.72), (0.0, 0.72), 10)]
        return augment_strokes(rng, st, max_rot=10, max_shear=0.10)

    if token == "-":
        st = [line_pts((-0.85, 0.0), (0.85, 0.0), 12)]
        return augment_strokes(rng, st, max_rot=10, max_shear=0.06)

    if token == "=":
        gap = rng.uniform(0.24, 0.44)
        st = [line_pts((-0.82, -gap), (0.82, -gap), 10),
              line_pts((-0.82, gap), (0.82, gap), 10)]
        return augment_strokes(rng, st, max_rot=10, max_shear=0.08)

    if token == "(":
        curve = rng.uniform(0.28, 0.56)
        st = [bezier2((curve, -0.92), (-curve, 0.0), (curve, 0.92), 16)]
        return augment_strokes(rng, st, max_rot=12, max_shear=0.10)

    if token == ")":
        curve = rng.uniform(0.28, 0.56)
        st = [bezier2((-curve, -0.92), (curve, 0.0), (-curve, 0.92), 16)]
        return augment_strokes(rng, st, max_rot=12, max_shear=0.10)

    if token == ".":
        r = rng.uniform(0.18, 0.35)
        st = [arc_pts(0, 0, r, r, 0, 2 * math.pi, 10)]
        return augment_strokes(rng, st, max_rot=30)

    if token == "/":
        st = [line_pts((0.55, -0.90), (-0.55, 0.90), 12)]
        return augment_strokes(rng, st, max_rot=14, max_shear=0.10)

    if token == "pi":
        # Top bar (straight or wavy ~) + 2 vertical/curved legs
        if rng.random() < 0.5:
            top = line_pts((-0.78, -0.58), (0.78, -0.58), 10)
        else:
            top = bezier3((-0.82, -0.44), (-0.30, -0.78), (0.30, -0.38), (0.82, -0.66), 14)
        leg1 = bezier2((-0.30, -0.56), (-0.32, 0.20), (-0.46, 0.82), 10)
        leg2 = bezier2((0.32, -0.56), (0.28, 0.35), (0.54 if rng.random() < 0.6 else 0.34, 0.80), 10)
        st = [top, leg1, leg2]
        return augment_strokes(rng, st, max_rot=12)

    return [line_pts((-0.5, 0), (0.5, 0), 8)]


def generate_class_batch(args):
    cls_idx, count, seed = args
    rng = random.Random(seed)
    tok = MATH_CLASSES[cls_idx]
    X = np.empty((count, 2, GRID, GRID), dtype=np.float32)
    y = np.full((count,), cls_idx, dtype=np.int64)
    for i in range(count):
        X[i] = rasterize_char_strokes(gen_char(rng, tok))
    return X, y


class MathCharCNN(nn.Module):
    def __init__(self, num_classes=len(MATH_CLASSES)):
        super().__init__()
        self.features = nn.Sequential(
            nn.Conv2d(2, 24, 3, padding=1, bias=False),
            nn.BatchNorm2d(24),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 24x24

            nn.Conv2d(24, 48, 3, padding=1, bias=False),
            nn.BatchNorm2d(48),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 12x12

            nn.Conv2d(48, 96, 3, padding=1, bias=False),
            nn.BatchNorm2d(96),
            nn.ReLU(inplace=True),
            nn.Conv2d(96, 96, 3, padding=1, bias=False),
            nn.BatchNorm2d(96),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 6x6

            nn.Conv2d(96, 128, 3, padding=1, bias=False),
            nn.BatchNorm2d(128),
            nn.ReLU(inplace=True),
            nn.AdaptiveAvgPool2d((1, 1)),
        )
        self.head = nn.Sequential(
            nn.Flatten(),
            nn.Dropout(0.15),
            nn.Linear(128, 64),
            nn.ReLU(inplace=True),
            nn.Linear(64, num_classes),
        )

    def forward(self, x):
        return self.head(self.features(x))


def main():
    t0 = time.time()
    torch.set_num_threads(min(16, os.cpu_count() or 8))
    train_per_class = 850
    val_per_class = 150
    print(f"Generating {train_per_class * len(MATH_CLASSES)} train + {val_per_class * len(MATH_CLASSES)} val samples across {len(MATH_CLASSES)} math classes...", flush=True)

    with ProcessPoolExecutor(max_workers=min(10, os.cpu_count() or 4)) as ex:
        train_parts = list(ex.map(generate_class_batch, [(c, train_per_class, 2000 + c * 41) for c in range(len(MATH_CLASSES))]))
        val_parts = list(ex.map(generate_class_batch, [(c, val_per_class, 7000 + c * 59) for c in range(len(MATH_CLASSES))]))

    X_train = np.concatenate([p[0] for p in train_parts], axis=0)
    y_train = np.concatenate([p[1] for p in train_parts], axis=0)
    X_val = np.concatenate([p[0] for p in val_parts], axis=0)
    y_val = np.concatenate([p[1] for p in val_parts], axis=0)
    print(f"Dataset ready in {time.time() - t0:.1f}s. Shape={X_train.shape}", flush=True)

    train_loader = DataLoader(TensorDataset(torch.from_numpy(X_train), torch.from_numpy(y_train)), batch_size=256, shuffle=True)
    val_loader = DataLoader(TensorDataset(torch.from_numpy(X_val), torch.from_numpy(y_val)), batch_size=256, shuffle=False)

    model = MathCharCNN(len(MATH_CLASSES))
    optimizer = torch.optim.AdamW(model.parameters(), lr=3.5e-3, weight_decay=1e-4)
    epochs = 14
    scheduler = torch.optim.lr_scheduler.CosineAnnealingLR(optimizer, T_max=epochs)
    criterion = nn.CrossEntropyLoss(label_smoothing=0.04)

    best_acc = 0.0
    best_state = None
    for ep in range(1, epochs + 1):
        model.train()
        loss_sum = 0.0
        for bx, by in train_loader:
            optimizer.zero_grad()
            loss = criterion(model(bx), by)
            loss.backward()
            optimizer.step()
            loss_sum += loss.item() * bx.size(0)
        scheduler.step()

        model.eval()
        correct, total = 0, 0
        with torch.no_grad():
            for bx, by in val_loader:
                preds = model(bx).argmax(dim=1)
                correct += (preds == by).sum().item()
                total += by.size(0)
        acc = correct / total
        print(f"Epoch {ep:02d}/{epochs} | loss={loss_sum/len(X_train):.4f} | val_acc={acc*100:.2f}% | elapsed={time.time()-t0:.1f}s", flush=True)
        if acc > best_acc:
            best_acc = acc
            best_state = {k: v.clone() for k, v in model.state_dict().items()}

    model.load_state_dict(best_state)
    model.eval()

    per_ok = [0] * len(MATH_CLASSES)
    per_tot = [0] * len(MATH_CLASSES)
    with torch.no_grad():
        for bx, by in val_loader:
            preds = model(bx).argmax(dim=1)
            for p, t in zip(preds.tolist(), by.tolist()):
                per_tot[t] += 1
                if p == t:
                    per_ok[t] += 1
    print(f"\nBest Val Acc: {best_acc*100:.2f}%")
    for idx, tok in enumerate(MATH_CLASSES):
        print(f"  {idx:02d} {tok:4s}: {per_ok[idx]}/{per_tot[idx]} ({100.0*per_ok[idx]/max(1,per_tot[idx]):.1f}%)")

    out_dir = r"e:\whiteboard\Whiteboard.App\Assets\Models"
    os.makedirs(out_dir, exist_ok=True)
    out_path = os.path.join(out_dir, "math_char_cnn.onnx")
    dummy = torch.zeros(1, 2, GRID, GRID, dtype=torch.float32)
    try:
        torch.onnx.export(model, dummy, out_path, input_names=["input"], output_names=["logits"],
                          opset_version=14, do_constant_folding=True, dynamo=False)
    except TypeError:
        torch.onnx.export(model, dummy, out_path, input_names=["input"], output_names=["logits"],
                          opset_version=14, do_constant_folding=True)
    print(f"\nExported ONNX model to {out_path} ({os.path.getsize(out_path)/1024.0:.1f} KB)")


if __name__ == "__main__":
    main()
