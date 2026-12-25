using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using SolidGeometry.Core.Math3D;

namespace SolidGeometry.Core.Models
{
    [DataContract]
    public enum SolidGeometryKind
    {
        [EnumMember] Cube = 0,
        [EnumMember] Cuboid = 1,
        [EnumMember] Cylinder = 2,
        [EnumMember] TriangularPrism = 3,
        [EnumMember] StackedCubes = 4,
        [EnumMember] Cone = 5,
        [EnumMember] Sphere = 6,
        [EnumMember] TriangularPyramid = 7,
        [EnumMember] SquarePyramid = 8
    }

    [DataContract]
    public enum SolidRenderMode
    {
        [EnumMember] Translucent = 0,
        [EnumMember] Solid = 1,
        [EnumMember] Wireframe = 2
    }

    [DataContract]
    public enum CubeNetPattern
    {
        [EnumMember] Cross141 = 0,     // 1-4-1: top on back(3), bottom on root(0) -> classic cross
        [EnumMember] Offset141 = 1,    // 1-4-1: top on left(4)
        [EnumMember] Shift141 = 2,     // 1-4-1: front-right-back-left strip with shifted caps
        [EnumMember] Edge141 = 3,      // 1-4-1: T-shape
        [EnumMember] Tail141 = 4,      // 1-4-1: long tail variant
        [EnumMember] Step141 = 5,      // 1-4-1: staggered caps
        [EnumMember] Pattern231A = 6,  // 2-3-1 variant A
        [EnumMember] Pattern231B = 7,  // 2-3-1 variant B
        [EnumMember] Pattern231C = 8,  // 2-3-1 variant C
        [EnumMember] Stairs222 = 9,    // 2-2-2 stairs
        [EnumMember] Pattern33 = 10    // 3-3 two rows of three
    }

    [DataContract]
    public enum SolidSectionMode
    {
        [EnumMember] None = 0,
        [EnumMember] Horizontal = 1,
        [EnumMember] Arbitrary = 2
    }

    public enum SolidViewPreset
    {
        Isometric = 0,
        Front = 1,
        Left = 2,
        Top = 3
    }

    [DataContract]
    public sealed class SolidEdgeAnchor
    {
        [DataMember(Order = 0)] public int EdgeIndex { get; set; }
        [DataMember(Order = 1)] public double Parameter { get; set; }

        public SolidEdgeAnchor() { }

        public SolidEdgeAnchor(int edgeIndex, double parameter)
        {
            EdgeIndex = edgeIndex;
            Parameter = parameter;
        }

        public SolidEdgeAnchor Clone() => new SolidEdgeAnchor(EdgeIndex, Parameter);

        public void Validate()
        {
            if (EdgeIndex < 0 || EdgeIndex > 11 ||
                double.IsNaN(Parameter) || double.IsInfinity(Parameter) ||
                Parameter < 0.0 || Parameter > 1.0)
                throw new InvalidOperationException("切面棱控制点索引或参数无效。");
        }
    }

    [DataContract]
    public sealed class SolidFaceColor
    {
        [DataMember(Order = 0)] public int FaceIndex { get; set; }
        [DataMember(Order = 1)] public string ColorHex { get; set; }

        public SolidFaceColor() { }

        public SolidFaceColor(int faceIndex, string colorHex)
        {
            FaceIndex = faceIndex;
            ColorHex = colorHex;
        }

        public SolidFaceColor Clone() => new SolidFaceColor(FaceIndex, ColorHex);

        public void Validate()
        {
            if (FaceIndex < 0 || FaceIndex > 63 || !SolidGeometryState.IsValidHexColor(ColorHex))
                throw new InvalidOperationException("立体几何单面填充颜色无效。");
        }
    }

    [DataContract]
    public sealed class SolidGeometryState
    {
        public const double DefaultWidth = 420;
        public const double DefaultHeight = 394;
        public const double MinimumWidth = 280;
        public const double MinimumHeight = 240;
        public const string DefaultBaseColorHex = "#487CCB";
        public const string DefaultSectionColorHex = "#FAB554";

