using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;

namespace Whiteboard.App
{
    internal sealed class UnifiedSketchCandidate
    {
        public string Key { get; set; }
        public string DisplayName { get; set; }
        public bool Is3D { get; set; }
        public SolidGeometryKind SolidKind { get; set; }
        public PlaneShape2DKind PlaneKind { get; set; }
        public double Confidence { get; set; }
    }

    internal sealed class UnifiedSketchRecognitionResult
    {
        public bool IsRecognized { get; set; }
        public bool IsUnknownScribble { get; set; }
        public bool UsedOnnxModel { get; set; }
        public UnifiedSketchCandidate Best { get; set; }
        public List<UnifiedSketchCandidate> Candidates { get; } = new List<UnifiedSketchCandidate>();
        public Rect2D BoundingBox { get; set; }
        public Vec2 LineStart { get; set; }
        public Vec2 LineEnd { get; set; }
    }

    /// <summary>
    /// Offline lightweight CNN sketch classifier powered by Microsoft.ML.OnnxRuntime.
    /// Classifies 8 3D solid shapes + 11 2D plane shapes + 1 Unknown rejection class in < 10 ms on CPU.
    /// </summary>
    internal sealed class OnnxSketchShapeClassifier : IDisposable
    {
        private const int Grid = 64;
        private const float Pad = 4.0f;
        private const float Span = 56.0f;
        private const int UnknownClassIndex = 19;

        private static readonly string[] ClassKeys =
        {
            // 0..7: 3D Solids
            "Cube", "Cuboid", "Cylinder", "Cone", "Sphere",
            "TriangularPrism", "TriangularPyramid", "SquarePyramid",
            // 8..18: 2D Plane Shapes
            "Line", "Circle", "Ellipse", "Square", "Rectangle",
            "Triangle", "Diamond", "Parallelogram", "Trapezoid", "Pentagon", "Hexagon",
            // 19: Rejection
            "Unknown"
        };

        private readonly string _modelPath;
        private readonly object _lock = new object();
        private InferenceSession _session;
        private Task<InferenceSession> _sessionInitialization;
        private bool _loadAttempted;
        private bool _disposed;

        public OnnxSketchShapeClassifier(string modelPath = null)
        {
            _modelPath = modelPath ?? Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "Models", "sketch_shape_cnn.onnx");
        }

        public bool IsModelAvailable => !string.IsNullOrWhiteSpace(_modelPath) && File.Exists(_modelPath);

        public void WarmUpInBackground()
        {
            if (_disposed || _loadAttempted || !IsModelAvailable) return;
            System.Threading.Tasks.Task.Run(() =>
            {
                try { EnsureSession(); }
                catch { }
            });
        }

        public static bool TryBuildCandidateFromKey(string key, double confidence, out UnifiedSketchCandidate candidate)
        {
            candidate = null;
            if (string.IsNullOrWhiteSpace(key) || string.Equals(key, "Unknown", StringComparison.OrdinalIgnoreCase))
                return false;

            if (SolidSketchRecognizer.TryParseSolidKindName(key, out SolidGeometryKind solidKind))
            {
                candidate = new UnifiedSketchCandidate
                {
                    Key = solidKind.ToString(),
                    DisplayName = SolidSketchRecognizer.GetKindDisplayName(solidKind),
                    Is3D = true,
                    SolidKind = solidKind,
                    Confidence = confidence
                };
                return true;
            }

            if (SolidSketchRecognizer.TryParsePlane2DKindName(key, out PlaneShape2DKind planeKind))
            {
                candidate = new UnifiedSketchCandidate
                {
                    Key = planeKind.ToString(),
                    DisplayName = SolidSketchRecognizer.GetPlane2DDisplayName(planeKind),
                    Is3D = false,
                    PlaneKind = planeKind,
                    Confidence = confidence
                };
                return true;
            }

            return false;
        }

