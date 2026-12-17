import math
import os
import random
import time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
import torch
import torch.nn as nn
from torch.utils.data import TensorDataset, DataLoader

CLASSES = [
    # 3D Solids (0..7)
    "Cube",               # 0: 正方体
    "Cuboid",             # 1: 长方体
    "Cylinder",           # 2: 圆柱
    "Cone",               # 3: 圆锥
    "Sphere",             # 4: 球体
    "TriangularPrism",    # 5: 三棱柱
    "TriangularPyramid",  # 6: 三棱锥
    "SquarePyramid",      # 7: 四棱锥
    # 2D Plane Shapes (8..18)
    "Line",               # 8: 直线
    "Circle",             # 9: 圆形
    "Ellipse",            # 10: 椭圆
    "Square",             # 11: 正方形
    "Rectangle",          # 12: 矩形
    "Triangle",           # 13: 三角形
    "Diamond",            # 14: 菱形
    "Parallelogram",      # 15: 平行四边形
    "Trapezoid",          # 16: 梯形
    "Pentagon",           # 17: 正五边形
    "Hexagon",            # 18: 正六边形
    # Rejection Class (19)
    "Unknown",            # 19: 非几何图形/乱涂
]

GRID = 64
PAD = 4.0
SPAN = 56.0  # GRID - 2 * PAD


def rasterize_strokes(strokes):
    """
    Deterministic 2-channel 64x64 rasterizer.
    EXACT formula mirrored in C# OnnxSketchClassifier.Rasterize().
    """
    ch0 = np.zeros((GRID, GRID), dtype=np.float32)
    ch1 = np.zeros((GRID, GRID), dtype=np.float32)

    all_x = []
    all_y = []
    for s in strokes:
        if len(s) >= 2:
            for x, y in s:
                all_x.append(x)
                all_y.append(y)
    if len(all_x) < 2:
        return np.stack([ch0, ch1], axis=0)

    min_x, max_x = min(all_x), max(all_x)
    min_y, max_y = min(all_y), max(all_y)
    cx = (min_x + max_x) * 0.5
    cy = (min_y + max_y) * 0.5
    scale = max(max_x - min_x, max_y - min_y, 1e-3)

    # Map strokes into [4, 60] preserving aspect ratio
    mapped_strokes = []
    for s in strokes:
        if len(s) < 2:
            continue
        ms = [(PAD + ((x - cx) / scale + 0.5) * SPAN, PAD + ((y - cy) / scale + 0.5) * SPAN) for x, y in s]
        mapped_strokes.append(ms)

    # Channel 0: Anti-aliased line raster (radius=1.35)
    for ms in mapped_strokes:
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
            dx = u1 - u0
            dy = v1 - v0
            len_sq = dx * dx + dy * dy
            if len_sq < 1e-6:
                dist = np.hypot(gx - u0, gy - v0)
            else:
                t = np.clip(((gx - u0) * dx + (gy - v0) * dy) / len_sq, 0.0, 1.0)
                dist = np.hypot(gx - (u0 + t * dx), gy - (v0 + t * dy))
            val = np.clip(1.35 - dist, 0.0, 1.0)
            sub = ch0[y0:y1 + 1, x0:x1 + 1]
            np.maximum(sub, val, out=sub)

    # Channel 1: Endpoints & sharp turning corners (radius=2.3)
    keypoints = []
    for ms in mapped_strokes:
        keypoints.append(ms[0])
        keypoints.append(ms[-1])
        # Resample at ~3.5px step to detect true turning corners robustly
        res = [ms[0]]
        acc = 0.0
        px, py = ms[0]
        for nx, ny in ms[1:]:
            seg = math.hypot(nx - px, ny - py)
            if seg < 1e-4:
                continue
            while acc + seg >= 3.5:
                t = (3.5 - acc) / seg
                px = px + (nx - px) * t
                py = py + (ny - py) * t
                res.append((px, py))
                seg = math.hypot(nx - px, ny - py)
                acc = 0.0
            acc += seg
            px, py = nx, ny
        if math.hypot(res[-1][0] - ms[-1][0], res[-1][1] - ms[-1][1]) > 1.0:
            res.append(ms[-1])

        for i in range(1, len(res) - 1):
            ax, ay = res[i][0] - res[i - 1][0], res[i][1] - res[i - 1][1]
            bx, by = res[i + 1][0] - res[i][0], res[i + 1][1] - res[i][1]
            la = math.hypot(ax, ay)
            lb = math.hypot(bx, by)
            if la > 1e-4 and lb > 1e-4:
                dot = (ax * bx + ay * by) / (la * lb)
                if dot < 0.78:  # turn > ~38.7 deg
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
        val = np.clip((2.3 - dist) / 2.3, 0.0, 1.0)
        sub = ch1[y0:y1 + 1, x0:x1 + 1]
        np.maximum(sub, val, out=sub)

    return np.stack([ch0, ch1], axis=0)


# === Realistic Hand-Drawn Stroke Primitives ===