        [DataMember(Order = 0)] public SolidGeometryKind Kind { get; set; } = SolidGeometryKind.Cube;
        [DataMember(Order = 1)] public double YawDegrees { get; set; } = 35;
        [DataMember(Order = 2)] public double PitchDegrees { get; set; } = 22;
        [DataMember(Order = 3)] public bool SectionEnabled { get; set; }
        [DataMember(Order = 4)] public double SectionPosition { get; set; } = 0.5;
        [DataMember(Order = 5)] public int StackColumns { get; set; } = 2;
        [DataMember(Order = 6)] public int StackRows { get; set; } = 2;
        [DataMember(Order = 7)] public int StackLayers { get; set; } = 2;
        [DataMember(Order = 8)] public double RollDegrees { get; set; }
        [DataMember(Order = 9)] public double[] OrientationQuaternion { get; set; }
        [DataMember(Order = 10)] public SolidRenderMode RenderMode { get; set; } = SolidRenderMode.Translucent;
        [DataMember(Order = 11)] public double FillOpacity { get; set; } = 0.44;
        [DataMember(Order = 12)] public bool ShowHiddenEdges { get; set; } = true;
        [DataMember(Order = 13)] public string BaseColorHex { get; set; } = DefaultBaseColorHex;
        [DataMember(Order = 14)] public List<SolidFaceColor> FaceColors { get; set; } = new List<SolidFaceColor>();
        [DataMember(Order = 15)] public double UnfoldProgress { get; set; }
        [DataMember(Order = 16)] public CubeNetPattern CubeNetPattern { get; set; } = CubeNetPattern.Cross141;
        [DataMember(Order = 17)] public bool ShowThreeViews { get; set; }
        [DataMember(Order = 18)] public bool ShowVertexLabels { get; set; }
        [DataMember(Order = 19)] public SolidSectionMode SectionMode { get; set; } = SolidSectionMode.None;
        [DataMember(Order = 20)] public List<SolidEdgeAnchor> SectionAnchors { get; set; } = new List<SolidEdgeAnchor>();
        [DataMember(Order = 21)] public double SectionNormalOffset { get; set; }
        [DataMember(Order = 22)] public double SectionSplitGap { get; set; }
        [DataMember(Order = 23)] public string SectionColorHex { get; set; } = DefaultSectionColorHex;
        public const double MinZoomScale = 0.45;
        public const double MaxZoomScale = 2.20;
        public const double DefaultZoomScale = 1.0;

        [DataMember(Order = 24)] public bool OrthographicProjection { get; set; }
        [DataMember(Order = 25)] public bool HideGroundShadow { get; set; }
        [DataMember(Order = 26)] public double ZoomScale { get; set; } = DefaultZoomScale;
        [DataMember(Order = 27)] public bool ShowSectionCard { get; set; }
        // Effective arbitrary-section plane in the solid's local world coordinates.
        // SectionAnchors remain the legacy cube-edge handles used by cube editing.
        [DataMember(Order = 28, EmitDefaultValue = false)] public double[] SectionPlaneNormal { get; set; }
        [DataMember(Order = 29, EmitDefaultValue = false)] public double SectionPlaneBaseOffset { get; set; }
        // Editing affordances are hidden in the normal presentation state.
        [DataMember(Order = 30)] public bool ShowSectionHandles { get; set; }

        public double EffectiveZoom => (IsFinite(ZoomScale) && ZoomScale >= MinZoomScale && ZoomScale <= MaxZoomScale)
            ? ZoomScale
            : DefaultZoomScale;

        public void SetZoomScale(double zoom)
        {
            if (!IsFinite(zoom)) throw new ArgumentOutOfRangeException(nameof(zoom));
            ZoomScale = Clamp(zoom, MinZoomScale, MaxZoomScale);
        }

        public bool UsePerspective
        {
            get => !OrthographicProjection;
            set => OrthographicProjection = !value;
        }

        public bool ShowGroundShadow
        {
            get => !HideGroundShadow;
            set => HideGroundShadow = !value;
        }

        public static SolidGeometryState CreateDefault(SolidGeometryKind kind = SolidGeometryKind.Cube)
        {
            var state = new SolidGeometryState { Kind = kind };
            return state;
        }

