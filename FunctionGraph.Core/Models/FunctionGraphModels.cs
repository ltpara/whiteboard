using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;

namespace FunctionGraph.Core.Models
{
    [DataContract]
    public enum FunctionFamily
    {
        [EnumMember] Linear = 0,
        [EnumMember] Quadratic = 1,
        [EnumMember] Trigonometric = 2,
        [EnumMember] General = 3
    }

    [DataContract]
    public enum FunctionKeyPointKind
    {
        [EnumMember] Vertex = 0,
        [EnumMember] YIntercept = 1,
        [EnumMember] XIntercept = 2,
        [EnumMember] Extremum = 3,
        [EnumMember] AxisOfSymmetry = 4
    }

    [DataContract]
    public sealed class FunctionParameterSpec
    {
        [DataMember(Order = 0)] public string Name { get; set; } = string.Empty;
        [DataMember(Order = 1)] public string DisplaySymbol { get; set; } = string.Empty;
        [DataMember(Order = 2)] public string Description { get; set; } = string.Empty;
        [DataMember(Order = 3)] public double Value { get; set; }
        [DataMember(Order = 4)] public double DefaultValue { get; set; }
        public const double DefaultBound = 20.0;
        public const double MaximumParameterMagnitude = 100000.0;

        [DataMember(Order = 5)] public double Minimum { get; set; } = -DefaultBound;
        [DataMember(Order = 6)] public double Maximum { get; set; } = DefaultBound;
        [DataMember(Order = 7)] public double Step { get; set; } = 0.1;

        public static double ComputeDefaultBound(double initialValue, double defaultBound = DefaultBound)
        {
            double abs = Math.Abs(initialValue);
            if (double.IsNaN(abs) || double.IsInfinity(abs))
                return defaultBound;
            double bound = Math.Max(defaultBound, Math.Ceiling(abs * 1.5 + 5.0));
            return Math.Min(MaximumParameterMagnitude, bound);
        }

        public FunctionParameterSpec Clone() => new FunctionParameterSpec
        {
            Name = Name,
            DisplaySymbol = DisplaySymbol,
            Description = Description,
            Value = Value,
            DefaultValue = DefaultValue,
            Minimum = Minimum,
            Maximum = Maximum,
            Step = Step
        };
    }

    public sealed class FunctionKeyPoint
    {
        public FunctionKeyPoint(double x, double y, string label, FunctionKeyPointKind kind)
        {
            X = x;
            Y = y;
            Label = label ?? string.Empty;
            Kind = kind;
        }

        public double X { get; }
        public double Y { get; }
        public string Label { get; }
        public FunctionKeyPointKind Kind { get; }
    }

    [DataContract]
    public sealed class FunctionCurveState
    {
        private static readonly DataContractJsonSerializer Serializer =
            new DataContractJsonSerializer(typeof(FunctionCurveState));

        [DataMember(Order = 0)] public string Id { get; set; } = Guid.NewGuid().ToString("N");
        [DataMember(Order = 1)] public FunctionFamily Family { get; set; } = FunctionFamily.Linear;
        [DataMember(Order = 2)] public string TemplateExpression { get; set; } = "k*x+b";
        [DataMember(Order = 3)] public string TrigKind { get; set; } = string.Empty;
        [DataMember(Order = 4)] public List<FunctionParameterSpec> Parameters { get; set; } = new List<FunctionParameterSpec>();
        [DataMember(Order = 5)] public string ColorHex { get; set; } = "#FF2563EB";
        [DataMember(Order = 6)] public bool IsVisible { get; set; } = true;
        [DataMember(Order = 7)] public bool ShowKeyPoints { get; set; } = true;
        [DataMember(Order = 8)] public string InitialTemplateExpression { get; set; } = string.Empty;

        public Dictionary<string, double> BuildParameterMap()
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            if (Parameters != null)
            {
                foreach (FunctionParameterSpec p in Parameters)
                {
                    if (p != null && !string.IsNullOrEmpty(p.Name))
                        map[p.Name] = p.Value;
                }
            }
            return map;
        }

        public double GetParam(string name, double fallback = 0)
        {
            FunctionParameterSpec spec = Parameters?.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
            return spec != null ? spec.Value : fallback;
        }