        public UnifiedSketchRecognitionResult Classify(IReadOnlyList<SketchStroke2D> rawStrokes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var empty = new UnifiedSketchRecognitionResult { IsRecognized = false };
            if (rawStrokes == null || rawStrokes.Count == 0) return empty;

            var allPts = rawStrokes.Where(s => s?.Points != null).SelectMany(s => s.Points).ToList();
            if (allPts.Count < 2) return empty;

            double minX = allPts.Min(p => p.X);
            double maxX = allPts.Max(p => p.X);
            double minY = allPts.Min(p => p.Y);
            double maxY = allPts.Max(p => p.Y);
            double width = maxX - minX;
            double height = maxY - minY;
            double diag = Math.Sqrt(width * width + height * height);
            if (diag < 16.0) return empty;

            var bounds = new Rect2D(minX, minY, Math.Max(4.0, width), Math.Max(4.0, height));
            Vec2 lineStart = allPts[0];
            Vec2 lineEnd = allPts[allPts.Count - 1];

            InferenceSession session = EnsureSession(cancellationToken);
            if (session == null)
                return ClassifyGeometricFallback(rawStrokes, bounds, lineStart, lineEnd, cancellationToken);

            float[] inputData = Rasterize(rawStrokes, cancellationToken);
            var tensor = new DenseTensor<float>(inputData, new[] { 1, 2, Grid, Grid });
            var inputs = new List<NamedOnnxValue> { NamedOnnxValue.CreateFromTensor("input", tensor) };

            float[] logits;
            EnterClassifierLock(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_disposed || _session == null)
                    return ClassifyGeometricFallback(rawStrokes, bounds, lineStart, lineEnd, cancellationToken);
                var runOptionsLock = new object();
                bool runOptionsDisposed = false;
                var options = new RunOptions();
                try
                {
                    using (cancellationToken.Register(() =>
                    {
                        lock (runOptionsLock)
                        {
                            if (!runOptionsDisposed)
                                options.Terminate = true;
                        }
                    }))
                    {
                        try
                        {
                            using (IDisposableReadOnlyCollection<DisposableNamedOnnxValue> outputs =
                                _session.Run(inputs, _session.OutputMetadata.Keys.ToArray(), options))
                                logits = outputs.First().AsEnumerable<float>().ToArray();
                        }
                        catch (OnnxRuntimeException) when (cancellationToken.IsCancellationRequested)
                        {
                            throw new OperationCanceledException(cancellationToken);
                        }
                    }
                }
                finally
                {
                    lock (runOptionsLock)
                    {
                        runOptionsDisposed = true;
                        options.Dispose();
                    }
                }
            }
            finally { Monitor.Exit(_lock); }
            cancellationToken.ThrowIfCancellationRequested();

            if (logits.Length < ClassKeys.Length)
                return ClassifyGeometricFallback(rawStrokes, bounds, lineStart, lineEnd, cancellationToken);

            double[] probs = Softmax(logits);
            double unknownProb = probs[UnknownClassIndex];

            // Hard physical guard for pure 1D thin lines (horizontal/vertical lines cannot be 3D)
            bool isThin1DLine = width < 18.0 || height < 18.0;
            if (isThin1DLine)
            {
                for (int i = 0; i < 8; i++) probs[i] = 0.0;
                if (rawStrokes.Count == 1)
                {
                    var lineRes = SolidSketchRecognizer.Recognize2DPlaneShape(rawStrokes, cancellationToken);
                    if (lineRes.IsRecognized && lineRes.Kind == PlaneShape2DKind.Line)
                    {
                        probs[8] = Math.Max(probs[8], 0.92);
                        lineStart = lineRes.LineStart;
                        lineEnd = lineRes.LineEnd;
                    }
                }
            }

            var ranked = new List<UnifiedSketchCandidate>();
            for (int i = 0; i < UnknownClassIndex; i++)
            {
                if (TryBuildCandidateFromKey(ClassKeys[i], probs[i], out UnifiedSketchCandidate cand))
                    ranked.Add(cand);
            }
            ranked = ranked.OrderByDescending(c => c.Confidence).ToList();

            var result = new UnifiedSketchRecognitionResult
            {
                UsedOnnxModel = true,
                BoundingBox = bounds,
                LineStart = lineStart,
                LineEnd = lineEnd
            };