        public SolidGeometryState Clone() => new SolidGeometryState
        {
            Kind = Kind,
            YawDegrees = YawDegrees,
            PitchDegrees = PitchDegrees,
            SectionEnabled = SectionEnabled,
            SectionPosition = SectionPosition,
            StackColumns = StackColumns,
            StackRows = StackRows,
            StackLayers = StackLayers,
            RollDegrees = RollDegrees,
            OrientationQuaternion = OrientationQuaternion != null ? (double[])OrientationQuaternion.Clone() : null,
            RenderMode = RenderMode,
            FillOpacity = FillOpacity,
            ShowHiddenEdges = ShowHiddenEdges,
            BaseColorHex = BaseColorHex,
            FaceColors = FaceColors?.Select(item => item.Clone()).ToList() ?? new List<SolidFaceColor>(),
            UnfoldProgress = UnfoldProgress,
            CubeNetPattern = CubeNetPattern,
            ShowThreeViews = ShowThreeViews,
            ShowVertexLabels = ShowVertexLabels,
            SectionMode = SectionMode,
            SectionAnchors = SectionAnchors?.Select(item => item.Clone()).ToList() ?? new List<SolidEdgeAnchor>(),
            SectionNormalOffset = SectionNormalOffset,
            SectionSplitGap = SectionSplitGap,
            SectionColorHex = SectionColorHex,
            OrthographicProjection = OrthographicProjection,
            HideGroundShadow = HideGroundShadow,
            ZoomScale = EffectiveZoom,
            ShowSectionCard = ShowSectionCard,
            ShowSectionHandles = ShowSectionHandles
            ,SectionPlaneNormal = SectionPlaneNormal != null ? (double[])SectionPlaneNormal.Clone() : null
            ,SectionPlaneBaseOffset = SectionPlaneBaseOffset
        };

        public void SetKind(SolidGeometryKind kind)
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            SolidGeometryKind previousKind = Kind;
            Kind = kind;
            if (previousKind != kind && SectionMode == SolidSectionMode.Arbitrary)
            {
                SectionAnchors?.Clear();
                SectionPlaneNormal = null;
                SectionPlaneBaseOffset = 0;
                SectionNormalOffset = 0;
                SectionMode = SectionEnabled ? SolidSectionMode.Horizontal : SolidSectionMode.None;
            }
            if (Kind != SolidGeometryKind.Cube)
            {
                UnfoldProgress = 0;
            }
        }

        public void SetRotation(double yawDegrees, double pitchDegrees)
        {
            if (!IsFinite(yawDegrees) || !IsFinite(pitchDegrees))
                throw new ArgumentOutOfRangeException(nameof(yawDegrees));
            YawDegrees = NormalizeAngle360(yawDegrees);
            PitchDegrees = Clamp(pitchDegrees, -70, 70);
            RollDegrees = 0;
            OrientationQuaternion = null;
        }

        public void Rotate(double yawDelta, double pitchDelta)
        {
            SetRotation(YawDegrees + yawDelta, PitchDegrees + pitchDelta);
        }

        /// <summary>
        /// Unrestricted 360-degree touch trackball rotation using quaternion composition.
        /// </summary>
        public void RotateFree(double deltaYawDegrees, double deltaPitchDegrees)
        {
            if (!IsFinite(deltaYawDegrees) || !IsFinite(deltaPitchDegrees))
                throw new ArgumentOutOfRangeException(nameof(deltaYawDegrees));

            Quat current = GetEffectiveOrientation();
            // Horizontal drag rotates around world Z; vertical drag tilts top toward viewer (+X axis)
            Quat qYaw = Quat.FromAxisAngle(new Vec3(0, 0, 1), deltaYawDegrees * Math.PI / 180.0);
            Quat qPitch = Quat.FromAxisAngle(new Vec3(1, 0, 0), deltaPitchDegrees * Math.PI / 180.0);
            Quat next = (qPitch * current * qYaw).Normalized();
            SetOrientationQuaternion(next);

            // Also advance Euler angles so legacy observers and preview keys reflect rotation.
            YawDegrees = NormalizeAngle360(YawDegrees + deltaYawDegrees);
            PitchDegrees = Clamp(PitchDegrees + deltaPitchDegrees, -70, 70);
        }