def hand_segment(rng, p0, p1, bow_amp=0.035, jitter=0.012, overshoot=0.03, dashed=False):
    """Generates one (or several if dashed) hand-drawn straight-ish stroke(s) between p0 and p1."""
    x0, y0 = p0
    x1, y1 = p1
    dx, dy = x1 - x0, y1 - y0
    length = math.hypot(dx, dy)
    if length < 1e-5:
        return []
    nx, ny = -dy / length, dx / length

    # Random overshoot/undershoot at endpoints
    o0 = rng.uniform(-overshoot, overshoot) * length
    o1 = rng.uniform(-overshoot, overshoot) * length
    ux, uy = dx / length, dy / length
    sx, sy = x0 - ux * o0, y0 - uy * o0
    ex, ey = x1 + ux * o1, y1 + uy * o1

    bow = rng.uniform(-bow_amp, bow_amp) * length
    phase = rng.uniform(-0.3, 0.3)

    if dashed:
        n_dashes = rng.randint(3, 6)
        strokes = []
        for d in range(n_dashes):
            t0 = d / n_dashes
            t1 = min(1.0, t0 + rng.uniform(0.45, 0.65) / n_dashes)
            pts = []
            for k in range(4):
                t = t0 + (t1 - t0) * (k / 3.0)
                b = bow * math.sin(math.pi * t)
                px = sx + (ex - sx) * t + nx * b + rng.gauss(0, jitter * 0.6)
                py = sy + (ey - sy) * t + ny * b + rng.gauss(0, jitter * 0.6)
                pts.append((px, py))
            strokes.append(pts)
        return strokes

    steps = max(6, int(length * 14))
    pts = []
    for k in range(steps + 1):
        t = k / steps
        b = bow * math.sin(math.pi * t + phase)
        px = sx + (ex - sx) * t + nx * b + rng.gauss(0, jitter)
        py = sy + (ey - sy) * t + ny * b + rng.gauss(0, jitter)
        pts.append((px, py))
    return [pts]