            if (ranked.Count == 0 || (unknownProb >= 0.58 && ranked[0].Confidence < 0.35) || ranked[0].Confidence < 0.32)
            {
                result.IsRecognized = false;
                result.IsUnknownScribble = unknownProb >= 0.45;
                result.Candidates.AddRange(ranked.Take(4));
                return result;
            }

            result.IsRecognized = true;
            result.Best = ranked[0];
            result.Candidates.AddRange(ranked.Take(4));
            return result;
        }

        /// <summary>
        /// Deterministic 2-channel 64x64 rasterizer matching scripts/train_sketch_cnn.py exactly.
        /// Channel 0: Anti-aliased stroke lines (radius=1.35px).
        /// Channel 1: Endpoints and sharp turning corners heat map (radius=2.3px).
        /// </summary>
        internal static float[] Rasterize(IReadOnlyList<SketchStroke2D> strokes,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            float[] buffer = new float[2 * Grid * Grid];
            int ch1Offset = Grid * Grid;

            double minX = double.MaxValue, maxX = double.MinValue;
            double minY = double.MaxValue, maxY = double.MinValue;
            int totalPts = 0;
            foreach (SketchStroke2D s in strokes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (s?.Points == null || s.Points.Count < 2) continue;
                foreach (Vec2 p in s.Points)
                {
                    if (p.X < minX) minX = p.X;
                    if (p.X > maxX) maxX = p.X;
                    if (p.Y < minY) minY = p.Y;
                    if (p.Y > maxY) maxY = p.Y;
                    totalPts++;
                }
            }
            if (totalPts < 2) return buffer;

            double cx = (minX + maxX) * 0.5;
            double cy = (minY + maxY) * 0.5;
            double scale = Math.Max(Math.Max(maxX - minX, maxY - minY), 1e-3);

            var mappedStrokes = new List<List<Vec2>>(strokes.Count);
            foreach (SketchStroke2D s in strokes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (s?.Points == null || s.Points.Count < 2) continue;
                var ms = new List<Vec2>(s.Points.Count);
                foreach (Vec2 p in s.Points)
                {
                    double u = Pad + ((p.X - cx) / scale + 0.5) * Span;
                    double v = Pad + ((p.Y - cy) / scale + 0.5) * Span;
                    ms.Add(new Vec2(u, v));
                }
                mappedStrokes.Add(ms);
            }

            // Channel 0: Anti-aliased line raster (radius = 1.35)
            foreach (List<Vec2> ms in mappedStrokes)
            {
                for (int i = 0; i < ms.Count - 1; i++)
                {
                    if ((i & 63) == 0) cancellationToken.ThrowIfCancellationRequested();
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
                            float val = (float)(1.35 - dist);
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

            // Channel 1: Endpoints & sharp turning corners (radius = 2.3)
            var keypoints = new List<Vec2>();
            foreach (List<Vec2> ms in mappedStrokes)
            {
                keypoints.Add(ms[0]);
                keypoints.Add(ms[ms.Count - 1]);

                // Resample along pixel space at step 3.5px
                var res = new List<Vec2> { ms[0] };
                double acc = 0.0;
                double px = ms[0].X, py = ms[0].Y;
                for (int i = 1; i < ms.Count; i++)
                {
                    if ((i & 63) == 0) cancellationToken.ThrowIfCancellationRequested();
                    double nx = ms[i].X, ny = ms[i].Y;
                    double seg = Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
                    if (seg < 1e-4) continue;
                    while (acc + seg >= 3.5)
                    {
                        double t = (3.5 - acc) / seg;
                        px += (nx - px) * t;
                        py += (ny - py) * t;
                        res.Add(new Vec2(px, py));
                        seg = Math.Sqrt((nx - px) * (nx - px) + (ny - py) * (ny - py));
                        acc = 0.0;
                    }
                    acc += seg;
                    px = nx;
                    py = ny;
                }
                Vec2 lastRes = res[res.Count - 1];
                Vec2 lastMs = ms[ms.Count - 1];
                if (Vec2.Distance(lastRes, lastMs) > 1.0) res.Add(lastMs);

                for (int i = 1; i < res.Count - 1; i++)
                {
                    double ax = res[i].X - res[i - 1].X, ay = res[i].Y - res[i - 1].Y;
                    double bx = res[i + 1].X - res[i].X, by = res[i + 1].Y - res[i].Y;
                    double la = Math.Sqrt(ax * ax + ay * ay);
                    double lb = Math.Sqrt(bx * bx + by * by);
                    if (la > 1e-4 && lb > 1e-4)
                    {
                        double dot = (ax * bx + ay * by) / (la * lb);
                        if (dot < 0.78) keypoints.Add(res[i]);
                    }
                }
            }

            foreach (Vec2 kp in keypoints)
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
                        float val = (float)((2.3 - dist) / 2.3);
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

        private void EnterClassifierLock(CancellationToken cancellationToken)
        {
            while (!Monitor.TryEnter(_lock, 50))
                cancellationToken.ThrowIfCancellationRequested();
        }

        private InferenceSession EnsureSession(CancellationToken cancellationToken = default(CancellationToken))
        {
            Task<InferenceSession> initialization;
            EnterClassifierLock(cancellationToken);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (_disposed || _session != null) return _session;
                if (!_loadAttempted)
                {
                    _loadAttempted = true;
                    if (!IsModelAvailable) return null;
                    _sessionInitialization = Task.Run(InitializeSession);
                }
                initialization = _sessionInitialization;
            }
            finally { Monitor.Exit(_lock); }

            if (initialization == null) return null;
            initialization.Wait(cancellationToken);
            return initialization.GetAwaiter().GetResult();
        }

        private InferenceSession InitializeSession()
        {
            InferenceSession session;
            try
            {
                using (var options = new SessionOptions
                {
                    GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
                    IntraOpNumThreads = 2
                })
                    session = new InferenceSession(_modelPath, options);
            }
            catch (Exception ex)
            {
                ApplicationLog.Error("Failed to initialize ONNX sketch shape classifier; falling back to geometric rules.", ex);
                return null;
            }
            lock (_lock)
            {
                if (_disposed)
                {
                    session.Dispose();
                    return null;
                }
                _session = session;
                return session;
            }
        }

        private static UnifiedSketchRecognitionResult ClassifyGeometricFallback(
            IReadOnlyList<SketchStroke2D> strokes, Rect2D bounds, Vec2 lineStart, Vec2 lineEnd,
            CancellationToken cancellationToken)
        {
            var res = new UnifiedSketchRecognitionResult
            {
                UsedOnnxModel = false,
                BoundingBox = bounds,
                LineStart = lineStart,
                LineEnd = lineEnd
            };

            SolidRecognitionResult r3d = SolidSketchRecognizer.Recognize(strokes, cancellationToken: cancellationToken);
            if (r3d.IsRecognized)
            {
                foreach (SolidRecognitionCandidate c in r3d.Candidates.Take(4))
                {
                    res.Candidates.Add(new UnifiedSketchCandidate
                    {
                        Key = c.Kind.ToString(),
                        DisplayName = c.DisplayName,
                        Is3D = true,
                        SolidKind = c.Kind,
                        Confidence = c.Confidence
                    });
                }
                res.Best = res.Candidates[0];
                res.IsRecognized = true;
                return res;
            }

            PlaneShape2DResult r2d = SolidSketchRecognizer.Recognize2DPlaneShape(strokes, cancellationToken);
            if (r2d.IsRecognized)
            {
                var cand = new UnifiedSketchCandidate
                {
                    Key = r2d.Kind.ToString(),
                    DisplayName = r2d.DisplayName,
                    Is3D = false,
                    PlaneKind = r2d.Kind,
                    Confidence = r2d.Confidence
                };
                res.Best = cand;
                res.Candidates.Add(cand);
                res.LineStart = r2d.LineStart;
                res.LineEnd = r2d.LineEnd;
                res.IsRecognized = true;
            }
            return res;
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