        public Quat GetEffectiveOrientation()
        {
            if (OrientationQuaternion != null && OrientationQuaternion.Length == 4)
            {
                var q = new Quat(OrientationQuaternion[0], OrientationQuaternion[1],
                    OrientationQuaternion[2], OrientationQuaternion[3]).Normalized();
                if (IsFinite(q.W) && IsFinite(q.X) && IsFinite(q.Y) && IsFinite(q.Z))
                    return q;
            }
            return ComputeEulerOrientation(YawDegrees, PitchDegrees, RollDegrees);
        }

        public void SetOrientationQuaternion(Quat q)
        {
            q = q.Normalized();
            OrientationQuaternion = new[] { q.W, q.X, q.Y, q.Z };
        }

        public static Quat ComputeEulerOrientation(double yawDegrees, double pitchDegrees, double rollDegrees = 0)
        {
            // Camera sits on -Y looking toward +Y with +Z up:
            // Positive pitch rotates +Z toward -Y (tilting the top face toward the viewer for standard isometric top-down view).
            Quat qYaw = Quat.FromAxisAngle(Vec3.UnitZ, yawDegrees * Math.PI / 180.0);
            Quat qPitch = Quat.FromAxisAngle(Vec3.UnitX, pitchDegrees * Math.PI / 180.0);
            Quat qRoll = Quat.FromAxisAngle(Vec3.UnitY, rollDegrees * Math.PI / 180.0);
            return (qRoll * qPitch * qYaw).Normalized();
        }

        public void ApplyViewPreset(SolidViewPreset preset)
        {
            OrientationQuaternion = null;
            RollDegrees = 0;
            switch (preset)
            {
                case SolidViewPreset.Front:
                    YawDegrees = 0;
                    PitchDegrees = 0;
                    break;
                case SolidViewPreset.Left:
                    YawDegrees = 90;
                    PitchDegrees = 0;
                    break;
                case SolidViewPreset.Top:
                    YawDegrees = 0;
                    PitchDegrees = 70;
                    // True top-down exact quaternion (90 deg pitch)
                    SetOrientationQuaternion(ComputeEulerOrientation(0, 90, 0));
                    break;
                default:
                    YawDegrees = 35;
                    PitchDegrees = 22;
                    break;
            }
        }

        public void SetRenderMode(SolidRenderMode mode)
        {
            if (!Enum.IsDefined(typeof(SolidRenderMode), mode))
                throw new ArgumentOutOfRangeException(nameof(mode));
            RenderMode = mode;
        }

        public void SetFillOpacity(double opacity)
        {
            if (!IsFinite(opacity) || opacity < 0.1 || opacity > 1.0)
                throw new ArgumentOutOfRangeException(nameof(opacity));
            FillOpacity = opacity;
        }

        public void SetBaseColor(string hex)
        {
            if (!IsValidHexColor(hex)) throw new ArgumentException("颜色格式无效。", nameof(hex));
            BaseColorHex = hex.ToUpperInvariant();
        }

        public void SetFaceColor(int faceIndex, string hex)
        {
            faceIndex = GetCanonicalFaceIndex(faceIndex);
            if (faceIndex < 0 || faceIndex > 63) throw new ArgumentOutOfRangeException(nameof(faceIndex));
            if (!string.IsNullOrWhiteSpace(hex) && !IsValidHexColor(hex))
                throw new ArgumentException("颜色格式无效。", nameof(hex));
            if (FaceColors == null) FaceColors = new List<SolidFaceColor>();
            FaceColors.RemoveAll(item => item != null && GetCanonicalFaceIndex(item.FaceIndex) == faceIndex);
            if (!string.IsNullOrWhiteSpace(hex))
            {
                FaceColors.Add(new SolidFaceColor(faceIndex, hex.ToUpperInvariant()));
            }
        }

        public string GetFaceColorHex(int faceIndex)
        {
            int canonicalIndex = GetCanonicalFaceIndex(faceIndex);
            SolidFaceColor entry = FaceColors?.FirstOrDefault(item => item != null && item.FaceIndex == canonicalIndex)
                ?? FaceColors?.LastOrDefault(item => item != null && GetCanonicalFaceIndex(item.FaceIndex) == canonicalIndex);
            return entry != null && IsValidHexColor(entry.ColorHex) ? entry.ColorHex : BaseColorHex;
        }