def hand_polygon(rng, verts, closed=True, round_corners=0.0, split_prob=0.35, bow_amp=0.035, jitter=0.012):
    """
    Draws a polygon either as 1 continuous hand-drawn stroke (with optional realistic corner rounding
    like mouse-drawn rectangles/cuboids!) or split into individual edge strokes.
    """
    n = len(verts)
    if rng.random() < split_prob:
        strokes = []
        count = n if closed else n - 1
        for i in range(count):
            a = verts[i]
            b = verts[(i + 1) % n]
            strokes.extend(hand_segment(rng, a, b, bow_amp=bow_amp, jitter=jitter))
        return strokes

    # Single continuous stroke (possibly with rounded corners & slight gap/overshoot at closure)
    pts_list = list(verts)
    if closed:
        # Randomize starting vertex and winding direction
        shift = rng.randrange(n)
        pts_list = pts_list[shift:] + pts_list[:shift]
        if rng.random() < 0.5:
            pts_list = pts_list[::-1]

    # Build vertices with optional Bezier corner rounding
    out = []
    count = n if closed else n - 1
    for i in range(count):
        a = pts_list[i]
        b = pts_list[(i + 1) % n]
        c = pts_list[(i + 2) % n] if (closed or i + 2 < n) else None
        r_prev = round_corners if (closed or i > 0) else 0.0
        r_next = round_corners if (c is not None) else 0.0

        p_start = (a[0] + (b[0] - a[0]) * r_prev, a[1] + (b[1] - a[1]) * r_prev)
        p_end = (b[0] - (b[0] - a[0]) * r_next, b[1] - (b[1] - a[1]) * r_next)
        seg_len = math.hypot(p_end[0] - p_start[0], p_end[1] - p_start[1])
        bow = rng.uniform(-bow_amp, bow_amp) * max(seg_len, 0.1)
        nx = -(p_end[1] - p_start[1]) / max(seg_len, 1e-5)
        ny = (p_end[0] - p_start[0]) / max(seg_len, 1e-5)

        steps = max(4, int(seg_len * 12))
        for k in range(steps):
            t = k / steps
            w = bow * math.sin(math.pi * t)
            out.append((
                p_start[0] + (p_end[0] - p_start[0]) * t + nx * w + rng.gauss(0, jitter),
                p_start[1] + (p_end[1] - p_start[1]) * t + ny * w + rng.gauss(0, jitter),
            ))

        # Rounded corner arc into next edge
        if r_next > 1e-4 and c is not None:
            p_after = (b[0] + (c[0] - b[0]) * r_next, b[1] + (c[1] - b[1]) * r_next)
            for k in range(5):
                t = k / 4.0
                # Quadratic Bezier (p_end -> b -> p_after)
                mt = 1.0 - t
                qx = mt * mt * p_end[0] + 2 * mt * t * b[0] + t * t * p_after[0]
                qy = mt * mt * p_end[1] + 2 * mt * t * b[1] + t * t * p_after[1]
                out.append((qx + rng.gauss(0, jitter * 0.7), qy + rng.gauss(0, jitter * 0.7)))

    if closed and len(out) > 4:
        # Realistic slight gap or slight overshoot at the end of a hand-drawn closed stroke
        mode = rng.random()
        if mode < 0.22:
            # Slight gap (stop 2..4 points early)
            cut = rng.randint(1, min(4, len(out) // 5))
            out = out[:-cut]
        elif mode < 0.55:
            # Exact close
            out.append((out[0][0] + rng.gauss(0, jitter), out[0][1] + rng.gauss(0, jitter)))
        else:
            # Slight overshoot
            extra = rng.randint(2, min(6, len(out) // 4))
            for k in range(extra):
                out.append((out[k][0] + rng.gauss(0, jitter * 1.4), out[k][1] + rng.gauss(0, jitter * 1.4)))
    elif not closed:
        out.append(pts_list[-1])

    return [out]


def hand_ellipse(rng, cx, cy, rx, ry, start_ang=0.0, end_ang=2 * math.pi, jitter=0.012, wobble=0.045, dashed=False):
    """Generates a realistic hand-drawn circle, ellipse, or arc with organic radial wobble."""
    freq1 = rng.choice([2, 3])
    amp1 = rng.uniform(-wobble, wobble)
    phase1 = rng.uniform(0, 2 * math.pi)
    amp2 = rng.uniform(-wobble * 0.6, wobble * 0.6)
    phase2 = rng.uniform(0, 2 * math.pi)

    if dashed:
        span = end_ang - start_ang
        n_dashes = rng.randint(3, 6)
        strokes = []
        for d in range(n_dashes):
            a0 = start_ang + span * (d / n_dashes)
            a1 = start_ang + span * min(1.0, (d + rng.uniform(0.45, 0.65)) / n_dashes)
            pts = []
            for k in range(4):
                a = a0 + (a1 - a0) * (k / 3.0)
                r_mod = 1.0 + amp1 * math.sin(freq1 * a + phase1) + amp2 * math.cos(2 * a + phase2)
                pts.append((cx + math.cos(a) * rx * r_mod + rng.gauss(0, jitter * 0.6),
                            cy + math.sin(a) * ry * r_mod + rng.gauss(0, jitter * 0.6)))
            strokes.append(pts)
        return strokes

    # Random start angle & slight gap/overshoot for full closed loops
    is_full = abs((end_ang - start_ang) - 2 * math.pi) < 0.05
    if is_full:
        a0 = rng.uniform(0, 2 * math.pi)
        gap_or_over = rng.uniform(-0.28, 0.35)
        direction = rng.choice([-1.0, 1.0])
        a1 = a0 + direction * (2 * math.pi + gap_or_over)
    else:
        a0, a1 = start_ang, end_ang
        if rng.random() < 0.5:
            a0, a1 = a1, a0

    steps = max(14, int(abs(a1 - a0) * 10))
    pts = []
    for k in range(steps + 1):
        a = a0 + (a1 - a0) * (k / steps)
        r_mod = 1.0 + amp1 * math.sin(freq1 * a + phase1) + amp2 * math.cos(2 * a + phase2)
        pts.append((cx + math.cos(a) * rx * r_mod + rng.gauss(0, jitter),
                    cy + math.sin(a) * ry * r_mod + rng.gauss(0, jitter)))
    return [pts]


def rotate_strokes(strokes, angle_rad):
    if abs(angle_rad) < 1e-4:
        return strokes
    c, s = math.cos(angle_rad), math.sin(angle_rad)
    return [[(x * c - y * s, x * s + y * c) for x, y in st] for st in strokes]


def project_3d(pts3d, yaw_rad, pitch_rad):
    cy, sy = math.cos(yaw_rad), math.sin(yaw_rad)
    cp, sp = math.cos(pitch_rad), math.sin(pitch_rad)
    out = []
    for x, y, z in pts3d:
        x1 = x * cy - y * sy
        y1 = x * sy + y * cy
        z1 = z
        y2 = y1 * cp - z1 * sp
        z2 = y1 * sp + z1 * cp
        out.append((x1, -z2, y2))
    return out


# === 20-Class Realistic Hand-Drawn Sample Generators ===

def gen_box_3d(rng, is_cuboid):
    style = rng.random()
    round_c = rng.uniform(0.0, 0.16) if rng.random() < 0.55 else 0.0
    bow = rng.uniform(0.015, 0.05)
    jit = rng.uniform(0.006, 0.022)

    if is_cuboid:
        shape_type = rng.choice(["wide", "tall", "deep"])
        if shape_type == "wide":
            w = rng.uniform(1.55, 2.55)
            h = rng.uniform(0.70, 1.05)
            d = rng.uniform(0.65, 1.15)
        elif shape_type == "tall":
            w = rng.uniform(0.65, 1.05)
            h = rng.uniform(1.55, 2.55)
            d = rng.uniform(0.65, 1.15)
        else:
            w = rng.uniform(0.80, 1.25)
            h = rng.uniform(0.70, 1.10)
            d = rng.uniform(1.65, 2.50)
    else:
        base = 1.0
        w = base * rng.uniform(0.90, 1.12)
        h = base * rng.uniform(0.90, 1.12)
        d = base * rng.uniform(0.88, 1.12)

    strokes = []
    if style < 0.58:
        # Oblique projection (most common human blackboard drawing!)
        # Front rectangle + shifted back rectangle (full wireframe, dashed back, or 9 visible edges)
        dir_x = rng.choice([-1.0, 1.0])
        dir_y = rng.choice([-1.0, 1.0]) if rng.random() < 0.25 else -1.0
        dx = dir_x * d * rng.uniform(0.32, 0.58)
        dy = dir_y * d * rng.uniform(0.24, 0.50)
        f = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
        b = [(x + dx, y + dy) for x, y in f]

        sub = rng.random()
        if sub < 0.42:
            # Double rectangle + 4 connectors (wireframe, optionally dashed back)
            strokes.extend(hand_polygon(rng, f, True, round_corners=round_c, split_prob=0.35, bow_amp=bow, jitter=jit))
            use_dash = rng.random() < 0.35
            if use_dash:
                for i in range(4):
                    strokes.extend(hand_segment(rng, b[i], b[(i + 1) % 4], bow_amp=bow, jitter=jit, dashed=(i in (2, 3))))
            else:
                strokes.extend(hand_polygon(rng, b, True, round_corners=round_c, split_prob=0.35, bow_amp=bow, jitter=jit))
            for i in range(4):
                is_hidden = (dir_x > 0 and dir_y < 0 and i == 3) or (dir_x < 0 and dir_y < 0 and i == 2)
                strokes.extend(hand_segment(rng, f[i], b[i], bow_amp=bow, jitter=jit, dashed=(use_dash and is_hidden)))
        else:
            # 9 visible edges only (front face + visible top + visible side)
            strokes.extend(hand_polygon(rng, f, True, round_corners=round_c, split_prob=0.35, bow_amp=bow, jitter=jit))
            if dir_x > 0 and dir_y < 0:
                strokes.extend(hand_polygon(rng, [f[0], b[0], b[1], f[1]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
                strokes.extend(hand_polygon(rng, [b[1], b[2], f[2]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
            elif dir_x < 0 and dir_y < 0:
                strokes.extend(hand_polygon(rng, [f[1], b[1], b[0], f[0]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
                strokes.extend(hand_polygon(rng, [b[0], b[3], f[3]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
            elif dir_x > 0 and dir_y > 0:
                strokes.extend(hand_polygon(rng, [f[3], b[3], b[2], f[2]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
                strokes.extend(hand_polygon(rng, [b[2], b[1], f[1]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
            else:
                strokes.extend(hand_polygon(rng, [f[2], b[2], b[3], f[3]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
                strokes.extend(hand_polygon(rng, [b[3], b[0], f[0]], closed=False, round_corners=round_c * 0.5, split_prob=0.4, bow_amp=bow, jitter=jit))
    else:
        # True 3D isometric/perspective projection from arbitrary yaw & pitch (covers Hexagon+Y & rotated cuboids!)
        hx, hy, hz = w * 0.5, d * 0.5, h * 0.5
        verts3 = [
            (-hx, -hy, -hz), (hx, -hy, -hz), (hx, hy, -hz), (-hx, hy, -hz),
            (-hx, -hy,  hz), (hx, -hy,  hz), (hx, hy,  hz), (-hx, hy,  hz),
        ]
        edges = [
            (0, 1), (1, 2), (2, 3), (3, 0),
            (4, 5), (5, 6), (6, 7), (7, 4),
            (0, 4), (1, 5), (2, 6), (3, 7),
        ]
        yaw = math.radians(rng.uniform(22, 68) * rng.choice([-1, 1]))
        pitch = math.radians(rng.uniform(16, 40) * rng.choice([-1, 1]))
        proj = project_3d(verts3, yaw, pitch)
        # Find farthest vertex (hidden in opaque view)
        hidden_v = max(range(8), key=lambda idx: proj[idx][2])
        show_hidden = rng.random() < 0.45
        dash_hidden = rng.random() < 0.65

        for a, b_idx in edges:
            is_h = (a == hidden_v or b_idx == hidden_v)
            if is_h and not show_hidden:
                continue
            strokes.extend(hand_segment(rng, proj[a][:2], proj[b_idx][:2],
                                        bow_amp=bow, jitter=jit, dashed=(is_h and dash_hidden)))

    return rotate_strokes(strokes, math.radians(rng.uniform(-12, 12)))


def gen_cylinder(rng):
    rx = rng.uniform(0.45, 0.85)
    ry = rx * rng.uniform(0.22, 0.48)
    h = rng.uniform(1.1, 2.2)
    jit = rng.uniform(0.006, 0.02)
    bow = rng.uniform(0.015, 0.04)

    strokes = []
    # Top ellipse
    strokes.extend(hand_ellipse(rng, 0, -h / 2, rx, ry, jitter=jit))
    # Two vertical sides
    strokes.extend(hand_segment(rng, (-rx, -h / 2), (-rx, h / 2), bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, (rx, -h / 2), (rx, h / 2), bow_amp=bow, jitter=jit))
    # Bottom: full ellipse, front arc only, or front arc + dashed back arc
    mode = rng.random()
    if mode < 0.40:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, jitter=jit))
    elif mode < 0.78:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, 0.0, math.pi, jitter=jit))
    else:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, 0.0, math.pi, jitter=jit))
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, math.pi, 2 * math.pi, jitter=jit, dashed=True))

    # 20% chance of lying horizontally!
    rot = math.radians(rng.uniform(-14, 14) + (90 if rng.random() < 0.20 else 0))
    return rotate_strokes(strokes, rot)


def gen_cone(rng):
    rx = rng.uniform(0.55, 0.90)
    ry = rx * rng.uniform(0.22, 0.48)
    h = rng.uniform(1.2, 2.2)
    jit = rng.uniform(0.006, 0.02)
    bow = rng.uniform(0.015, 0.04)

    apex = (rng.uniform(-0.12, 0.12), -h / 2)
    strokes = []
    if rng.random() < 0.45:
        strokes.extend(hand_polygon(rng, [(-rx, h / 2), apex, (rx, h / 2)], closed=False, split_prob=0.5, bow_amp=bow, jitter=jit))
    else:
        strokes.extend(hand_segment(rng, apex, (-rx, h / 2), bow_amp=bow, jitter=jit))
        strokes.extend(hand_segment(rng, apex, (rx, h / 2), bow_amp=bow, jitter=jit))

    mode = rng.random()
    if mode < 0.42:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, jitter=jit))
    elif mode < 0.78:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, 0.0, math.pi, jitter=jit))
    else:
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, 0.0, math.pi, jitter=jit))
        strokes.extend(hand_ellipse(rng, 0, h / 2, rx, ry, math.pi, 2 * math.pi, jitter=jit, dashed=True))

    rot = math.radians(rng.uniform(-16, 16) + (180 if rng.random() < 0.12 else 0))
    return rotate_strokes(strokes, rot)


def gen_sphere(rng):
    r = rng.uniform(0.85, 1.15)
    rx = r * rng.uniform(0.92, 1.08)
    ry = r * rng.uniform(0.92, 1.08)
    jit = rng.uniform(0.006, 0.02)

    strokes = []
    strokes.extend(hand_ellipse(rng, 0, 0, rx, ry, jitter=jit))
    eq_ry = ry * rng.uniform(0.20, 0.44)
    mode = rng.random()
    if mode < 0.40:
        strokes.extend(hand_ellipse(rng, 0, 0, rx * 0.98, eq_ry, jitter=jit))
    elif mode < 0.72:
        strokes.extend(hand_ellipse(rng, 0, 0, rx * 0.98, eq_ry, 0.0, math.pi, jitter=jit))
        if rng.random() < 0.65:
            strokes.extend(hand_ellipse(rng, 0, 0, rx * 0.98, eq_ry, math.pi, 2 * math.pi, jitter=jit, dashed=True))
    else:
        # Both equator and meridian!
        strokes.extend(hand_ellipse(rng, 0, 0, rx * 0.98, eq_ry, 0.0, math.pi, jitter=jit))
        strokes.extend(hand_ellipse(rng, 0, 0, rx * rng.uniform(0.22, 0.42), ry * 0.98, -math.pi / 2, math.pi / 2, jitter=jit))

    return rotate_strokes(strokes, math.radians(rng.uniform(-20, 20)))


def gen_triangular_prism(rng):
    bow = rng.uniform(0.015, 0.045)
    jit = rng.uniform(0.006, 0.02)
    strokes = []

    if rng.random() < 0.55:
        # Horizontal tent-style triangular prism
        w = rng.uniform(0.9, 1.3)
        h = rng.uniform(0.8, 1.3)
        dx = rng.uniform(0.5, 1.1) * rng.choice([-1, 1])
        dy = -rng.uniform(0.25, 0.65)
        t1 = [(-w / 2, h / 2), (w / 2, h / 2), (rng.uniform(-0.18, 0.18), -h / 2)]
        t2 = [(x + dx, y + dy) for x, y in t1]
        strokes.extend(hand_polygon(rng, t1, True, split_prob=0.4, bow_amp=bow, jitter=jit))
        use_dash = rng.random() < 0.4
        if rng.random() < 0.65:
            strokes.extend(hand_polygon(rng, t2, True, split_prob=0.4, bow_amp=bow, jitter=jit))
        else:
            # Opaque back triangle (only 1 visible back edge)
            if dx > 0:
                strokes.extend(hand_segment(rng, t2[1], t2[2], bow_amp=bow, jitter=jit))
            else:
                strokes.extend(hand_segment(rng, t2[0], t2[2], bow_amp=bow, jitter=jit))
        for i in range(3):
            is_h = (dx > 0 and i == 0) or (dx < 0 and i == 1)
            if is_h and rng.random() < 0.35:
                continue
            strokes.extend(hand_segment(rng, t1[i], t2[i], bow_amp=bow, jitter=jit, dashed=(use_dash and is_h)))
    else:
        # Upright vertical triangular prism
        r = rng.uniform(0.65, 0.95)
        h = rng.uniform(1.2, 2.0)
        angles = [math.radians(a + rng.uniform(-12, 12)) for a in (20, 155, 265)]
        top = [(math.cos(a) * r, -h / 2 + math.sin(a) * r * 0.42) for a in angles]
        bot = [(x, y + h) for x, y in top]
        strokes.extend(hand_polygon(rng, top, True, split_prob=0.4, bow_amp=bow, jitter=jit))
        use_dash = rng.random() < 0.45
        strokes.extend(hand_segment(rng, bot[0], bot[1], bow_amp=bow, jitter=jit))
        strokes.extend(hand_segment(rng, bot[1], bot[2], bow_amp=bow, jitter=jit, dashed=use_dash))
        strokes.extend(hand_segment(rng, bot[2], bot[0], bow_amp=bow, jitter=jit, dashed=use_dash))
        for i in range(3):
            strokes.extend(hand_segment(rng, top[i], bot[i], bow_amp=bow, jitter=jit, dashed=(use_dash and i == 2)))

    return rotate_strokes(strokes, math.radians(rng.uniform(-14, 14)))


def gen_triangular_pyramid(rng):
    bow = rng.uniform(0.015, 0.045)
    jit = rng.uniform(0.006, 0.02)
    h = rng.uniform(1.3, 2.0)
    apex = (rng.uniform(-0.22, 0.22), -h * 0.55)
    a = (-rng.uniform(0.65, 1.0), h * 0.35 + rng.uniform(-0.1, 0.1))
    b = (rng.uniform(0.65, 1.0), h * 0.30 + rng.uniform(-0.1, 0.1))
    c = (rng.uniform(-0.28, 0.32), h * 0.62 + rng.uniform(-0.08, 0.1))

    strokes = []
    strokes.extend(hand_segment(rng, apex, a, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, apex, b, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, apex, c, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, a, c, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, c, b, bow_amp=bow, jitter=jit))
    if rng.random() < 0.80:
        strokes.extend(hand_segment(rng, a, b, bow_amp=bow, jitter=jit, dashed=(rng.random() < 0.55)))
    return rotate_strokes(strokes, math.radians(rng.uniform(-15, 15)))


def gen_square_pyramid(rng):
    bow = rng.uniform(0.015, 0.045)
    jit = rng.uniform(0.006, 0.02)
    h = rng.uniform(1.2, 2.0)
    w = rng.uniform(1.1, 1.6)
    skew = rng.uniform(0.28, 0.55) * rng.choice([-1, 1])
    depth = rng.uniform(0.35, 0.60)
    apex = (rng.uniform(-0.18, 0.18), -h * 0.55)
    a = (-w * 0.5, h * 0.5)
    b = (w * 0.5 - abs(skew) * 0.2, h * 0.5)
    c = (b[0] + skew, h * 0.5 - depth)
    d = (a[0] + skew, h * 0.5 - depth)

    strokes = []
    use_dash = rng.random() < 0.50
    strokes.extend(hand_segment(rng, a, b, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, b, c, bow_amp=bow, jitter=jit))
    strokes.extend(hand_segment(rng, c, d, bow_amp=bow, jitter=jit, dashed=use_dash))
    strokes.extend(hand_segment(rng, d, a, bow_amp=bow, jitter=jit, dashed=use_dash))
    for idx, pt in enumerate([a, b, c, d]):
        is_back = (idx == 3 and skew > 0) or (idx == 2 and skew < 0)
        strokes.extend(hand_segment(rng, apex, pt, bow_amp=bow, jitter=jit, dashed=(use_dash and is_back)))
    return rotate_strokes(strokes, math.radians(rng.uniform(-14, 14)))


def gen_2d_line(rng):
    ang = rng.uniform(0, math.pi)
    length = rng.uniform(1.0, 2.2)
    p0 = (-math.cos(ang) * length * 0.5, -math.sin(ang) * length * 0.5)
    p1 = (math.cos(ang) * length * 0.5, math.sin(ang) * length * 0.5)
    return hand_segment(rng, p0, p1, bow_amp=rng.uniform(0.0, 0.075), jitter=rng.uniform(0.004, 0.018))


def gen_2d_circle(rng):
    r = 1.0
    rx = r * rng.uniform(0.86, 1.16)
    ry = r * rng.uniform(0.86, 1.16)
    if rng.random() < 0.20:
        # 2-arc circle
        s1 = hand_ellipse(rng, 0, 0, rx, ry, 0.0, math.pi, jitter=rng.uniform(0.006, 0.02))
        s2 = hand_ellipse(rng, 0, 0, rx, ry, math.pi, 2 * math.pi, jitter=rng.uniform(0.006, 0.02))
        return rotate_strokes(s1 + s2, rng.uniform(0, 2 * math.pi))
    return rotate_strokes(hand_ellipse(rng, 0, 0, rx, ry, jitter=rng.uniform(0.006, 0.022), wobble=rng.uniform(0.02, 0.08)),
                          rng.uniform(0, 2 * math.pi))


def gen_2d_ellipse(rng):
    if rng.random() < 0.65:
        rx = rng.uniform(1.35, 2.40)
        ry = rng.uniform(0.55, 0.92)
    else:
        rx = rng.uniform(0.55, 0.92)
        ry = rng.uniform(1.35, 2.40)
    rot = math.radians(rng.uniform(-25, 25))
    return rotate_strokes(hand_ellipse(rng, 0, 0, rx, ry, jitter=rng.uniform(0.006, 0.022), wobble=rng.uniform(0.02, 0.07)), rot)


def gen_2d_square(rng):
    w = rng.uniform(0.90, 1.12)
    h = rng.uniform(0.90, 1.12)
    verts = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    rc = rng.uniform(0.0, 0.14) if rng.random() < 0.5 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, math.radians(rng.uniform(-12, 12)))


def gen_2d_rectangle(rng):
    if rng.random() < 0.60:
        w = rng.uniform(1.42, 2.50)
        h = rng.uniform(0.65, 1.00)
    else:
        w = rng.uniform(0.65, 1.00)
        h = rng.uniform(1.42, 2.50)
    verts = [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]
    rc = rng.uniform(0.0, 0.16) if rng.random() < 0.55 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, math.radians(rng.uniform(-12, 12)))


def gen_2d_triangle(rng):
    kind = rng.choice(["eq", "iso", "right", "scalene"])
    if kind == "eq":
        verts = [(-1.0, 0.6), (1.0, 0.6), (0.0, -1.13)]
    elif kind == "iso":
        w = rng.uniform(0.7, 1.4)
        h = rng.uniform(0.9, 1.8)
        verts = [(-w / 2, h / 2), (w / 2, h / 2), (0.0, -h / 2)]
    elif kind == "right":
        w = rng.uniform(0.9, 1.7)
        h = rng.uniform(0.9, 1.7)
        verts = [(-w / 2, h / 2), (w / 2, h / 2), (-w / 2, -h / 2)]
    else:
        verts = [(-1.0, 0.6), (1.0, rng.uniform(0.3, 0.8)), (rng.uniform(-0.6, 0.6), -rng.uniform(0.7, 1.2))]
    rc = rng.uniform(0.0, 0.10) if rng.random() < 0.4 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.38,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, rng.uniform(0, 2 * math.pi))


def gen_2d_diamond(rng):
    rx = rng.uniform(0.65, 1.25)
    ry = rng.uniform(0.85, 1.50)
    verts = [(0, -ry), (rx, 0), (0, ry), (-rx, 0)]
    rc = rng.uniform(0.0, 0.10) if rng.random() < 0.4 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, math.radians(rng.uniform(-14, 14)))


def gen_2d_parallelogram(rng):
    w = rng.uniform(1.2, 2.0)
    h = rng.uniform(0.75, 1.25)
    shear = rng.uniform(0.40, 0.85) * rng.choice([-1, 1])
    verts = [(-w / 2, h / 2), (w / 2, h / 2), (w / 2 + shear, -h / 2), (-w / 2 + shear, -h / 2)]
    rc = rng.uniform(0.0, 0.10) if rng.random() < 0.4 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, math.radians(rng.uniform(-12, 12)))


def gen_2d_trapezoid(rng):
    w_bot = rng.uniform(1.4, 2.2)
    w_top = w_bot * rng.uniform(0.38, 0.68)
    h = rng.uniform(0.75, 1.35)
    shift = rng.uniform(-0.25, 0.25) if rng.random() < 0.4 else 0.0
    verts = [(-w_bot / 2, h / 2), (w_bot / 2, h / 2), (w_top / 2 + shift, -h / 2), (-w_top / 2 + shift, -h / 2)]
    rc = rng.uniform(0.0, 0.10) if rng.random() < 0.4 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.045), jitter=rng.uniform(0.006, 0.02))
    rot = math.radians(rng.uniform(-12, 12) + (180 if rng.random() < 0.22 else 0))
    return rotate_strokes(strokes, rot)


def gen_2d_reg_polygon(rng, sides):
    r = 1.0
    verts = []
    for i in range(sides):
        a = -math.pi / 2 + 2 * math.pi * i / sides + rng.uniform(-0.08, 0.08)
        ri = r * rng.uniform(0.90, 1.10)
        verts.append((math.cos(a) * ri, math.sin(a) * ri))
    rc = rng.uniform(0.0, 0.08) if rng.random() < 0.35 else 0.0
    strokes = hand_polygon(rng, verts, True, round_corners=rc, split_prob=0.35,
                           bow_amp=rng.uniform(0.01, 0.04), jitter=rng.uniform(0.006, 0.02))
    return rotate_strokes(strokes, rng.uniform(0, 2 * math.pi))


def gen_unknown(rng):
    kind = rng.choice(["wave", "spiral", "cross", "l_shape", "z_shape", "scribble", "star_x"])
    strokes = []
    if kind == "wave":
        n = rng.randint(1, 2)
        for j in range(n):
            pts = []
            freq = rng.uniform(1.5, 3.5)
            for k in range(30):
                t = k / 29.0
                pts.append((t * 2.0 - 1.0, math.sin(t * math.pi * 2 * freq) * 0.4 + j * 0.5))
            strokes.append(pts)
    elif kind == "spiral":
        pts = []
        turns = rng.uniform(1.6, 3.0)
        for k in range(45):
            t = k / 44.0
            a = t * turns * 2 * math.pi
            r = 0.1 + t * 0.9
            pts.append((math.cos(a) * r, math.sin(a) * r))
        strokes.append(pts)
    elif kind == "cross":
        strokes.extend(hand_segment(rng, (-0.8, -0.8), (0.8, 0.8)))
        strokes.extend(hand_segment(rng, (-0.8, 0.8), (0.8, -0.8)))
    elif kind == "l_shape":
        strokes.extend(hand_polygon(rng, [(-0.7, -0.8), (-0.7, 0.7), (0.8, 0.7)], closed=False, split_prob=0.5))
    elif kind == "z_shape":
        strokes.extend(hand_polygon(rng, [(-0.8, -0.7), (0.8, -0.7), (-0.8, 0.7), (0.8, 0.7)], closed=False, split_prob=0.3))
    elif kind == "star_x":
        for i in range(rng.randint(3, 5)):
            a = rng.uniform(0, math.pi)
            strokes.extend(hand_segment(rng, (-math.cos(a), -math.sin(a)), (math.cos(a), math.sin(a))))
    else:
        for _ in range(rng.randint(2, 5)):
            pts = []
            x, y = rng.uniform(-0.8, 0.8), rng.uniform(-0.8, 0.8)
            for _ in range(rng.randint(8, 18)):
                x += rng.uniform(-0.45, 0.45)
                y += rng.uniform(-0.45, 0.45)
                pts.append((x, y))
            strokes.append(pts)
    return rotate_strokes(strokes, rng.uniform(0, 2 * math.pi))


def generate_class_samples(args):
    cls_idx, count, seed = args
    rng = random.Random(seed)
    X = np.empty((count, 2, GRID, GRID), dtype=np.float32)
    y = np.full((count,), cls_idx, dtype=np.int64)
    for i in range(count):
        if cls_idx == 0:
            st = gen_box_3d(rng, is_cuboid=False)
        elif cls_idx == 1:
            st = gen_box_3d(rng, is_cuboid=True)
        elif cls_idx == 2:
            st = gen_cylinder(rng)
        elif cls_idx == 3:
            st = gen_cone(rng)
        elif cls_idx == 4:
            st = gen_sphere(rng)
        elif cls_idx == 5:
            st = gen_triangular_prism(rng)
        elif cls_idx == 6:
            st = gen_triangular_pyramid(rng)
        elif cls_idx == 7:
            st = gen_square_pyramid(rng)
        elif cls_idx == 8:
            st = gen_2d_line(rng)
        elif cls_idx == 9:
            st = gen_2d_circle(rng)
        elif cls_idx == 10:
            st = gen_2d_ellipse(rng)
        elif cls_idx == 11:
            st = gen_2d_square(rng)
        elif cls_idx == 12:
            st = gen_2d_rectangle(rng)
        elif cls_idx == 13:
            st = gen_2d_triangle(rng)
        elif cls_idx == 14:
            st = gen_2d_diamond(rng)
        elif cls_idx == 15:
            st = gen_2d_parallelogram(rng)
        elif cls_idx == 16:
            st = gen_2d_trapezoid(rng)
        elif cls_idx == 17:
            st = gen_2d_reg_polygon(rng, 5)
        elif cls_idx == 18:
            st = gen_2d_reg_polygon(rng, 6)
        else:
            st = gen_unknown(rng)
        X[i] = rasterize_strokes(st)
    return X, y


class SketchShapeCNN(nn.Module):
    def __init__(self, num_classes=len(CLASSES)):
        super().__init__()
        self.features = nn.Sequential(
            # 64x64 -> 32x32 (single crisp 3x3 conv + pool: 5x faster on CPU while preserving fine edges)
            nn.Conv2d(2, 24, kernel_size=3, padding=1, bias=False),
            nn.BatchNorm2d(24),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 32x32

            # 32x32 -> 16x16
            nn.Conv2d(24, 48, kernel_size=3, padding=1, bias=False),
            nn.BatchNorm2d(48),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 16x16

            # 16x16 -> 8x8
            nn.Conv2d(48, 96, kernel_size=3, padding=1, bias=False),
            nn.BatchNorm2d(96),
            nn.ReLU(inplace=True),
            nn.Conv2d(96, 96, kernel_size=3, padding=1, bias=False),
            nn.BatchNorm2d(96),
            nn.ReLU(inplace=True),
            nn.MaxPool2d(2),  # 8x8

            # 8x8 -> 1x1
            nn.Conv2d(96, 144, kernel_size=3, padding=1, bias=False),
            nn.BatchNorm2d(144),
            nn.ReLU(inplace=True),
            nn.AdaptiveAvgPool2d((1, 1)),
        )
        self.head = nn.Sequential(
            nn.Flatten(),
            nn.Dropout(0.18),
            nn.Linear(144, 72),
            nn.ReLU(inplace=True),
            nn.Linear(72, num_classes),
        )

    def forward(self, x):
        return self.head(self.features(x))


def main():
    t0 = time.time()
    torch.set_num_threads(min(16, os.cpu_count() or 8))
    train_per_class = 1100
    val_per_class = 200
    print(f"Generating {train_per_class * len(CLASSES)} train + {val_per_class * len(CLASSES)} val samples across {len(CLASSES)} classes...")

    with ProcessPoolExecutor(max_workers=min(10, os.cpu_count() or 4)) as ex:
        train_parts = list(ex.map(generate_class_samples, [(c, train_per_class, 1000 + c * 37) for c in range(len(CLASSES))]))
        val_parts = list(ex.map(generate_class_samples, [(c, val_per_class, 9000 + c * 53) for c in range(len(CLASSES))]))

    X_train = np.concatenate([p[0] for p in train_parts], axis=0)
    y_train = np.concatenate([p[1] for p in train_parts], axis=0)
    X_val = np.concatenate([p[0] for p in val_parts], axis=0)
    y_val = np.concatenate([p[1] for p in val_parts], axis=0)
    print(f"Dataset ready in {time.time() - t0:.1f}s. Shape={X_train.shape}")

    train_loader = DataLoader(TensorDataset(torch.from_numpy(X_train), torch.from_numpy(y_train)), batch_size=192, shuffle=True)
    val_loader = DataLoader(TensorDataset(torch.from_numpy(X_val), torch.from_numpy(y_val)), batch_size=256, shuffle=False)

    model = SketchShapeCNN(len(CLASSES))
    optimizer = torch.optim.AdamW(model.parameters(), lr=3.2e-3, weight_decay=1e-4)
    epochs = 16
    scheduler = torch.optim.lr_scheduler.CosineAnnealingLR(optimizer, T_max=epochs)
    criterion = nn.CrossEntropyLoss(label_smoothing=0.04)

    best_acc = 0.0
    best_state = None
    for ep in range(1, epochs + 1):
        model.train()
        loss_sum = 0.0
        for bx, by in train_loader:
            optimizer.zero_grad()
            logits = model(bx)
            loss = criterion(logits, by)
            loss.backward()
            optimizer.step()
            loss_sum += loss.item() * bx.size(0)
        scheduler.step()

        model.eval()
        correct = 0
        total = 0
        with torch.no_grad():
            for bx, by in val_loader:
                preds = model(bx).argmax(dim=1)
                correct += (preds == by).sum().item()
                total += by.size(0)
        acc = correct / total
        print(f"Epoch {ep:02d}/{epochs} | train_loss={loss_sum/len(X_train):.4f} | val_acc={acc*100:.2f}% | elapsed={time.time()-t0:.1f}s", flush=True)
        if acc > best_acc:
            best_acc = acc
            best_state = {k: v.clone() for k, v in model.state_dict().items()}

    model.load_state_dict(best_state)
    model.eval()

    # Per-class validation accuracy report
    per_cls_ok = [0] * len(CLASSES)
    per_cls_tot = [0] * len(CLASSES)
    with torch.no_grad():
        for bx, by in val_loader:
            preds = model(bx).argmax(dim=1)
            for p, t in zip(preds.tolist(), by.tolist()):
                per_cls_tot[t] += 1
                if p == t:
                    per_cls_ok[t] += 1
    print(f"\nBest Val Acc: {best_acc*100:.2f}%")
    for idx, name in enumerate(CLASSES):
        print(f"  {idx:02d} {name:18s}: {per_cls_ok[idx]}/{per_cls_tot[idx]} ({100.0*per_cls_ok[idx]/max(1,per_cls_tot[idx]):.1f}%)")

    # Export clean single-file ONNX (opset 14, legacy exporter for zero external data file)
    out_dir = r"e:\whiteboard\Whiteboard.App\Assets\Models"
    os.makedirs(out_dir, exist_ok=True)
    out_path = os.path.join(out_dir, "sketch_shape_cnn.onnx")
    dummy = torch.zeros(1, 2, GRID, GRID, dtype=torch.float32)
    try:
        torch.onnx.export(
            model,
            dummy,
            out_path,
            input_names=["input"],
            output_names=["logits"],
            opset_version=14,
            do_constant_folding=True,
            dynamo=False,
        )
    except TypeError:
        torch.onnx.export(
            model,
            dummy,
            out_path,
            input_names=["input"],
            output_names=["logits"],
            opset_version=14,
            do_constant_folding=True,
        )
    size_kb = os.path.getsize(out_path) / 1024.0
    print(f"\nExported ONNX model to {out_path} ({size_kb:.1f} KB)")


if __name__ == "__main__":
    main()