        public void SetParam(string name, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            FunctionParameterSpec spec = Parameters?.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
            if (spec != null)
                spec.Value = Math.Max(spec.Minimum, Math.Min(spec.Maximum, value));
        }

        public void SetParamExpanding(string name, double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            FunctionParameterSpec spec = Parameters?.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
            if (spec == null) return;
            double clamped = Math.Max(-FunctionParameterSpec.MaximumParameterMagnitude,
                Math.Min(FunctionParameterSpec.MaximumParameterMagnitude, value));
            double margin = Math.Max(5.0, Math.Max(spec.Step * 10.0, Math.Abs(clamped) * 0.25));
            if (clamped < spec.Minimum)
                spec.Minimum = Math.Max(-FunctionParameterSpec.MaximumParameterMagnitude, Math.Floor(clamped - margin));
            if (clamped > spec.Maximum)
                spec.Maximum = Math.Min(FunctionParameterSpec.MaximumParameterMagnitude, Math.Ceiling(clamped + margin));
            spec.Value = clamped;
        }

        public bool SetParamRange(string name, double minimum, double maximum)
        {
            if (double.IsNaN(minimum) || double.IsInfinity(minimum) ||
                double.IsNaN(maximum) || double.IsInfinity(maximum) ||
                maximum <= minimum)
                return false;

            FunctionParameterSpec spec = Parameters?.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
            if (spec == null) return false;
            double clampedMin = Math.Max(-FunctionParameterSpec.MaximumParameterMagnitude, minimum);
            double clampedMax = Math.Min(FunctionParameterSpec.MaximumParameterMagnitude, maximum);
            if (clampedMax <= clampedMin) return false;
            spec.Minimum = clampedMin;
            spec.Maximum = clampedMax;
            spec.Value = Math.Max(clampedMin, Math.Min(clampedMax, spec.Value));
            return true;
        }

        public void SetAllParameterRanges(double minimum, double maximum, bool preservePositiveFrequency = true)
        {
            if (Parameters == null || double.IsNaN(minimum) || double.IsInfinity(minimum) ||
                double.IsNaN(maximum) || double.IsInfinity(maximum) || maximum <= minimum)
                return;

            foreach (FunctionParameterSpec spec in Parameters)
            {
                if (spec == null) continue;
                double paramMin = minimum;
                double paramMax = maximum;
                if (preservePositiveFrequency &&
                    Family == FunctionFamily.Trigonometric &&
                    string.Equals(spec.Name, "w", StringComparison.Ordinal) &&
                    spec.Value >= 0.1 &&
                    paramMin < 0.1 &&
                    paramMax > 0.1)
                {
                    paramMin = 0.1;
                }
                SetParamRange(spec.Name, paramMin, paramMax);
            }
        }