        private int GetCanonicalFaceIndex(int faceIndex)
        {
            // The smooth shells are single paintable surfaces, independent of mesh tessellation.
            if (Kind == SolidGeometryKind.Sphere && faceIndex >= 0 && faceIndex < 200) return 0;
            if (Kind == SolidGeometryKind.Cylinder && faceIndex >= 2 && faceIndex < 30) return 2;
            if (Kind == SolidGeometryKind.Cone && faceIndex >= 1 && faceIndex < 29) return 1;
            return faceIndex;
        }

        public void ClearFaceColors()
        {
            FaceColors?.Clear();
        }

        public void SetUnfoldProgress(double progress)
        {
            if (!IsFinite(progress) || progress < 0.0 || progress > 1.0)
                throw new ArgumentOutOfRangeException(nameof(progress));
            UnfoldProgress = Kind == SolidGeometryKind.Cube ? progress : 0.0;
            if (UnfoldProgress > 1e-4)
            {
                SectionSplitGap = 0;
            }
        }

        public void SetCubeNetPattern(CubeNetPattern pattern)
        {
            if (!Enum.IsDefined(typeof(CubeNetPattern), pattern))
                throw new ArgumentOutOfRangeException(nameof(pattern));
            CubeNetPattern = pattern;
        }

        public void SetSectionEnabled(bool enabled)
        {
            SectionEnabled = enabled;
            if (enabled)
            {
                if (SectionMode == SolidSectionMode.None)
                    SectionMode = SolidSectionMode.Horizontal;
            }
            else
            {
                SectionMode = SolidSectionMode.None;
                SectionSplitGap = 0;
                ShowSectionCard = false;
            }
        }

        public void SetSectionPosition(double position)
        {
            if (!IsFinite(position) || position < 0.1 || position > 0.9)
                throw new ArgumentOutOfRangeException(nameof(position));
            SectionPosition = position;
        }

        public void SetArbitrarySection(IEnumerable<SolidEdgeAnchor> anchors, double normalOffset = 0.0)
        {
            List<SolidEdgeAnchor> list = anchors?.Select(a => a.Clone()).ToList() ?? new List<SolidEdgeAnchor>();
            if (list.Count != 3)
                throw new ArgumentException("任意切面需要恰好 3 个棱控制点。", nameof(anchors));
            foreach (SolidEdgeAnchor anchor in list) anchor.Validate();
            if (!IsFinite(normalOffset) || normalOffset < -1.5 || normalOffset > 1.5)
                throw new ArgumentOutOfRangeException(nameof(normalOffset));

            Vec3 p1 = SolidMeshCatalog.EvaluateCubeEdge(list[0].EdgeIndex, list[0].Parameter);
            Vec3 p2 = SolidMeshCatalog.EvaluateCubeEdge(list[1].EdgeIndex, list[1].Parameter);
            Vec3 p3 = SolidMeshCatalog.EvaluateCubeEdge(list[2].EdgeIndex, list[2].Parameter);
            Vec3 normal = Vec3.Cross(p2 - p1, p3 - p1);
            if (normal.Length < 1e-6)
                throw new ArgumentException("任意切面控制点不能共线。", nameof(anchors));
            normal = NormalizePlaneNormal(normal);
            double baseOffset = Vec3.Dot(normal, p1);
            SectionAnchors = list;
            SectionNormalOffset = normalOffset;
            SectionMode = SolidSectionMode.Arbitrary;
            SectionEnabled = true;
            UnfoldProgress = 0;
            SectionPlaneNormal = new[] { normal.X, normal.Y, normal.Z };
            SectionPlaneBaseOffset = baseOffset;
        }

