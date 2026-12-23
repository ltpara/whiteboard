using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;
using CoreModels = SolidGeometry.Core.Models;

namespace Whiteboard.Core.Models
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
    public enum BoardSolidRenderMode
    {
        [EnumMember] Translucent = 0,
        [EnumMember] Solid = 1,
        [EnumMember] Wireframe = 2
    }

    [DataContract]
    public enum BoardCubeNetPattern
    {
        [EnumMember] Cross141 = 0,
        [EnumMember] Offset141 = 1,
        [EnumMember] Shift141 = 2,
        [EnumMember] Edge141 = 3,
        [EnumMember] Tail141 = 4,
        [EnumMember] Step141 = 5,
        [EnumMember] Pattern231A = 6,
        [EnumMember] Pattern231B = 7,
        [EnumMember] Pattern231C = 8,
        [EnumMember] Stairs222 = 9,
        [EnumMember] Pattern33 = 10
    }

    [DataContract]
    public enum BoardSolidSectionMode
    {
        [EnumMember] None = 0,
        [EnumMember] Horizontal = 1,
        [EnumMember] Arbitrary = 2
    }

    [DataContract]
    public sealed class BoardSolidEdgeAnchor
    {
        [DataMember(Order = 0)] public int EdgeIndex { get; set; }
        [DataMember(Order = 1)] public double Parameter { get; set; }

        public BoardSolidEdgeAnchor() { }

        public BoardSolidEdgeAnchor(int edgeIndex, double parameter)
        {
            EdgeIndex = edgeIndex;
            Parameter = parameter;
        }

        public BoardSolidEdgeAnchor Clone() => new BoardSolidEdgeAnchor(EdgeIndex, Parameter);
    }

    [DataContract]
    public sealed class BoardSolidFaceColor
    {
        [DataMember(Order = 0)] public int FaceIndex { get; set; }
        [DataMember(Order = 1)] public string ColorHex { get; set; }

        public BoardSolidFaceColor() { }

        public BoardSolidFaceColor(int faceIndex, string colorHex)
        {
            FaceIndex = faceIndex;
            ColorHex = colorHex;
        }

        public BoardSolidFaceColor Clone() => new BoardSolidFaceColor(FaceIndex, ColorHex);
    }

    [DataContract]
    public sealed class BoardSolidGeometry
    {
        public const double DrawingWidth = 420;
        public const double DrawingHeight = 318;
        public const double HeaderHeight = 76;
        public const double DefaultElementHeight = HeaderHeight + DrawingHeight;
        public const double MinimumWidth = 280;
        public const double MinimumHeight = 240;

        // Legacy Schema 22-25 fields (preserved exact Order 0..7)
        [DataMember(Order = 0)] public SolidGeometryKind Kind { get; set; }
        [DataMember(Order = 1)] public double YawDegrees { get; set; } = 35;
        [DataMember(Order = 2)] public double PitchDegrees { get; set; } = 22;
        [DataMember(Order = 3)] public bool SectionEnabled { get; set; }
        [DataMember(Order = 4)] public double SectionPosition { get; set; } = 0.5;
        [DataMember(Order = 5)] public int StackColumns { get; set; } = 2;
        [DataMember(Order = 6)] public int StackRows { get; set; } = 2;
        [DataMember(Order = 7)] public int StackLayers { get; set; } = 2;

        // Schema 26 extensions
        [DataMember(Order = 8)] public double RollDegrees { get; set; }
        [DataMember(Order = 9)] public double[] OrientationQuaternion { get; set; }
        [DataMember(Order = 10)] public BoardSolidRenderMode RenderMode { get; set; } = BoardSolidRenderMode.Translucent;
        [DataMember(Order = 11)] public double FillOpacity { get; set; } = 0.44;
        [DataMember(Order = 12)] public bool ShowHiddenEdges { get; set; } = true;
        [DataMember(Order = 13)] public string BaseColorHex { get; set; } = CoreModels.SolidGeometryState.DefaultBaseColorHex;
        [DataMember(Order = 14)] public List<BoardSolidFaceColor> FaceColors { get; set; } = new List<BoardSolidFaceColor>();
        [DataMember(Order = 15)] public double UnfoldProgress { get; set; }
        [DataMember(Order = 16)] public BoardCubeNetPattern CubeNetPattern { get; set; } = BoardCubeNetPattern.Cross141;
        [DataMember(Order = 17)] public bool ShowThreeViews { get; set; }
        [DataMember(Order = 18)] public bool ShowVertexLabels { get; set; }
        [DataMember(Order = 19)] public BoardSolidSectionMode SectionMode { get; set; } = BoardSolidSectionMode.None;
        [DataMember(Order = 20)] public List<BoardSolidEdgeAnchor> SectionAnchors { get; set; } = new List<BoardSolidEdgeAnchor>();
        [DataMember(Order = 21)] public double SectionNormalOffset { get; set; }
        [DataMember(Order = 22)] public double SectionSplitGap { get; set; }
        [DataMember(Order = 23)] public string SectionColorHex { get; set; } = CoreModels.SolidGeometryState.DefaultSectionColorHex;
        [DataMember(Order = 24)] public bool OrthographicProjection { get; set; }
        [DataMember(Order = 25)] public bool HideGroundShadow { get; set; }
        [DataMember(Order = 26)] public double ZoomScale { get; set; } = CoreModels.SolidGeometryState.DefaultZoomScale;
        [DataMember(Order = 27)] public bool ShowSectionCard { get; set; }
        [DataMember(Order = 28, EmitDefaultValue = false)] public double[] SectionPlaneNormal { get; set; }
        [DataMember(Order = 29, EmitDefaultValue = false)] public double SectionPlaneBaseOffset { get; set; }
        [DataMember(Order = 30)] public bool ShowSectionHandles { get; set; }

        public BoardSolidGeometry Clone() => new BoardSolidGeometry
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
            FaceColors = FaceColors?.Select(item => item.Clone()).ToList() ?? new List<BoardSolidFaceColor>(),
            UnfoldProgress = UnfoldProgress,
            CubeNetPattern = CubeNetPattern,
            ShowThreeViews = ShowThreeViews,
            ShowVertexLabels = ShowVertexLabels,
            SectionMode = SectionMode,
            SectionAnchors = SectionAnchors?.Select(item => item.Clone()).ToList() ?? new List<BoardSolidEdgeAnchor>(),
            SectionNormalOffset = SectionNormalOffset,
            SectionSplitGap = SectionSplitGap,
            SectionColorHex = SectionColorHex,
            OrthographicProjection = OrthographicProjection,
            HideGroundShadow = HideGroundShadow,
            ZoomScale = ZoomScale > 0 ? ZoomScale : CoreModels.SolidGeometryState.DefaultZoomScale,
            ShowSectionCard = ShowSectionCard,
            SectionPlaneNormal = SectionPlaneNormal != null ? (double[])SectionPlaneNormal.Clone() : null,
            SectionPlaneBaseOffset = SectionPlaneBaseOffset,
            ShowSectionHandles = ShowSectionHandles
        };

        public CoreModels.SolidGeometryState ToCoreState()
        {
            var state = new CoreModels.SolidGeometryState
            {
                Kind = (CoreModels.SolidGeometryKind)(int)Kind,
                YawDegrees = YawDegrees,
                PitchDegrees = PitchDegrees,
                SectionEnabled = SectionEnabled,
                SectionPosition = SectionPosition,
                StackColumns = StackColumns,
                StackRows = StackRows,
                StackLayers = StackLayers,
                RollDegrees = RollDegrees,
                OrientationQuaternion = OrientationQuaternion != null ? (double[])OrientationQuaternion.Clone() : null,
                RenderMode = (CoreModels.SolidRenderMode)(int)RenderMode,
                FillOpacity = FillOpacity > 0 ? FillOpacity : 0.44,
                ShowHiddenEdges = ShowHiddenEdges,
                BaseColorHex = string.IsNullOrWhiteSpace(BaseColorHex) ? CoreModels.SolidGeometryState.DefaultBaseColorHex : BaseColorHex,
                FaceColors = FaceColors?.Select(c => new CoreModels.SolidFaceColor(c.FaceIndex, c.ColorHex)).ToList()
                    ?? new List<CoreModels.SolidFaceColor>(),
                UnfoldProgress = UnfoldProgress,
                CubeNetPattern = (CoreModels.CubeNetPattern)(int)CubeNetPattern,
                ShowThreeViews = ShowThreeViews,
                ShowVertexLabels = ShowVertexLabels,
                SectionMode = (CoreModels.SolidSectionMode)(int)SectionMode,
                SectionAnchors = SectionAnchors?.Select(a => new CoreModels.SolidEdgeAnchor(a.EdgeIndex, a.Parameter)).ToList()
                    ?? new List<CoreModels.SolidEdgeAnchor>(),
                SectionNormalOffset = SectionNormalOffset,
                SectionSplitGap = SectionSplitGap,
                SectionColorHex = string.IsNullOrWhiteSpace(SectionColorHex) ? CoreModels.SolidGeometryState.DefaultSectionColorHex : SectionColorHex,
                OrthographicProjection = OrthographicProjection,
                HideGroundShadow = HideGroundShadow,
                ZoomScale = ZoomScale > 0 ? ZoomScale : CoreModels.SolidGeometryState.DefaultZoomScale,
                ShowSectionCard = ShowSectionCard,
                SectionPlaneNormal = SectionPlaneNormal != null ? (double[])SectionPlaneNormal.Clone() : null,
                SectionPlaneBaseOffset = SectionPlaneBaseOffset,
                ShowSectionHandles = ShowSectionHandles
            };
            state.NormalizeAfterDeserialize();
            return state;
        }

        public void ApplyCoreState(CoreModels.SolidGeometryState state)
        {
            if (state == null) return;
            Kind = (SolidGeometryKind)(int)state.Kind;
            YawDegrees = state.YawDegrees;
            PitchDegrees = state.PitchDegrees;
            SectionEnabled = state.SectionEnabled;
            SectionPosition = state.SectionPosition;
            StackColumns = state.StackColumns;
            StackRows = state.StackRows;
            StackLayers = state.StackLayers;
            RollDegrees = state.RollDegrees;
            OrientationQuaternion = state.OrientationQuaternion != null ? (double[])state.OrientationQuaternion.Clone() : null;
            RenderMode = (BoardSolidRenderMode)(int)state.RenderMode;
            FillOpacity = state.FillOpacity;
            ShowHiddenEdges = state.ShowHiddenEdges;
            BaseColorHex = state.BaseColorHex;
            FaceColors = state.FaceColors?.Select(c => new BoardSolidFaceColor(c.FaceIndex, c.ColorHex)).ToList()
                ?? new List<BoardSolidFaceColor>();
            UnfoldProgress = state.UnfoldProgress;
            CubeNetPattern = (BoardCubeNetPattern)(int)state.CubeNetPattern;
            ShowThreeViews = state.ShowThreeViews;
            ShowVertexLabels = state.ShowVertexLabels;
            SectionMode = (BoardSolidSectionMode)(int)state.SectionMode;
            SectionAnchors = state.SectionAnchors?.Select(a => new BoardSolidEdgeAnchor(a.EdgeIndex, a.Parameter)).ToList()
                ?? new List<BoardSolidEdgeAnchor>();
            SectionNormalOffset = state.SectionNormalOffset;
            SectionSplitGap = state.SectionSplitGap;
            SectionColorHex = state.SectionColorHex;
            OrthographicProjection = state.OrthographicProjection;
            HideGroundShadow = state.HideGroundShadow;
            ZoomScale = state.EffectiveZoom;
            ShowSectionCard = state.ShowSectionCard;
            SectionPlaneNormal = state.SectionPlaneNormal != null ? (double[])state.SectionPlaneNormal.Clone() : null;
            SectionPlaneBaseOffset = state.SectionPlaneBaseOffset;
            ShowSectionHandles = state.ShowSectionHandles;
        }

        public static BoardSolidGeometry FromCoreState(CoreModels.SolidGeometryState state)
        {
            var result = new BoardSolidGeometry();
            result.ApplyCoreState(state);
            return result;
        }

        public void ApplyLegacySchemaDefaults()
        {
            RenderMode = BoardSolidRenderMode.Solid;
            FillOpacity = 0.72;
            ShowHiddenEdges = true;
            if (string.IsNullOrWhiteSpace(BaseColorHex)) BaseColorHex = CoreModels.SolidGeometryState.DefaultBaseColorHex;
            if (string.IsNullOrWhiteSpace(SectionColorHex)) SectionColorHex = CoreModels.SolidGeometryState.DefaultSectionColorHex;
            if (FaceColors == null) FaceColors = new List<BoardSolidFaceColor>();
            if (SectionAnchors == null) SectionAnchors = new List<BoardSolidEdgeAnchor>();
            SectionMode = SectionEnabled ? BoardSolidSectionMode.Horizontal : BoardSolidSectionMode.None;
            UnfoldProgress = 0;
            CubeNetPattern = BoardCubeNetPattern.Cross141;
            ShowThreeViews = false;
            ShowVertexLabels = false;
            SectionNormalOffset = 0;
            SectionSplitGap = 0;
            ZoomScale = CoreModels.SolidGeometryState.DefaultZoomScale;
            ShowSectionCard = false;
            SectionPlaneNormal = null;
            SectionPlaneBaseOffset = 0;
            ShowSectionHandles = false;
        }

        public void SetKind(SolidGeometryKind kind)
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), kind))
                throw new ArgumentOutOfRangeException(nameof(kind));
            CoreModels.SolidGeometryState core = ToCoreState();
            core.SetKind((CoreModels.SolidGeometryKind)(int)kind);
            ApplyCoreState(core);
        }

        public void SetRotation(double yawDegrees, double pitchDegrees)
        {
            CoreModels.SolidGeometryState core = ToCoreState();
            core.SetRotation(yawDegrees, pitchDegrees);
            ApplyCoreState(core);
        }

        public void Rotate(double yawDelta, double pitchDelta)
        {
            SetRotation(YawDegrees + yawDelta, PitchDegrees + pitchDelta);
        }

        public void SetSectionEnabled(bool enabled)
        {
            CoreModels.SolidGeometryState core = ToCoreState();
            core.SetSectionEnabled(enabled);
            ApplyCoreState(core);
        }

        public void SetSectionPosition(double position)
        {
            CoreModels.SolidGeometryState core = ToCoreState();
            core.SetSectionPosition(position);
            ApplyCoreState(core);
        }

        public void SetStackDimensions(int columns, int rows, int layers)
        {
            CoreModels.SolidGeometryState core = ToCoreState();
            core.SetStackDimensions(columns, rows, layers);
            ApplyCoreState(core);
        }

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(SolidGeometryKind), Kind) ||
                !Enum.IsDefined(typeof(BoardSolidRenderMode), RenderMode) ||
                !Enum.IsDefined(typeof(BoardCubeNetPattern), CubeNetPattern) ||
                !Enum.IsDefined(typeof(BoardSolidSectionMode), SectionMode))
                throw new InvalidOperationException("立体几何的形状、渲染模式、展开图或截面类型无效。");
            ToCoreState().Validate();
        }
    }
}