        public void ResetParameters()
        {
            if (Parameters != null)
            {
                foreach (FunctionParameterSpec p in Parameters)
                {
                    if (p == null) continue;
                    p.Value = p.DefaultValue;
                    double bound = FunctionParameterSpec.ComputeDefaultBound(p.DefaultValue);
                    if (Family == FunctionFamily.Trigonometric && string.Equals(p.Name, "w", StringComparison.Ordinal))
                    {
                        p.Minimum = p.DefaultValue >= 0.1
                            ? 0.1
                            : (p.DefaultValue > 0 ? Math.Min(0.001, p.DefaultValue) : Math.Min(-bound, Math.Floor(p.DefaultValue - 2.0)));
                        p.Maximum = bound;
                    }
                    else if (Family == FunctionFamily.Trigonometric && string.Equals(p.Name, "p", StringComparison.Ordinal))
                    {
                        double pBound = Math.Min(FunctionParameterSpec.MaximumParameterMagnitude,
                            Math.Max(6.3, Math.Ceiling(Math.Abs(p.DefaultValue) + Math.PI)));
                        p.Minimum = -pBound;
                        p.Maximum = pBound;
                    }
                    else
                    {
                        p.Minimum = -bound;
                        p.Maximum = bound;
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(InitialTemplateExpression))
                TemplateExpression = InitialTemplateExpression;
        }

        public FunctionCurveState Clone() => new FunctionCurveState
        {
            Id = Id,
            Family = Family,
            TemplateExpression = TemplateExpression,
            InitialTemplateExpression = InitialTemplateExpression,
            TrigKind = TrigKind,
            Parameters = Parameters?.Select(p => p.Clone()).ToList() ?? new List<FunctionParameterSpec>(),
            ColorHex = ColorHex,
            IsVisible = IsVisible,
            ShowKeyPoints = ShowKeyPoints
        };

        public string ToJson()
        {
            using (var ms = new MemoryStream())
            {
                Serializer.WriteObject(ms, this);
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        public static FunctionCurveState FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return null;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                using (var ms = new MemoryStream(bytes))
                    return Serializer.ReadObject(ms) as FunctionCurveState;
            }
            catch
            {
                return null;
            }
        }
    }

    [DataContract]
    public sealed class FunctionViewportState
    {
        [DataMember(Order = 0)] public double XMin { get; set; } = -6;
        [DataMember(Order = 1)] public double XMax { get; set; } = 6;
        [DataMember(Order = 2)] public double YMin { get; set; } = -4;
        [DataMember(Order = 3)] public double YMax { get; set; } = 6;
        [DataMember(Order = 4)] public double XTick { get; set; } = 1;
        [DataMember(Order = 5)] public double YTick { get; set; } = 1;
        [DataMember(Order = 6)] public bool UsePiTicks { get; set; }
        [DataMember(Order = 7)] public bool ShowGrid { get; set; } = true;
        [DataMember(Order = 8)] public bool DarkBoardTheme { get; set; }
        [DataMember(Order = 9)] public bool ShowAxisTicks { get; set; } = true;

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            ShowGrid = true;
            ShowAxisTicks = true;
        }

        public FunctionViewportState Clone() => new FunctionViewportState
        {
            XMin = XMin,
            XMax = XMax,
            YMin = YMin,
            YMax = YMax,
            XTick = XTick,
            YTick = YTick,
            UsePiTicks = UsePiTicks,
            ShowGrid = ShowGrid,
            DarkBoardTheme = DarkBoardTheme,
            ShowAxisTicks = ShowAxisTicks
        };
    }

    public readonly struct HandwritingPoint2D
    {
        public HandwritingPoint2D(double x, double y)
        {
            X = x;
            Y = y;
        }

        public double X { get; }
        public double Y { get; }
    }

    public sealed class HandwritingStroke2D
    {
        public HandwritingStroke2D(IReadOnlyList<HandwritingPoint2D> points)
        {
            Points = points ?? Array.Empty<HandwritingPoint2D>();
        }

        public IReadOnlyList<HandwritingPoint2D> Points { get; }
    }

    public sealed class FunctionRecognitionCandidate
    {
        public FunctionRecognitionCandidate(
            string rawExpression,
            string normalizedExpression,
            string printedFormula,
            FunctionFamily family,
            double confidence,
            FunctionCurveState curveState)
        {
            RawExpression = rawExpression ?? string.Empty;
            NormalizedExpression = normalizedExpression ?? string.Empty;
            PrintedFormula = printedFormula ?? string.Empty;
            Family = family;
            Confidence = confidence;
            CurveState = curveState;
        }

        public string RawExpression { get; }
        public string NormalizedExpression { get; }
        public string PrintedFormula { get; }
        public FunctionFamily Family { get; }
        public double Confidence { get; }
        public FunctionCurveState CurveState { get; }
    }

    public sealed class FunctionRecognitionResult
    {
        public FunctionRecognitionResult(
            bool success,
            IReadOnlyList<FunctionRecognitionCandidate> candidates,
            string rawRecognizerOutput,
            string errorMessage = null)
        {
            Success = success;
            Candidates = candidates ?? Array.Empty<FunctionRecognitionCandidate>();
            RawRecognizerOutput = rawRecognizerOutput ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
        }

        public bool Success { get; }
        public IReadOnlyList<FunctionRecognitionCandidate> Candidates { get; }
        public FunctionRecognitionCandidate Best => Candidates.Count > 0 ? Candidates[0] : null;
        public string RawRecognizerOutput { get; }
        public string ErrorMessage { get; }
    }
}