        public void SetArbitrarySectionPlane(Vec3 normal, double baseOffset,
            double normalOffset = 0.0, IEnumerable<SolidEdgeAnchor> legacyAnchors = null)
        {
            if (!TryNormalizePlaneVector(normal, out Vec3 unitNormal, out double normalScale,
                    out double scaledNormalLength) || !IsFinite(baseOffset))
                throw new ArgumentException("任意切面平面参数无效。", nameof(normal));
            if (!IsFinite(normalOffset) || normalOffset < -1.5 || normalOffset > 1.5)
                throw new ArgumentOutOfRangeException(nameof(normalOffset));

            normal = NormalizePlaneNormal(unitNormal);
            double normalizedBaseOffset = DivideByVectorLength(baseOffset, normalScale, scaledNormalLength);
            if (Vec3.Dot(normal, unitNormal) < 0) normalizedBaseOffset = -normalizedBaseOffset;
            if (!IsFinite(normalizedBaseOffset))
                throw new ArgumentException("\u4efb\u610f\u5207\u9762\u57fa\u70b9\u504f\u79fb\u8d85\u51fa\u53ef\u8868\u793a\u8303\u56f4\u3002", nameof(baseOffset));
            SectionPlaneNormal = new[] { normal.X, normal.Y, normal.Z };
            SectionPlaneBaseOffset = normalizedBaseOffset;
            SectionNormalOffset = normalOffset;
            SectionAnchors = legacyAnchors?.Select(a => a.Clone()).ToList() ?? new List<SolidEdgeAnchor>();
            SectionMode = SolidSectionMode.Arbitrary;
            SectionEnabled = true;
            UnfoldProgress = 0;
        }

        public bool TryGetSectionPlane(out Vec3 normal, out double baseOffset)
        {
            normal = Vec3.Zero;
            baseOffset = 0;
            if (SectionPlaneNormal == null || SectionPlaneNormal.Length != 3 ||
                SectionPlaneNormal.Any(value => !IsFinite(value)))
                return false;
            Vec3 candidate = new Vec3(SectionPlaneNormal[0], SectionPlaneNormal[1], SectionPlaneNormal[2]);
            if (!TryNormalizePlaneVector(candidate, out Vec3 unitNormal, out double normalScale,
                    out double scaledNormalLength) || !IsFinite(SectionPlaneBaseOffset)) return false;
            normal = NormalizePlaneNormal(unitNormal);
            baseOffset = DivideByVectorLength(SectionPlaneBaseOffset, normalScale, scaledNormalLength);
            if (Vec3.Dot(normal, unitNormal) < 0) baseOffset = -baseOffset;
            if (!IsFinite(baseOffset))
            {
                normal = Vec3.Zero;
                baseOffset = 0;
                return false;
            }
            return true;
        }

        public void SetSectionNormalOffset(double offset)
        {
            if (!IsFinite(offset) || offset < -1.5 || offset > 1.5)
                throw new ArgumentOutOfRangeException(nameof(offset));
            SectionNormalOffset = offset;
        }

        public void SetSectionSplitGap(double gap)
        {
            if (!IsFinite(gap) || gap < 0.0 || gap > 1.0)
                throw new ArgumentOutOfRangeException(nameof(gap));
            SectionSplitGap = gap;
            if (gap > 1e-4) UnfoldProgress = 0;
        }

        public void ClearSection()
        {
            SectionEnabled = false;
            SectionMode = SolidSectionMode.None;
            SectionAnchors?.Clear();
            SectionNormalOffset = 0;
            SectionSplitGap = 0;
            SectionPlaneNormal = null;
            SectionPlaneBaseOffset = 0;
            ShowSectionHandles = false;
            ShowSectionCard = false;
        }

