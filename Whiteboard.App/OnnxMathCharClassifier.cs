using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FunctionGraph.Core.Models;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;

namespace Whiteboard.App
{
    /// <summary>
    /// Offline 29-class mathematical character CNN powered by Microsoft.ML.OnnxRuntime.
    /// Runs in < 1 ms per character cluster, eliminating Chinese-only Windows Ink misreads on math symbols.
    /// </summary>
    internal sealed class OnnxMathCharClassifier : IDisposable
    {
        private const int Grid = 48;
        private const float Pad = 4.0f;
        private const float Span = 40.0f;

        private static readonly string[] MathClasses =
        {
            "0", "1", "2", "3", "4", "5", "6", "7", "8", "9",
            "x", "y", "a", "b", "c", "k",
            "s", "i", "n", "o", "t",
            "+", "-", "=", "(", ")", ".", "/", "pi"
        };

        private readonly string _modelPath;
        private readonly object _lock = new object();
        private InferenceSession _session;
        private bool _loadAttempted;
        private bool _disposed;

        public OnnxMathCharClassifier(string modelPath = null)
        {
            _modelPath = modelPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Models", "math_char_cnn.onnx");
        }

        public bool IsModelAvailable => !string.IsNullOrWhiteSpace(_modelPath) && File.Exists(_modelPath);

        public IReadOnlyList<(string Token, double Confidence)> ClassifyCluster(
            IReadOnlyList<HandwritingStroke2D> clusterStrokes,
            double clusterWidth,
            double clusterHeight,
            double medianClusterHeight)
        {
            if (clusterStrokes == null || clusterStrokes.Count == 0)
                return Array.Empty<(string, double)>();

            // Tiny decimal dot guard (before 48x48 normalization enlarges a tiny dot into an 'o')
            double dotLimit = Math.Max(9.0, medianClusterHeight * 0.26);
            if (clusterWidth <= dotLimit && clusterHeight <= dotLimit)
            {
                return new[] { (".", 0.94) };
            }

            InferenceSession session = EnsureSession();
            if (session == null)
                return Array.Empty<(string, double)>();

            float[] inputData = Rasterize(clusterStrokes);
            var tensor = new DenseTensor<float>(inputData, new[] { 1, 2, Grid, Grid });
            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("input", tensor) };

            float[] logits;
            lock (_lock)
            {
                if (_disposed || _session == null)
                    return Array.Empty<(string, double)>();
                using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs = _session.Run(inputs))
                {
                    logits = outputs.First().AsEnumerable<float>().ToArray();
                }
            }

            if (logits.Length < MathClasses.Length)
                return Array.Empty<(string, double)>();

            double[] probs = Softmax(logits);
            var ranked = new List<(string Token, double Confidence)>(MathClasses.Length);
            for (int i = 0; i < MathClasses.Length; i++)
                ranked.Add((MathClasses[i], probs[i]));

            return ranked
                .OrderByDescending(x => x.Confidence)
                .Where(x => x.Confidence >= 0.04)
                .Take(4)
                .ToList();
        }

        /// <summary>
        /// Deterministic 2-channel 48x48 character rasterizer matching scripts/train_math_char_cnn.py exactly.
        /// </summary>
        internal static float[] Rasterize(IReadOnlyList<HandwritingStroke2D> strokes)
        {
            float[] buffer = new float[2 * Grid * Grid];
            int ch1Offset = Grid * Grid;

            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            int totalPts = 0;
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null) continue;
                foreach (HandwritingPoint2D p in s.Points)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Y > maxY) maxY = p.Y;
                    totalPts++;
                }
            }
            if (totalPts == 0) return buffer;

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double scale = Math.Max(Math.Max(maxX - minX, maxY - minY), 1e-3);

            var mapped = new List<List<(double X, double Y)>>(strokes.Count);
            foreach (HandwritingStroke2D s in strokes)
            {
                if (s?.Points == null || s.Points.Count == 0) continue;
                var ms = new List<(double X, double Y)>(s.Points.Count + 1);
                foreach (HandwritingPoint2D p in s.Points)
                {
                    double u = Pad + ((p.X - cx) / scale + 0.5) * Span;
                    double v = Pad + ((p.Y - cy) / scale + 0.5) * Span;
                    ms.Add((u, v));
                }
                if (ms.Count == 1) ms.Add((ms[0].X + 0.5, ms[0].Y + 0.5));
                mapped.Add(ms);
            }

            // Channel 0: Anti-aliased line raster (radius = 1.55)
            foreach (var ms in mapped)
            {
                for (int i = 0; i < ms.Count - 1; i++)
                {
                    double u0 = ms[i].X, v0 = ms[i].Y;
                    double u1 = ms[i + 1].X, v1 = ms[i + 1].Y;
                    int x0 = Math.Max(0, (int)Math.Floor(Math.Min(u0, u1) - 2));
                    int x1 = Math.Min(Grid - 1, (int)Math.Ceiling(Math.Max(u0, u1) + 2));
                    int y0 = Math.Max(0, (int)Math.Floor(Math.Min(v0, v1) - 2));
                    int y1 = Math.Min(Grid - 1, (int)Math.Ceiling(Math.Max(v0, v1) + 2));
                    double dx = u1 - u0, dy = v1 - v0;
                    double lenSq = dx * dx + dy * dy;

                    for (int py = y0; py <= y1; py++)
                    {
                        double gy = py + 0.5;
                        int rowOffset = py * Grid;
                        for (int px = x0; px <= x1; px++)
                        {
                            double gx = px + 0.5;
                            double dist;
                            if (lenSq < 1e-6)
                            {
                                dist = Math.Sqrt((gx - u0) * (gx - u0) + (gy - v0) * (gy - v0));
                            }
                            else
                            {
                                double t = ((gx - u0) * dx + (gy - v0) * dy) / lenSq;
                                if (t < 0.0) t = 0.0;
                                else if (t > 1.0) t = 1.0;
                                double rx = gx - (u0 + t * dx);
                                double ry = gy - (v0 + t * dy);
                                dist = Math.Sqrt(rx * rx + ry * ry);
                            }
                            float val = (float)(1.55 - dist);
                            if (val > 0f)
                            {
                                if (val > 1f) val = 1f;
                                int idx = rowOffset + px;
                                if (val > buffer[idx]) buffer[idx] = val;
                            }
                        }
                    }
                }
            }

            // Channel 1: Endpoints & sharp turning corners (radius = 2.1)
            var keypoints = new List<(double X, double Y)>();
            foreach (var ms in mapped)
            {
                keypoints.Add(ms[0]);
                keypoints.Add(ms[ms.Count - 1]);

                var res = new List<(double X, double Y)> { ms[0] };
                double acc = 0.0;
                double px = ms[0].X, py = ms[0].Y;
                for (int i = 1; i < ms.Count; i++)
                {
                    double nx = ms[i].X, ny = ms[i].Y;
                    double seg = Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
                    if (seg < 1e-4) continue;
                    while (acc + seg >= 3.0)
                    {
                        double t = (3.0 - acc) / seg;
                        px += (nx - px) * t;
                        py += (ny - py) * t;
                        res.Add((px, py));
                        seg = Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
                        acc = 0.0;
                    }
                    acc += seg;
                    px = nx;
                    py = ny;
                }
                var lastRes = res[res.Count - 1];
                var lastMs = ms[ms.Count - 1];
                if (Math.Sqrt((lastRes.X - lastMs.X) * (lastRes.X - lastMs.X) + (lastRes.Y - lastMs.Y) * (lastRes.Y - lastMs.Y)) > 0.8)
                    res.Add(lastMs);

                for (int i = 1; i < res.Count - 1; i++)
                {
                    double ax = res[i].X - res[i - 1].X, ay = res[i].Y - res[i - 1].Y;
                    double bx = res[i + 1].X - res[i].X, by = res[i + 1].Y - res[i].Y;
                    double la = Math.Sqrt(ax * ax + ay * ay);
                    double lb = Math.Sqrt(bx * bx + by * by);
                    if (la > 1e-4 && lb > 1e-4)
                    {
                        double dot = (ax * bx + ay * by) / (la * lb);
                        if (dot < 0.72) keypoints.Add(res[i]);
                    }
                }
            }

            foreach (var kp in keypoints)
            {
                int x0 = Math.Max(0, (int)Math.Floor(kp.X - 3));
                int x1 = Math.Min(Grid - 1, (int)Math.Ceiling(kp.X + 3));
                int y0 = Math.Max(0, (int)Math.Floor(kp.Y - 3));
                int y1 = Math.Min(Grid - 1, (int)Math.Ceiling(kp.Y + 3));
                for (int py = y0; py <= y1; py++)
                {
                    double dy = (py + 0.5) - kp.Y;
                    int rowOffset = ch1Offset + py * Grid;
                    for (int px = x0; px <= x1; px++)
                    {
                        double dx = (px + 0.5) - kp.X;
                        double dist = Math.Sqrt(dx * dx + dy * dy);
                        float val = (float)((2.1 - dist) / 2.1);
                        if (val > 0f)
                        {
                            if (val > 1f) val = 1f;
                            int idx = rowOffset + px;
                            if (val > buffer[idx]) buffer[idx] = val;
                        }
                    }
                }
            }

            return buffer;
        }

        private InferenceSession EnsureSession()
        {
            if (_disposed) return null;
            if (_session != null || _loadAttempted) return _session;
            lock (_lock)
            {
                if (_disposed || _session != null || _loadAttempted) return _session;
                _loadAttempted = true;
                if (!IsModelAvailable) return null;
                try
                {
                    var opts = new SessionOptions
                    {
                        GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                        IntraOpNumThreads = 2
                    };
                    _session = new InferenceSession(_modelPath, opts);
                }
                catch (Exception ex)
                {
                    ApplicationLog.Error("Failed to initialize ONNX math character classifier; falling back to Windows Ink.", ex);
                    _session = null;
                }
                return _session;
            }
        }

        private static double[] Softmax(float[] logits)
        {
            float max = logits[0];
            for (int i = 1; i < logits.Length; i++)
                if (logits[i] > max) max = logits[i];
            double[] exp = new double[logits.Length];
            double sum = 0.0;
            for (int i = 0; i < logits.Length; i++)
            {
                exp[i] = Math.Exp(logits[i] - max);
                sum += exp[i];
            }
            if (sum <= 1e-12) sum = 1.0;
            for (int i = 0; i < exp.Length; i++) exp[i] /= sum;
            return exp;
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed) return;
                _disposed = true;
                _session?.Dispose();
                _session = null;
            }
        }
    }
}