        public void SetStackDimensions(int columns, int rows, int layers)
        {
            if (columns < 1 || columns > 5) throw new ArgumentOutOfRangeException(nameof(columns));
            if (rows < 1 || rows > 5) throw new ArgumentOutOfRangeException(nameof(rows));
            if (layers < 1 || layers > 5) throw new ArgumentOutOfRangeException(nameof(layers));
            int oldColumns = StackColumns, oldRows = StackRows, oldLayers = StackLayers;
            if (Kind == SolidGeometryKind.StackedCubes &&
                SectionMode == SolidSectionMode.Arbitrary &&
                TryGetSectionPlane(out Vec3 normal, out double baseOffset))
            {
                double oldSupport = Math.Abs(normal.X) * oldColumns * 0.5 + Math.Abs(normal.Y) * oldRows * 0.5 + Math.Abs(normal.Z) * oldLayers * 0.5;
                double newSupport = Math.Abs(normal.X) * columns * 0.5 + Math.Abs(normal.Y) * rows * 0.5 + Math.Abs(normal.Z) * layers * 0.5;
                if (oldSupport > 1e-8 && newSupport > 1e-8)
                {
                    double margin = Math.Min(0.12, newSupport * 0.08);
                    double currentOffset = baseOffset + SectionNormalOffset;
                    SectionPlaneNormal = new[] { normal.X, normal.Y, normal.Z };
                    SectionPlaneBaseOffset = Clamp((currentOffset / oldSupport) * newSupport,
                        -newSupport + margin, newSupport - margin);
                    SectionNormalOffset = 0;
                }
            }
            StackColumns = columns;
            StackRows = rows;
            StackLayers = layers;
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), Kind) ||
                !Enum.IsDefined(typeof(SolidRenderMode), RenderMode) ||
                !Enum.IsDefined(typeof(CubeNetPattern), CubeNetPattern) ||
                !Enum.IsDefined(typeof(SolidSectionMode), SectionMode) ||
                !IsFinite(YawDegrees) || YawDegrees < 0 || YawDegrees >= 360 ||
                !IsFinite(PitchDegrees) || PitchDegrees < -70 || PitchDegrees > 70 ||
                !IsFinite(RollDegrees) || RollDegrees < 0 || RollDegrees >= 360 ||
                !IsFinite(SectionPosition) || SectionPosition < 0.1 || SectionPosition > 0.9 ||
                !IsFinite(FillOpacity) || FillOpacity < 0.1 || FillOpacity > 1.0 ||
                !IsFinite(UnfoldProgress) || UnfoldProgress < 0.0 || UnfoldProgress > 1.0 ||
                !IsFinite(SectionNormalOffset) || SectionNormalOffset < -1.5 || SectionNormalOffset > 1.5 ||
                !IsFinite(SectionSplitGap) || SectionSplitGap < 0.0 || SectionSplitGap > 1.0 ||
                !IsFinite(ZoomScale) || (ZoomScale != 0.0 && (ZoomScale < MinZoomScale || ZoomScale > MaxZoomScale)) ||
                StackColumns < 1 || StackColumns > 5 ||
                StackRows < 1 || StackRows > 5 ||
                StackLayers < 1 || StackLayers > 5 ||
                !IsValidHexColor(BaseColorHex) ||
                !IsValidHexColor(SectionColorHex))
                throw new InvalidOperationException("立体几何的参数配置无效。");

            if (OrientationQuaternion != null)
            {
                if (OrientationQuaternion.Length != 4 || OrientationQuaternion.Any(v => !IsFinite(v)))
                    throw new InvalidOperationException("立体几何旋转四元数无效。");
                double normSq = OrientationQuaternion.Sum(v => v * v);
                if (normSq < 1e-6)
                    throw new InvalidOperationException("立体几何旋转四元数不能为零向量。");
            }

            if (FaceColors != null)
            {
                if (FaceColors.Count > 24)
                    throw new InvalidOperationException("立体几何单面填色数量超出上限。");
                foreach (SolidFaceColor color in FaceColors)
                {
                    if (color == null) throw new InvalidOperationException("单面填色项不能为空。");
                    color.Validate();
                }
            }

            if (SectionMode == SolidSectionMode.Arbitrary)
            {
                bool hasStoredPlane = TryGetSectionPlane(out _, out _);
                if (!hasStoredPlane && (SectionAnchors == null || SectionAnchors.Count != 3))
                    throw new InvalidOperationException("任意切面必须包含 3 个有效棱控制点。");
                foreach (SolidEdgeAnchor anchor in SectionAnchors ?? new List<SolidEdgeAnchor>())
                {
                    if (anchor == null) throw new InvalidOperationException("切面控制点不能为空。");
                    anchor.Validate();
                }
                if (SectionPlaneNormal != null &&
                    (SectionPlaneNormal.Length != 3 || SectionPlaneNormal.Any(value => !IsFinite(value)) ||
                     !TryNormalizePlaneVector(new Vec3(SectionPlaneNormal[0], SectionPlaneNormal[1], SectionPlaneNormal[2]),
                         out _, out _, out _) ||
                     !IsFinite(SectionPlaneBaseOffset)))
                    throw new InvalidOperationException("任意切面平面参数无效。");
            }
            else if (SectionAnchors != null)
            {
                foreach (SolidEdgeAnchor anchor in SectionAnchors)
                {
                    if (anchor == null) throw new InvalidOperationException("切面控制点不能为空。");
                    anchor.Validate();
                }
            }
        }

        public string ToJson()
        {
            Validate();
            var serializer = new DataContractJsonSerializer(typeof(SolidGeometryState));
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, this);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        public static SolidGeometryState FromJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
                throw new ArgumentException("JSON 内容不能为空。", nameof(json));
            var serializer = new DataContractJsonSerializer(typeof(SolidGeometryState));
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            using (var stream = new MemoryStream(bytes))
            {
                var state = serializer.ReadObject(stream) as SolidGeometryState;
                if (state == null) throw new InvalidOperationException("无法反序列化立体几何状态。");
                state.NormalizeAfterDeserialize();
                state.Validate();
                return state;
            }
        }

        public void NormalizeAfterDeserialize()
        {
            if (string.IsNullOrWhiteSpace(BaseColorHex)) BaseColorHex = DefaultBaseColorHex;
            if (string.IsNullOrWhiteSpace(SectionColorHex)) SectionColorHex = DefaultSectionColorHex;
            if (FillOpacity <= 0) FillOpacity = 0.44;
            if (!IsFinite(ZoomScale) || ZoomScale <= 0) ZoomScale = DefaultZoomScale;
            else ZoomScale = Clamp(ZoomScale, MinZoomScale, MaxZoomScale);
            if (FaceColors == null) FaceColors = new List<SolidFaceColor>();
            if (SectionAnchors == null) SectionAnchors = new List<SolidEdgeAnchor>();
            if (SectionEnabled && SectionMode == SolidSectionMode.None)
                SectionMode = SectionAnchors.Count == 3 ? SolidSectionMode.Arbitrary : SolidSectionMode.Horizontal;
        }

        public static bool IsValidHexColor(string hex)
        {
            if (string.IsNullOrEmpty(hex) || hex.Length != 7 || hex[0] != '#') return false;
            for (int i = 1; i < 7; i++)
            {
                char c = hex[i];
                bool valid = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!valid) return false;
            }
            return true;
        }

        public static double NormalizeAngle360(double value)
        {
            if (!IsFinite(value)) return 0.0;
            value %= 360.0;
            if (value < 0) value += 360.0;
            if (value >= 360.0) value = 0.0;
            return value;
        }

        public static double Clamp(double value, double min, double max) => Math.Max(min, Math.Min(max, value));
        public static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);

        private static bool TryNormalizePlaneVector(Vec3 value, out Vec3 unit, out double scale,
            out double scaledLength)
        {
            unit = Vec3.Zero;
            scale = 0;
            scaledLength = 0;
            if (!IsFinite(value.X) || !IsFinite(value.Y) || !IsFinite(value.Z)) return false;
            scale = Math.Max(Math.Abs(value.X), Math.Max(Math.Abs(value.Y), Math.Abs(value.Z)));
            if (scale == 0) return false;

            double x = value.X / scale;
            double y = value.Y / scale;
            double z = value.Z / scale;
            scaledLength = Math.Sqrt(x * x + y * y + z * z);
            if (scale < 1e-6 / scaledLength) return false;
            unit = new Vec3(x / scaledLength, y / scaledLength, z / scaledLength);
            return true;
        }

        private static double DivideByVectorLength(double value, double scale, double scaledLength) =>
            scale >= 1.0 ? (value / scale) / scaledLength : value / (scale * scaledLength);

        private static Vec3 NormalizePlaneNormal(Vec3 normal)
        {
            normal = normal.Normalized();
            if (normal.Z < -1e-4 || (Math.Abs(normal.Z) <= 1e-4 && normal.Y < -1e-4) ||
                (Math.Abs(normal.Z) <= 1e-4 && Math.Abs(normal.Y) <= 1e-4 && normal.X < 0))
                normal = -normal;
            return normal;
        }
    }
}
