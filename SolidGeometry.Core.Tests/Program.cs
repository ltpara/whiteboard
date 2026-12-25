using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using SolidGeometry.Core.Math3D;
using SolidGeometry.Core.Models;
using SolidGeometry.Core.Recognition;
using SolidGeometry.Core.Rendering;

namespace SolidGeometry.Core.Tests
{
    internal static class Program
    {
        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            try
            {
                Console.WriteLine("1. StateValidationAndJsonRoundTrip...");
                StateValidationAndJsonRoundTrip();
                Console.WriteLine("2. AllElevenCubeNetsUnfoldCoplanarAndNonOverlapping...");
                AllElevenCubeNetsUnfoldCoplanarAndNonOverlapping();
                Console.WriteLine("3. ArbitraryCrossSectionPolygonsAndNaming...");
                ArbitraryCrossSectionPolygonsAndNaming();
                Console.WriteLine("4. CrossSectionAnchorEdgeCrossingAndCutLine...");
                CrossSectionAnchorEdgeCrossingAndCutLine();
                Console.WriteLine("5. SplitCubeHalfMeshesAreClosedAndSeparated...");
                SplitCubeHalfMeshesAreClosedAndSeparated();
                Console.WriteLine("6. ThreeViewsOrthographicAlignment...");
                ThreeViewsOrthographicAlignment();
                Console.WriteLine("7. RenderSceneLayeringAndHitTesting...");
                RenderSceneLayeringAndHitTesting();
                Console.WriteLine("8. OfflineSketchRecognitionBenchmark...");
                OfflineSketchRecognitionBenchmark();
                Console.WriteLine("9. SectionOffsetBoundsPlaneTiltAndAiFusion...");
                SectionOffsetBoundsPlaneTiltAndAiFusion();
                Console.WriteLine("10. SphereAndAllSolidsSectionPresetsAlwaysValidAndAccurate...");
                SphereAndAllSolidsSectionPresetsAlwaysValidAndAccurate();
                Console.WriteLine("10a. CurvedSectionClassificationAndStackResizeRegression...");
                CurvedSectionClassificationAndStackResizeRegression();
                Console.WriteLine("11. NonCubeArbitrarySectionUsesPersistedWorldPlane...");
                NonCubeArbitrarySectionUsesPersistedWorldPlane();
                Console.WriteLine("12. EverySolidBuildsValidMeshSceneAndThreeViews...");
                EverySolidBuildsValidMeshSceneAndThreeViews();
                Console.WriteLine("13. CodeReviewRegressionFixes...");
                CodeReviewRegressionFixes();

                Console.WriteLine("14. CurvedPaintingAndPerspectiveCutLines...");
                CurvedPaintingAndPerspectiveCutLines();

                Console.WriteLine("All SolidGeometry.Core standalone verification checks passed.");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("FAIL: " + ex.Message);
                Console.Error.WriteLine(ex.StackTrace);
                return 1;
            }
        }

        private static void StateValidationAndJsonRoundTrip()
        {
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.RotateFree(42, -28);
            state.SetRenderMode(SolidRenderMode.Translucent);
            state.SetFillOpacity(0.55);
            state.SetBaseColor("#3B82F6");
            state.SetFaceColor(0, "#EF4444");
            state.SetFaceColor(5, "#EF4444");
            state.ShowThreeViews = true;
            state.ShowVertexLabels = true;
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"), 0.15);
            state.SetSectionSplitGap(0.4);
            state.Validate();

            string json = state.ToJson();
            SolidGeometryState restored = SolidGeometryState.FromJson(json);
            Assert(restored.Kind == SolidGeometryKind.Cube &&
                restored.RenderMode == SolidRenderMode.Translucent &&
                Math.Abs(restored.FillOpacity - 0.55) < 1e-6 &&
                restored.BaseColorHex == "#3B82F6" &&
                restored.GetFaceColorHex(0) == "#EF4444" &&
                restored.GetFaceColorHex(5) == "#EF4444" &&
                restored.ShowThreeViews &&
                restored.ShowVertexLabels &&
                restored.SectionMode == SolidSectionMode.Arbitrary &&
                restored.SectionAnchors.Count == 3 &&
                Math.Abs(restored.SectionNormalOffset - 0.15) < 1e-6 &&
                Math.Abs(restored.SectionSplitGap - 0.4) < 1e-6,
                "SolidGeometryState JSON round-trip lost properties.");

            // Reject invalid values
            var invalid = state.Clone();
            invalid.UnfoldProgress = 1.2;
            AssertThrows<InvalidOperationException>(invalid.Validate, "Accepted UnfoldProgress > 1.");

            var badAnchor = state.Clone();
            badAnchor.SectionAnchors[0].EdgeIndex = 12;
            AssertThrows<InvalidOperationException>(badAnchor.Validate, "Accepted EdgeIndex = 12.");

            var badColor = state.Clone();
            badColor.BaseColorHex = "red";
            AssertThrows<InvalidOperationException>(badColor.Validate, "Accepted non-hex color.");

            var largeQuaternion = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            largeQuaternion.OrientationQuaternion = new[] { 1e308, 1e308, 1e308, 1e308 };
            largeQuaternion.Validate();
            Quat normalized = largeQuaternion.GetEffectiveOrientation();
            Vec3 rotated = normalized.Rotate(Vec3.UnitX);
            Assert(Math.Abs(normalized.W - 0.5) < 1e-12 && Math.Abs(normalized.X - 0.5) < 1e-12 &&
                Math.Abs(normalized.Y - 0.5) < 1e-12 && Math.Abs(normalized.Z - 0.5) < 1e-12 &&
                Vec3.Distance(rotated, Vec3.UnitY) < 1e-12,
                "Large finite quaternion components overflowed during normalization.");
            SolidGeometryState largeQuaternionRestored = SolidGeometryState.FromJson(largeQuaternion.ToJson());
            Assert(Vec3.Distance(largeQuaternionRestored.GetEffectiveOrientation().Rotate(Vec3.UnitX), Vec3.UnitY) < 1e-12,
                "Large finite quaternion orientation was lost after JSON round-trip.");

            var largePlane = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            largePlane.SetArbitrarySectionPlane(new Vec3(1e308, 0, 1e308), 1e308);
            Assert(Math.Abs(largePlane.SectionPlaneBaseOffset - Math.Sqrt(0.5)) < 1e-12,
                "Large section-plane inputs overflowed while normalizing the offset.");
            largePlane.SectionPlaneNormal = new[] { 1e308, 0.0, 1e308 };
            largePlane.SectionPlaneBaseOffset = 1e308;
            largePlane.Validate();
            SolidGeometryState largePlaneRestored = SolidGeometryState.FromJson(largePlane.ToJson());
            Assert(largePlaneRestored.TryGetSectionPlane(out Vec3 planeNormal, out double planeOffset) &&
                Math.Abs(planeNormal.X - Math.Sqrt(0.5)) < 1e-12 &&
                Math.Abs(planeNormal.Z - Math.Sqrt(0.5)) < 1e-12 &&
                Math.Abs(planeOffset - Math.Sqrt(0.5)) < 1e-12 &&
                Vec3.Distance(new Vec3(1e308, 0, 1e308).Normalized(), planeNormal) < 1e-12,
                "Large finite section-plane data degraded during normalization or JSON round-trip.");
            CrossSectionResult largePlaneSection = CrossSectionSolver.ComputeSection(largePlaneRestored,
                SolidMeshCatalog.CreateMesh(largePlaneRestored));
            Assert(largePlaneSection.IsValid && Vec3.Distance(largePlaneSection.PlaneNormal, planeNormal) < 1e-12,
                "A large finite section-plane normal did not survive into the rendered cross section.");
        }

        private static void AllElevenCubeNetsUnfoldCoplanarAndNonOverlapping()
        {
            foreach (CubeNetPattern pattern in Enum.GetValues(typeof(CubeNetPattern)))
            {
                SolidMesh unfolded = CubeUnfoldSolver.BuildUnfoldedMesh(pattern, 1.0);
                Assert(unfolded.Faces.Count == 6, $"Net {pattern} did not produce 6 faces.");

                var centers = new List<Vec3>();
                foreach (SolidMeshFace face in unfolded.Faces)
                {
                    Assert(face.Vertices.Count == 4, $"Net {pattern} face {face.FaceIndex} did not have 4 vertices.");
                    foreach (Vec3 v in face.Vertices)
                    {
                        Assert(Math.Abs(v.Z - (-1.0)) < 1e-4,
                            $"Net {pattern} face {face.FaceIndex} vertex was not coplanar at Z=-1 (Z={v.Z:F4}).");
                    }
                    // Verify edge lengths are preserved at 2.0
                    for (int i = 0; i < 4; i++)
                    {
                        double edgeLen = Vec3.Distance(face.Vertices[i], face.Vertices[(i + 1) % 4]);
                        Assert(Math.Abs(edgeLen - 2.0) < 1e-4,
                            $"Net {pattern} distorted edge length to {edgeLen:F4}.");
                    }
                    Vec3 center = new Vec3(
                        face.Vertices.Average(v => v.X),
                        face.Vertices.Average(v => v.Y),
                        face.Vertices.Average(v => v.Z));
                    centers.Add(center);
                }

                // Verify zero face overlap: all 6 face centers must be at least 1.99 apart
                for (int i = 0; i < centers.Count; i++)
                {
                    for (int j = i + 1; j < centers.Count; j++)
                    {
                        double dist = Vec3.Distance(centers[i], centers[j]);
                        Assert(dist >= 1.99,
                            $"Net {pattern} has overlapping faces {i} and {j} (center distance={dist:F4}).");
                    }
                }
            }
        }

        private static void ArbitraryCrossSectionPolygonsAndNaming()
        {
            SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();

            // 1. Equilateral triangle (3 vertices)
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("EquilateralTriangle"));
            CrossSectionResult tri = CrossSectionSolver.ComputeSection(state, cube);
            Assert(tri.IsValid && tri.WorldPolygon.Count == 3 && tri.ShapeName == "正三角形",
                $"Expected 正三角形(3), got {tri.ShapeName}({tri.WorldPolygon.Count}).");

            // 2. Diagonal rectangle (4 vertices)
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("DiagonalRectangle"));
            CrossSectionResult rect = CrossSectionSolver.ComputeSection(state, cube);
            Assert(rect.IsValid && rect.WorldPolygon.Count == 4 && rect.ShapeName == "矩形",
                $"Expected 矩形(4), got {rect.ShapeName}({rect.WorldPolygon.Count}).");

            // 3. Isosceles trapezoid (4 vertices)
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("Trapezoid"));
            CrossSectionResult trap = CrossSectionSolver.ComputeSection(state, cube);
            Assert(trap.IsValid && trap.WorldPolygon.Count == 4 && trap.ShapeName == "等腰梯形",
                $"Expected 等腰梯形(4), got {trap.ShapeName}({trap.WorldPolygon.Count}).");

            // 4. Pentagon (5 vertices)
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("Pentagon"));
            CrossSectionResult pent = CrossSectionSolver.ComputeSection(state, cube);
            Assert(pent.IsValid && pent.WorldPolygon.Count == 5 && pent.ShapeName == "五边形",
                $"Expected 五边形(5), got {pent.ShapeName}({pent.WorldPolygon.Count}).");

            // 5. Regular hexagon (6 vertices)
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"));
            CrossSectionResult hex = CrossSectionSolver.ComputeSection(state, cube);
            Assert(hex.IsValid && hex.WorldPolygon.Count == 6 && hex.ShapeName == "正六边形",
                $"Expected 正六边形(6), got {hex.ShapeName}({hex.WorldPolygon.Count}).");
            Assert(hex.Local2DPolygon.Count == 6, "Hexagon 2D extracted polygon did not have 6 points.");

            // 6. Collinear points return invalid safely without throwing
            CrossSectionResult collinear = CrossSectionSolver.ComputePlaneSection(cube,
                new Vec3(-1, -1, -1), new Vec3(0, -1, -1), new Vec3(1, -1, -1));
            Assert(!collinear.IsValid, "Collinear points produced a valid cross section.");
        }

        private static void CrossSectionAnchorEdgeCrossingAndCutLine()
        {
            SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("EquilateralTriangle"));
            Assert(!state.ShowSectionHandles, "Section handles should be hidden by default.");
            SolidRenderScene scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);
            Assert(scene.AnchorHandles.Count == 0 && scene.NormalHandle == null,
                "Hidden arbitrary section still generated interactive handles.");
            state.ShowSectionHandles = true;
            scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);
            Assert(scene.AnchorHandles.Count == 3 && scene.NormalHandle != null,
                "Interactive arbitrary section did not generate 3 anchor handles and normal handle.");

            // Drag anchor 0 (edge 4: A1-B1) past vertex B1 (5) along edge B1-C1 (5)
            Vec2 targetOnAdjacent = scene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(5, 0.45));
            SolidEdgeAnchor moved = CrossSectionSolver.SolveDraggedAnchor(
                state.SectionAnchors, 0, targetOnAdjacent, scene.Camera.ProjectToScreen, enableSnapping: false);
            Assert(moved.EdgeIndex == 5 && moved.Parameter > 0.1 && moved.Parameter < 0.9,
                $"Expected anchor to cross onto edge 5, got edge {moved.EdgeIndex} t={moved.Parameter:F2}.");
            CrossSectionResult beforeDrag = CrossSectionSolver.ComputeSection(state, cube);
            List<SolidEdgeAnchor> draggedAnchors = state.SectionAnchors.Select(anchor => anchor.Clone()).ToList();
            draggedAnchors[0] = moved;
            state.SetArbitrarySection(draggedAnchors, 0.0);
            CrossSectionResult afterDrag = CrossSectionSolver.ComputeSection(state, cube);
            Assert(beforeDrag.IsValid && afterDrag.IsValid &&
                (Math.Abs(beforeDrag.PlaneOffset - afterDrag.PlaneOffset) > 1e-5 ||
                 Math.Abs(Vec3.Dot(beforeDrag.PlaneNormal, afterDrag.PlaneNormal)) < 0.99999),
                "Dragging an anchor did not update the persisted cutting plane.");

            // Shifted normal offset materializes back onto 3 exact boundary anchors with zero plane drift
            var shiftedAnchors = CrossSectionSolver.MaterializeShiftedAnchors(
                CrossSectionSolver.CreatePresetAnchors("RegularHexagon"), 0.25);
            Assert(shiftedAnchors != null && shiftedAnchors.Count == 3, "MaterializeShiftedAnchors failed.");
            var shiftedState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            shiftedState.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"), 0.25);
            CrossSectionResult secBeforeMat = CrossSectionSolver.ComputeSection(shiftedState, SolidMeshCatalog.CreateCubeMesh());
            shiftedState.SetArbitrarySection(shiftedAnchors, 0.0);
            CrossSectionResult secAfterMat = CrossSectionSolver.ComputeSection(shiftedState, SolidMeshCatalog.CreateCubeMesh());
            Assert(secBeforeMat.IsValid && secAfterMat.IsValid &&
                secBeforeMat.WorldPolygon.Count == secAfterMat.WorldPolygon.Count &&
                Math.Abs(Vec3.Dot(secBeforeMat.PlaneNormal, secAfterMat.PlaneNormal)) > 0.999,
                "Materialized shifted anchors changed the cutting plane.");

            // View cut line across cube center produces valid 3 anchors
            List<SolidEdgeAnchor> cutAnchors = CrossSectionSolver.BuildAnchorsFromViewCutLine(
                state.GetEffectiveOrientation(), new Vec2(-1.4, -0.3), new Vec2(1.4, 0.5));
            Assert(cutAnchors != null && cutAnchors.Count == 3, "View cut line failed to build 3 anchors.");
            state.SetArbitrarySection(cutAnchors);
            CrossSectionResult cutSection = CrossSectionSolver.ComputeSection(state, SolidMeshCatalog.CreateCubeMesh());
            Assert(cutSection.IsValid && cutSection.WorldPolygon.Count >= 3, "View cut line produced invalid section.");
        }

        private static void SplitCubeHalfMeshesAreClosedAndSeparated()
        {
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"));
            state.SetSectionSplitGap(0.6);
            SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();
            CrossSectionResult sec = CrossSectionSolver.ComputeSection(state, cube);
            SplitCubeResult split = CrossSectionSolver.BuildSplitCubeMeshes(cube, sec, state.SectionSplitGap);

            Assert(split != null && split.PositiveHalf.Faces.Count >= 4 && split.NegativeHalf.Faces.Count >= 4,
                "Split cube did not produce two valid closed half-meshes.");
            Assert(split.PositiveHalf.Faces.Any(f => f.IsSectionCap) && split.NegativeHalf.Faces.Any(f => f.IsSectionCap),
                "Split cube halves lacked section cap faces.");
            double posCenterProj = split.PositiveHalf.Faces.SelectMany(f => f.Vertices).Average(v => Vec3.Dot(v, sec.PlaneNormal));
            double negCenterProj = split.NegativeHalf.Faces.SelectMany(f => f.Vertices).Average(v => Vec3.Dot(v, sec.PlaneNormal));
            Assert(posCenterProj > negCenterProj + 0.7, "Split cube halves were not separated along section normal.");
        }

        private static void ThreeViewsOrthographicAlignment()
        {
            var cuboid = SolidGeometryState.CreateDefault(SolidGeometryKind.Cuboid);
            ThreeViewsResult views = ThreeViewsSolver.ComputeThreeViews(cuboid);
            Assert(views.FrontView != null && views.LeftView != null && views.TopView != null,
                "Three views returned null sub-view.");
            // GB/T rules: Front width == Top width (长对正); Front height == Left height (高平齐); Left width == Top height (宽相等)
            Assert(Math.Abs(views.FrontView.Bounds.Width - views.TopView.Bounds.Width) < 1e-4,
                "Front and Top views failed 长对正 alignment.");
            Assert(Math.Abs(views.FrontView.Bounds.Height - views.LeftView.Bounds.Height) < 1e-4,
                "Front and Left views failed 高平齐 alignment.");
            Assert(Math.Abs(views.LeftView.Bounds.Width - views.TopView.Bounds.Height) < 1e-4,
                "Left and Top views failed 宽相等 alignment.");
        }

        private static void RenderSceneLayeringAndHitTesting()
        {
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.ShowHiddenEdges = true;
            state.ShowVertexLabels = true;
            SolidRenderScene scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);

            Assert(scene.FrontFaces.Count == 3 && scene.BackFaces.Count == 3,
                $"Isometric cube should have 3 front and 3 back faces, got {scene.FrontFaces.Count}/{scene.BackFaces.Count}.");
            Assert(scene.HiddenEdges.Count == 3 && scene.VisibleEdges.Count == 9,
                $"Isometric cube should have 9 visible and 3 hidden dashed edges, got {scene.VisibleEdges.Count}/{scene.HiddenEdges.Count}.");
            Assert(scene.Labels.Count == 8, "Cube vertex labels did not emit 8 labels.");

            // Center of front-most face should hit-test to a valid face index
            SolidRenderPolygon topFace = scene.FrontFaces[scene.FrontFaces.Count - 1];
            Vec2 faceCenter = new Vec2(topFace.Points.Average(p => p.X), topFace.Points.Average(p => p.Y));
            int hitFace = SolidSceneBuilder.HitTestFace(scene, faceCenter);
            Assert(hitFace == topFace.FaceIndex, $"Face hit test expected {topFace.FaceIndex}, got {hitFace}.");

            // ZoomScale clamping, JSON round-trip, and exact proportional camera scaling
            state.SetZoomScale(1.65);
            SolidGeometryState roundTripped = SolidGeometryState.FromJson(state.ToJson());
            Assert(Math.Abs(roundTripped.EffectiveZoom - 1.65) < 1e-6, "ZoomScale JSON round-trip failed.");
            SolidRenderScene zoomedScene = SolidSceneBuilder.Build(roundTripped, new Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);
            Assert(Math.Abs(zoomedScene.Camera.Scale / scene.Camera.Scale - 1.65) < 1e-4,
                $"Expected camera scale ratio 1.65, got {zoomedScene.Camera.Scale / scene.Camera.Scale:F4}.");
            state.SetZoomScale(9.9);
            Assert(Math.Abs(state.ZoomScale - SolidGeometryState.MaxZoomScale) < 1e-6, "ZoomScale upper clamp failed.");
            state.SetZoomScale(0.05);
            Assert(Math.Abs(state.ZoomScale - SolidGeometryState.MinZoomScale) < 1e-6, "ZoomScale lower clamp failed.");
        }

        private static void OfflineSketchRecognitionBenchmark()
        {
            var samples = new List<(string Name, SolidGeometryKind Expected, List<SketchStroke2D> Strokes)>
            {
                ("Cube-DoubleSquare", SolidGeometryKind.Cube, MakeCubeDoubleRect(100, 100, 120, 120, 40, -35)),
                ("Cube-DoubleSquare-Jitter", SolidGeometryKind.Cube, AddJitter(MakeCubeDoubleRect(100, 100, 115, 118, 36, -32), 2.5, 1)),
                ("Cube-HexagonY", SolidGeometryKind.Cube, MakeIsometricCubeHexY(200, 200, 90)),
                ("Cube-HexagonY-Jitter", SolidGeometryKind.Cube, AddJitter(MakeIsometricCubeHexY(200, 200, 95), 2.0, 2)),
                ("Cube-FrontAndDepth", SolidGeometryKind.Cube, MakeCubeFrontPlusDepth(120, 120, 110, 110, 42, -36)),
                ("Cube-9VisibleEdgesOnly", SolidGeometryKind.Cube, MakeCubeFrontPlusDepth(130, 130, 115, 115, 38, -32)),
                ("Cube-HeavyJitter-4.5px", SolidGeometryKind.Cube, AddJitter(MakeCubeDoubleRect(100, 100, 125, 122, 40, -35), 4.5, 9)),
                ("Cuboid-Wide", SolidGeometryKind.Cuboid, MakeCubeDoubleRect(80, 140, 210, 95, 45, -35)),
                ("Cuboid-VisibleEdgesOnly", SolidGeometryKind.Cuboid, MakeCubeFrontPlusDepth(80, 150, 200, 95, 45, -34)),
                ("Cuboid-Tall", SolidGeometryKind.Cuboid, MakeCubeDoubleRect(160, 60, 85, 195, 38, -30)),
                ("Cuboid-Wide-Jitter", SolidGeometryKind.Cuboid, AddJitter(MakeCubeDoubleRect(80, 140, 200, 90, 42, -32), 2.5, 3)),
                ("Cylinder-TwoEllipses", SolidGeometryKind.Cylinder, MakeCylinder(200, 120, 65, 22, 160, true)),
                ("Cylinder-TopEllipseBottomArc", SolidGeometryKind.Cylinder, MakeCylinder(200, 120, 65, 22, 160, false)),
                ("Cylinder-Jitter", SolidGeometryKind.Cylinder, AddJitter(MakeCylinder(200, 120, 70, 24, 150, true), 2.0, 4)),
                ("Cone-EllipseApex", SolidGeometryKind.Cone, MakeCone(200, 240, 70, 22, 160, true)),
                ("Cone-ArcApex", SolidGeometryKind.Cone, MakeCone(200, 240, 70, 22, 160, false)),
                ("Cone-Jitter", SolidGeometryKind.Cone, AddJitter(MakeCone(200, 240, 68, 20, 155, true), 2.0, 5)),
                ("Sphere-CircleEquator", SolidGeometryKind.Sphere, MakeSphere(200, 200, 95, true)),
                ("Sphere-CircleArc", SolidGeometryKind.Sphere, MakeSphere(200, 200, 95, false)),
                ("Sphere-Jitter", SolidGeometryKind.Sphere, AddJitter(MakeSphere(200, 200, 90, true), 2.0, 6)),
                ("TriPrism-DoubleTri", SolidGeometryKind.TriangularPrism, MakeTriangularPrism(120, 220, 110, 100, 65, -45)),
                ("TriPrism-Jitter", SolidGeometryKind.TriangularPrism, AddJitter(MakeTriangularPrism(120, 220, 105, 95, 60, -40), 2.0, 7)),
                ("TriPyramid", SolidGeometryKind.TriangularPyramid, MakeTriangularPyramid(200, 90, 150)),
                ("SquarePyramid", SolidGeometryKind.SquarePyramid, MakeSquarePyramid(200, 90, 150))
            };

            int passed = 0;
            var sw = Stopwatch.StartNew();
            foreach (var sample in samples)
            {
                SolidRecognitionResult res = SolidSketchRecognizer.Recognize(sample.Strokes);
                if (res.IsRecognized && res.BestKind == sample.Expected)
                    passed++;
                else
                    Console.WriteLine($"[Warn] Sample {sample.Name}: expected {sample.Expected}, got {res.BestKind} (conf={res.Confidence:F2}, rec={res.IsRecognized})");
            }
            sw.Stop();
            double accuracy = (double)passed / samples.Count;
            double avgMs = sw.Elapsed.TotalMilliseconds / samples.Count;
            Assert(accuracy >= 0.90, $"Sketch recognition accuracy {accuracy:P1} below 90% gate ({passed}/{samples.Count}).");
            Assert(avgMs < 25.0, $"Sketch recognition average latency {avgMs:F2}ms exceeded budget.");

            // Verify trivial 2D shapes (including wobbly/oval/slightly-open/2-arc hand-drawn circles & empty hexagons) are NOT falsely recognized as 3D
            var plainLine = new List<SketchStroke2D> { LineStroke(new Vec2(50, 50), new Vec2(250, 50)) };
            Assert(!SolidSketchRecognizer.Recognize(plainLine).IsRecognized, "Plain line was falsely recognized as 3D.");
            var plainCircle = new List<SketchStroke2D> { EllipseStroke(200, 200, 80, 80, 48) };
            var plainCircleRes = SolidSketchRecognizer.Recognize(plainCircle);
            Assert(!plainCircleRes.IsRecognized && plainCircleRes.IsRejected2DPrimitive,
                "Plain circle without equator was falsely recognized as 3D.");

            // Slightly oval circle (ratio=0.72, previously fell in dead zone 0.68..0.76 and triggered Cuboid!)
            var ovalCircle = new List<SketchStroke2D> { EllipseStroke(200, 200, 100, 72, 48) };
            var ovalCircleRes = SolidSketchRecognizer.Recognize(ovalCircle);
            Assert(!ovalCircleRes.IsRecognized && ovalCircleRes.IsRejected2DPrimitive,
                $"Flat 2D oval (ratio=0.72) was falsely recognized as {ovalCircleRes.BestKind}.");

            // Wobbly hand-drawn 2D circle with jitter and tall aspect
            var wobblyTallCircle = AddJitter(new List<SketchStroke2D> { EllipseStroke(200, 200, 76, 98, 44) }, 4.5, 42);
            var wobblyRes = SolidSketchRecognizer.Recognize(wobblyTallCircle);
            Assert(!wobblyRes.IsRecognized && wobblyRes.IsRejected2DPrimitive,
                $"Wobbly tall 2D circle was falsely recognized as {wobblyRes.BestKind}.");

            // Nearly-closed hand-drawn circle (with small gap)
            var gapCircle = new List<SketchStroke2D> { ArcStroke(200, 200, 85, 78, 0.15, Math.PI * 1.88, 40) };
            var gapRes = SolidSketchRecognizer.Recognize(gapCircle);
            Assert(!gapRes.IsRecognized && gapRes.IsRejected2DPrimitive,
                $"Nearly-closed 2D circle was falsely recognized as {gapRes.BestKind}.");

            // Two-stroke hollow 2D circle (top arc + bottom arc, nothing inside)
            var twoArcCircle = new List<SketchStroke2D>
            {
                ArcStroke(200, 200, 90, 82, 0, Math.PI, 24),
                ArcStroke(200, 200, 90, 82, Math.PI, Math.PI * 2, 24)
            };
            var twoArcRes = SolidSketchRecognizer.Recognize(twoArcCircle);
            Assert(!twoArcRes.IsRecognized && twoArcRes.IsRejected2DPrimitive,
                $"Two-arc hollow 2D circle was falsely recognized as {twoArcRes.BestKind}.");

            // Plain 2D hexagon with no interior Y-junction
            var plainHexOnly = new List<SketchStroke2D> { MakeIsometricCubeHexY(200, 200, 90)[0] };
            var plainHexRes = SolidSketchRecognizer.Recognize(plainHexOnly);
            Assert(!plainHexRes.IsRecognized && plainHexRes.IsRejected2DPrimitive,
                $"Plain 2D hexagon was falsely recognized as {plainHexRes.BestKind}.");

            // Verify 2D plane shape recognition produces accurate standard 2D shapes
            var r2Circle = SolidSketchRecognizer.Recognize2DPlaneShape(plainCircle);
            Assert(r2Circle.IsRecognized && r2Circle.Kind == PlaneShape2DKind.Circle,
                $"Expected 2D Circle, got {r2Circle.Kind} (rec={r2Circle.IsRecognized}).");

            var r2Oval = SolidSketchRecognizer.Recognize2DPlaneShape(ovalCircle);
            Assert(r2Oval.IsRecognized && r2Oval.Kind == PlaneShape2DKind.Ellipse,
                $"Expected 2D Ellipse, got {r2Oval.Kind} (rec={r2Oval.IsRecognized}).");

            var r2GapCircle = SolidSketchRecognizer.Recognize2DPlaneShape(gapCircle);
            Assert(r2GapCircle.IsRecognized && (r2GapCircle.Kind == PlaneShape2DKind.Circle || r2GapCircle.Kind == PlaneShape2DKind.Ellipse),
                $"Expected 2D Circle/Ellipse for gap circle, got {r2GapCircle.Kind}.");

            var r2TwoArc = SolidSketchRecognizer.Recognize2DPlaneShape(twoArcCircle);
            Assert(r2TwoArc.IsRecognized && (r2TwoArc.Kind == PlaneShape2DKind.Circle || r2TwoArc.Kind == PlaneShape2DKind.Ellipse),
                $"Expected 2D Circle/Ellipse for 2-arc circle, got {r2TwoArc.Kind}.");

            var r2Line = SolidSketchRecognizer.Recognize2DPlaneShape(plainLine);
            Assert(r2Line.IsRecognized && r2Line.Kind == PlaneShape2DKind.Line &&
                !SolidSketchRecognizer.CanPotentiallyBe3DSolid(plainLine),
                $"Expected 2D Line (and CanPotentiallyBe3DSolid=false), got {r2Line.Kind}.");

            // Diagonal slightly bowed hand-drawn line (must NEVER be eligible for 3D solid!)
            var bowedDiagLine = new List<SketchStroke2D>
            {
                new SketchStroke2D(Enumerable.Range(0, 15).Select(i =>
                {
                    double t = i / 14.0;
                    return new Vec2(80 + t * 220, 100 + t * 140 + Math.Sin(t * Math.PI) * 18.0);
                }))
            };
            var bowedDiag3D = SolidSketchRecognizer.Recognize(bowedDiagLine);
            var bowedDiag2D = SolidSketchRecognizer.Recognize2DPlaneShape(bowedDiagLine);
            Assert(!bowedDiag3D.IsRecognized && bowedDiag3D.IsRejected2DPrimitive &&
                !SolidSketchRecognizer.CanPotentiallyBe3DSolid(bowedDiagLine) &&
                bowedDiag2D.IsRecognized && bowedDiag2D.Kind == PlaneShape2DKind.Line,
                $"Bowed diagonal line failed: 3D={bowedDiag3D.IsRecognized}/{bowedDiag3D.IsRejected2DPrimitive}, 2D={bowedDiag2D.Kind}.");

            // Fast 4-point horizontal line
            var fastHorizLine = new List<SketchStroke2D>
            {
                new SketchStroke2D(new[] { new Vec2(60, 120), new Vec2(130, 122), new Vec2(210, 121), new Vec2(280, 120) })
            };
            Assert(!SolidSketchRecognizer.CanPotentiallyBe3DSolid(fastHorizLine) &&
                SolidSketchRecognizer.Recognize2DPlaneShape(fastHorizLine).Kind == PlaneShape2DKind.Line,
                "Fast 4-point horizontal line was not cleanly recognized as 2D Line.");

            var r2Square = SolidSketchRecognizer.Recognize2DPlaneShape(new List<SketchStroke2D> { RectStroke(100, 100, 120, 120) });
            Assert(r2Square.IsRecognized && r2Square.Kind == PlaneShape2DKind.Square,
                $"Expected 2D Square, got {r2Square.Kind}.");

            var r2Rect = SolidSketchRecognizer.Recognize2DPlaneShape(new List<SketchStroke2D> { RectStroke(100, 100, 200, 100) });
            Assert(r2Rect.IsRecognized && r2Rect.Kind == PlaneShape2DKind.Rectangle,
                $"Expected 2D Rectangle, got {r2Rect.Kind}.");

            var r2Tri = SolidSketchRecognizer.Recognize2DPlaneShape(new List<SketchStroke2D>
            {
                PolylineStroke(new[] { new Vec2(100, 220), new Vec2(220, 220), new Vec2(160, 110), new Vec2(100, 220) })
            });
            Assert(r2Tri.IsRecognized && r2Tri.Kind == PlaneShape2DKind.Triangle,
                $"Expected 2D Triangle, got {r2Tri.Kind}.");

            var r2Hex = SolidSketchRecognizer.Recognize2DPlaneShape(plainHexOnly);
            Assert(r2Hex.IsRecognized && r2Hex.Kind == PlaneShape2DKind.Hexagon,
                $"Expected 2D Hexagon, got {r2Hex.Kind}.");
        }

        private static void SectionOffsetBoundsPlaneTiltAndAiFusion()
        {
            SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();
            var hexAnchors = CrossSectionSolver.CreatePresetAnchors("RegularHexagon");

            // 1. Valid normal-offset range must always yield a valid >=3-vertex section at both boundaries
            var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(hexAnchors);
            Assert(minOff < 0 && maxOff > 0 && maxOff - minOff > 1.0,
                $"Unexpected normal offset range [{minOff:F3}, {maxOff:F3}].");
            var minState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            minState.SetArbitrarySection(hexAnchors, minOff);
            Assert(CrossSectionSolver.ComputeSection(minState, cube).IsValid,
                "Normal offset lower bound produced invalid cross-section.");
            var maxState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            maxState.SetArbitrarySection(hexAnchors, maxOff);
            Assert(CrossSectionSolver.ComputeSection(maxState, cube).IsValid,
                "Normal offset upper bound produced invalid cross-section.");

            // 2. Rotating an arbitrary section plane produces 3 valid edge anchors and changes normal cleanly
            var rotatedAnchors = CrossSectionSolver.RotateArbitrarySectionPlane(hexAnchors, 0.0, 15.0, -12.0);
            Assert(rotatedAnchors != null && rotatedAnchors.Count == 3,
                "RotateArbitrarySectionPlane failed to produce 3 valid anchors.");
            var rotState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            rotState.SetArbitrarySection(rotatedAnchors, 0.0);
            CrossSectionResult rotSec = CrossSectionSolver.ComputeSection(rotState, cube);
            Assert(rotSec.IsValid && rotSec.WorldPolygon.Count >= 3,
                "Rotated section anchors produced invalid cross-section.");

            // 2a. Rotating an arbitrary section plane on Sphere (including high-latitude small circle) and Cone stays valid
            var highLatSphere = CrossSectionSolver.CreatePresetAnchors("SphereHighLatSmall", SolidGeometryKind.Sphere);
            var rotatedSphere = CrossSectionSolver.RotateArbitrarySectionPlane(highLatSphere, 0.0, 12.0, 15.0, SolidGeometryKind.Sphere);
            Assert(rotatedSphere != null && rotatedSphere.Count == 3,
                "RotateArbitrarySectionPlane failed on SphereHighLatSmall.");
            var sphereRotState = SolidGeometryState.CreateDefault(SolidGeometryKind.Sphere);
            sphereRotState.SetArbitrarySection(rotatedSphere, 0.0);
            SolidMesh sphereMesh = SolidMeshCatalog.CreateMesh(sphereRotState);
            CrossSectionResult sphereRotSec = CrossSectionSolver.ComputeSection(sphereRotState, sphereMesh);
            Assert(sphereRotSec.IsValid && sphereRotSec.IsCurvedBoundary,
                "Rotated Sphere section did not produce a valid circular cross-section.");

            var coneAnchors = CrossSectionSolver.CreatePresetAnchors("ConeTiltedEllipse", SolidGeometryKind.Cone);
            var rotatedCone = CrossSectionSolver.RotateArbitrarySectionPlane(coneAnchors, 0.0, -12.0, 15.0, SolidGeometryKind.Cone);
            Assert(rotatedCone != null && rotatedCone.Count == 3,
                "RotateArbitrarySectionPlane failed on Cone.");
            var coneRotState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cone);
            coneRotState.SetArbitrarySection(rotatedCone, 0.0);
            CrossSectionResult coneRotSec = CrossSectionSolver.ComputeSection(coneRotState, SolidMeshCatalog.CreateMesh(coneRotState));
            Assert(coneRotSec.IsValid && coneRotSec.WorldPolygon.Count >= 3,
                "Rotated Cone section produced invalid cross-section.");

            // 2b. Arbitrary section + 3D split must work on non-cube solids (Cylinder, Sphere, Cone, SquarePyramid) without reverting to Cube
            foreach (SolidGeometryKind nonCubeKind in new[]
            {
                SolidGeometryKind.Cylinder,
                SolidGeometryKind.Sphere,
                SolidGeometryKind.Cone,
                SolidGeometryKind.SquarePyramid
            })
            {
                var st = SolidGeometryState.CreateDefault(nonCubeKind);
                st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("RegularHexagon"), 0.0);
                Assert(st.Kind == nonCubeKind, $"Applying arbitrary section changed {nonCubeKind} to {st.Kind}.");
                SolidMesh m = SolidMeshCatalog.CreateMesh(st);
                CrossSectionResult sec = CrossSectionSolver.ComputeSection(st, m);
                Assert(sec.IsValid && sec.WorldPolygon.Count >= 3,
                    $"Arbitrary section failed on non-cube solid {nonCubeKind}.");
                SplitCubeResult sp = CrossSectionSolver.BuildSplitCubeMeshes(m, sec, 0.45);
                Assert(sp != null && sp.PositiveHalf.Faces.Count > 0 && sp.NegativeHalf.Faces.Count > 0,
                    $"3D split failed on non-cube solid {nonCubeKind}.");
            }

            // 3. ThreeViewsSolver preserves FaceIndex on FilledFaces for per-face color sync
            var coloredCube = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            coloredCube.SetFaceColor(1, "#EF4444"); // Front
            coloredCube.SetFaceColor(5, "#3B82F6"); // Top
            ThreeViewsResult tv = ThreeViewsSolver.ComputeThreeViews(coloredCube);
            Assert(tv.FrontView.FilledFaces.Any(f => f.FaceIndex == 1) &&
                tv.TopView.FilledFaces.Any(f => f.FaceIndex == 5),
                "ThreeViewsSolver did not expose FaceIndex for per-face color sync.");

            // 4. AI feature prompt & fusion work cleanly with Qwen-style label output
            var cubeStrokes = MakeCubeDoubleRect(100, 100, 120, 120, 40, -35);
            SolidRecognitionResult geoRes = SolidSketchRecognizer.Recognize(cubeStrokes);
            string prompt = SolidSketchRecognizer.BuildAiFeaturePrompt(cubeStrokes, geoRes);
            Assert(prompt.Contains("Sketch16x16:") && prompt.Contains("AspectRatio"),
                "BuildAiFeaturePrompt did not emit geometric features and 16x16 raster.");
            Assert(SolidSketchRecognizer.TryParseSolidKindName("TriangularPrism", out SolidGeometryKind parsedKind) &&
                parsedKind == SolidGeometryKind.TriangularPrism &&
                SolidSketchRecognizer.TryParseSolidKindName("正方体", out SolidGeometryKind parsedZh) &&
                parsedZh == SolidGeometryKind.Cube,
                "TryParseSolidKindName failed to parse valid solid labels.");

            var uncertainGeo = new SolidRecognitionResult
            {
                IsRecognized = false,
                BestKind = SolidGeometryKind.Cube,
                Confidence = 0.42,
                BoundingBox = new Rect2D(50, 50, 140, 140)
            };
            SolidRecognitionResult rescued = SolidSketchRecognizer.MergeWithAiPrediction(
                uncertainGeo, SolidGeometryKind.Cylinder, 0.84, new Rect2D(50, 50, 140, 140));
            Assert(rescued.IsRecognized && rescued.BestKind == SolidGeometryKind.Cylinder,
                "MergeWithAiPrediction did not let AI rescue an uncertain sketch.");
        }

        // === Synthetic Sketch Generators ===

        private static List<SketchStroke2D> MakeCubeDoubleRect(double x, double y, double w, double h, double dx, double dy)
        {
            return new List<SketchStroke2D>
            {
                RectStroke(x, y, w, h),
                RectStroke(x + dx, y + dy, w, h),
                LineStroke(new Vec2(x, y), new Vec2(x + dx, y + dy)),
                LineStroke(new Vec2(x + w, y), new Vec2(x + w + dx, y + dy)),
                LineStroke(new Vec2(x + w, y + h), new Vec2(x + w + dx, y + h + dy)),
                LineStroke(new Vec2(x, y + h), new Vec2(x + dx, y + h + dy))
            };
        }

        private static List<SketchStroke2D> MakeCubeFrontPlusDepth(double x, double y, double w, double h, double dx, double dy)
        {
            return new List<SketchStroke2D>
            {
                RectStroke(x, y, w, h),
                PolylineStroke(new[] { new Vec2(x, y), new Vec2(x + dx, y + dy), new Vec2(x + w + dx, y + dy), new Vec2(x + w, y) }),
                PolylineStroke(new[] { new Vec2(x + w + dx, y + dy), new Vec2(x + w + dx, y + h + dy), new Vec2(x + w, y + h) })
            };
        }

        private static List<SketchStroke2D> MakeIsometricCubeHexY(double cx, double cy, double r)
        {
            Vec2[] hex = new Vec2[6];
            for (int i = 0; i < 6; i++)
            {
                double a = (-90 + i * 60) * Math.PI / 180.0;
                hex[i] = new Vec2(cx + Math.Cos(a) * r, cy + Math.Sin(a) * r);
            }
            var closedHex = hex.Concat(new[] { hex[0] }).ToArray();
            var center = new Vec2(cx, cy);
            return new List<SketchStroke2D>
            {
                PolylineStroke(closedHex),
                LineStroke(center, hex[1]),
                LineStroke(center, hex[3]),
                LineStroke(center, hex[5])
            };
        }

        private static List<SketchStroke2D> MakeCylinder(double cx, double topY, double rx, double ry, double h, bool fullBottom)
        {
            var list = new List<SketchStroke2D>
            {
                EllipseStroke(cx, topY, rx, ry, 40),
                LineStroke(new Vec2(cx - rx, topY), new Vec2(cx - rx, topY + h)),
                LineStroke(new Vec2(cx + rx, topY), new Vec2(cx + rx, topY + h))
            };
            if (fullBottom)
                list.Add(EllipseStroke(cx, topY + h, rx, ry, 40));
            else
                list.Add(ArcStroke(cx, topY + h, rx, ry, 0, Math.PI, 24));
            return list;
        }

        private static List<SketchStroke2D> MakeCone(double cx, double baseY, double rx, double ry, double h, bool fullEllipse)
        {
            var apex = new Vec2(cx, baseY - h);
            var list = new List<SketchStroke2D>
            {
                fullEllipse ? EllipseStroke(cx, baseY, rx, ry, 40) : ArcStroke(cx, baseY, rx, ry, 0, Math.PI, 24),
                LineStroke(apex, new Vec2(cx - rx, baseY)),
                LineStroke(apex, new Vec2(cx + rx, baseY))
            };
            return list;
        }

        private static List<SketchStroke2D> MakeSphere(double cx, double cy, double r, bool fullEquator)
        {
            return new List<SketchStroke2D>
            {
                EllipseStroke(cx, cy, r, r, 48),
                fullEquator ? EllipseStroke(cx, cy, r * 0.96, r * 0.28, 36) : ArcStroke(cx, cy, r * 0.96, r * 0.28, 0, Math.PI, 24)
            };
        }

        private static List<SketchStroke2D> MakeTriangularPrism(double x, double y, double w, double h, double dx, double dy)
        {
            Vec2 a = new Vec2(x, y), b = new Vec2(x + w, y), c = new Vec2(x + w * 0.5, y - h);
            Vec2 a2 = a + new Vec2(dx, dy), b2 = b + new Vec2(dx, dy), c2 = c + new Vec2(dx, dy);
            return new List<SketchStroke2D>
            {
                PolylineStroke(new[] { a, b, c, a }),
                PolylineStroke(new[] { a2, b2, c2, a2 }),
                LineStroke(a, a2),
                LineStroke(b, b2),
                LineStroke(c, c2)
            };
        }

        private static List<SketchStroke2D> MakeTriangularPyramid(double cx, double topY, double h)
        {
            Vec2 s = new Vec2(cx, topY);
            Vec2 a = new Vec2(cx - 80, topY + h);
            Vec2 b = new Vec2(cx + 85, topY + h - 10);
            Vec2 c = new Vec2(cx + 5, topY + h + 45);
            return new List<SketchStroke2D>
            {
                LineStroke(s, a), LineStroke(s, b), LineStroke(s, c),
                PolylineStroke(new[] { a, c, b, a })
            };
        }

        private static List<SketchStroke2D> MakeSquarePyramid(double cx, double topY, double h)
        {
            Vec2 s = new Vec2(cx, topY);
            Vec2 a = new Vec2(cx - 90, topY + h);
            Vec2 b = new Vec2(cx + 55, topY + h);
            Vec2 c = new Vec2(cx + 95, topY + h - 42);
            Vec2 d = new Vec2(cx - 50, topY + h - 42);
            return new List<SketchStroke2D>
            {
                PolylineStroke(new[] { a, b, c, d, a }),
                LineStroke(s, a), LineStroke(s, b), LineStroke(s, c), LineStroke(s, d)
            };
        }

        private static SketchStroke2D RectStroke(double x, double y, double w, double h) =>
            PolylineStroke(new[] { new Vec2(x, y), new Vec2(x + w, y), new Vec2(x + w, y + h), new Vec2(x, y + h), new Vec2(x, y) });

        private static SketchStroke2D LineStroke(Vec2 a, Vec2 b) => PolylineStroke(new[] { a, b });

        private static SketchStroke2D PolylineStroke(Vec2[] vertices)
        {
            var stroke = new SketchStroke2D();
            for (int i = 0; i < vertices.Length - 1; i++)
            {
                for (int s = 0; s < 10; s++)
                    stroke.Points.Add(vertices[i] + (vertices[i + 1] - vertices[i]) * (s / 10.0));
            }
            stroke.Points.Add(vertices[vertices.Length - 1]);
            return stroke;
        }

        private static SketchStroke2D EllipseStroke(double cx, double cy, double rx, double ry, int steps)
        {
            var stroke = new SketchStroke2D();
            for (int i = 0; i <= steps; i++)
            {
                double a = Math.PI * 2.0 * i / steps;
                stroke.Points.Add(new Vec2(cx + Math.Cos(a) * rx, cy + Math.Sin(a) * ry));
            }
            return stroke;
        }

        private static SketchStroke2D ArcStroke(double cx, double cy, double rx, double ry, double startRad, double endRad, int steps)
        {
            var stroke = new SketchStroke2D();
            for (int i = 0; i <= steps; i++)
            {
                double a = startRad + (endRad - startRad) * i / steps;
                stroke.Points.Add(new Vec2(cx + Math.Cos(a) * rx, cy + Math.Sin(a) * ry));
            }
            return stroke;
        }

        private static List<SketchStroke2D> AddJitter(List<SketchStroke2D> src, double amp, int seed)
        {
            var rng = new Random(seed);
            return src.Select(s => new SketchStroke2D(s.Points.Select(p =>
                new Vec2(p.X + (rng.NextDouble() * 2 - 1) * amp, p.Y + (rng.NextDouble() * 2 - 1) * amp)))).ToList();
        }

        private static void SphereAndAllSolidsSectionPresetsAlwaysValidAndAccurate()
        {
            // 1. Sphere: every sphere preset and legacy cube preset fallback must yield an exact circle (never polygon / empty)
            SolidMesh sphereMesh = SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(SolidGeometryKind.Sphere));
            string[] spherePresets =
            {
                "SphereHorizontalGreat", "SphereVerticalGreat", "SphereTiltedGreat",
                "SphereOffsetSmall", "SphereHighLatSmall", "EquilateralTriangle", "Trapezoid"
            };
            foreach (string preset in spherePresets)
            {
                var st = SolidGeometryState.CreateDefault(SolidGeometryKind.Sphere);
                st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(preset, SolidGeometryKind.Sphere), 0.0);
                CrossSectionResult sec = CrossSectionSolver.ComputeSection(st, sphereMesh);
                Assert(sec.IsValid && sec.IsCurvedBoundary && (sec.ShapeName == "大圆" || sec.ShapeName == "圆形"),
                    $"Sphere preset '{preset}' expected 大圆/圆形 with curved boundary, got valid={sec.IsValid}, curved={sec.IsCurvedBoundary}, name='{sec.ShapeName}'.");
                Assert(sec.WorldPolygon.Count >= 32,
                    $"Sphere preset '{preset}' expected smooth circle >= 32 samples, got {sec.WorldPolygon.Count}.");

                // Normal-offset range sweep on Sphere must never vanish
                var (minOff, maxOff) = CrossSectionSolver.GetValidNormalOffsetRange(st.SectionAnchors, SolidGeometryKind.Sphere);
                Assert(maxOff > minOff + 0.5, $"Sphere offset range too narrow for '{preset}': [{minOff:F2}, {maxOff:F2}].");
                foreach (double t in new[] { 0.0, 0.25, 0.5, 0.75, 1.0 })
                {
                    st.SetSectionNormalOffset(minOff + (maxOff - minOff) * t);
                    CrossSectionResult swept = CrossSectionSolver.ComputeSection(st, sphereMesh);
                    Assert(swept.IsValid && (swept.ShapeName == "大圆" || swept.ShapeName == "圆形"),
                        $"Sphere normal sweep t={t:F2} for '{preset}' failed: valid={swept.IsValid}, name='{swept.ShapeName}'.");
                }
            }

            // 2. Cylinder & Cone presets must all intersect validly and classify accurately
            string[] cylPresets = { "CylinderHorizontalCircle", "CylinderAxialRect", "CylinderTiltedEllipse", "CylinderVerticalRect", "CylinderArch" };
            SolidMesh cylMesh = SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(SolidGeometryKind.Cylinder));
            foreach (string preset in cylPresets)
            {
                var st = SolidGeometryState.CreateDefault(SolidGeometryKind.Cylinder);
                st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(preset, SolidGeometryKind.Cylinder), 0.0);
                CrossSectionResult sec = CrossSectionSolver.ComputeSection(st, cylMesh);
                Assert(sec.IsValid && !sec.ShapeName.EndsWith("边形"),
                    $"Cylinder preset '{preset}' failed or fell back to generic polygon: valid={sec.IsValid}, name='{sec.ShapeName}'.");
                if (preset == "CylinderTiltedEllipse")
                    Assert(sec.ShapeName == "椭圆", $"Cylinder tilted ellipse was classified as '{sec.ShapeName}'.");
            }

            string[] conePresets = { "ConeAxialTriangle", "ConeHorizontalCircle", "ConeTiltedEllipse", "ConeParabola", "ConeHyperbola" };
            SolidMesh coneMesh = SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(SolidGeometryKind.Cone));
            foreach (string preset in conePresets)
            {
                var st = SolidGeometryState.CreateDefault(SolidGeometryKind.Cone);
                st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(preset, SolidGeometryKind.Cone), 0.0);
                CrossSectionResult sec = CrossSectionSolver.ComputeSection(st, coneMesh);
                Assert(sec.IsValid && !sec.ShapeName.EndsWith("边形"),
                    $"Cone preset '{preset}' failed or fell back to generic polygon: valid={sec.IsValid}, name='{sec.ShapeName}'.");
                if (preset == "ConeTiltedEllipse")
                    Assert(sec.ShapeName == "椭圆", $"Cone tilted ellipse was classified as '{sec.ShapeName}'.");
            }

            // 3. Polyhedra presets must never produce empty sections on any polyhedron solid
            SolidGeometryKind[] polyKinds =
            {
                SolidGeometryKind.Cube, SolidGeometryKind.Cuboid, SolidGeometryKind.StackedCubes,
                SolidGeometryKind.TriangularPrism, SolidGeometryKind.TriangularPyramid, SolidGeometryKind.SquarePyramid
            };
            string[] polyPresets = { "EquilateralTriangle", "DiagonalRectangle", "Trapezoid", "Pentagon", "RegularHexagon" };
            foreach (SolidGeometryKind kind in polyKinds)
            {
                SolidMesh mesh = SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(kind));
                foreach (string preset in polyPresets)
                {
                    var st = SolidGeometryState.CreateDefault(kind);
                    st.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(preset, kind), 0.0);
                    CrossSectionResult sec = CrossSectionSolver.ComputeSection(st, mesh);
                    Assert(sec.IsValid, $"Polyhedron {kind} preset '{preset}' produced an empty cross-section.");
                }
            }
        }

        private static void CurvedSectionClassificationAndStackResizeRegression()
        {
            CrossSectionResult nearGreatCircle = CrossSectionSolver.ComputePlaneSectionByEquation(
                SolidMeshCatalog.CreateMesh(SolidGeometryState.CreateDefault(SolidGeometryKind.Sphere)),
                Vec3.UnitZ, 0.03, SolidGeometryKind.Sphere);
            Assert(nearGreatCircle.IsValid && nearGreatCircle.ShapeName == "圆形",
                "An offset sphere section must not be named a great circle.");

            var stack = SolidGeometryState.CreateDefault(SolidGeometryKind.StackedCubes);
            stack.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("EquilateralTriangle", stack.Kind));
            stack.SetSectionNormalOffset(0.25);
            stack.SetStackDimensions(1, 1, 1);
            CrossSectionResult resized = CrossSectionSolver.ComputeSection(stack, SolidMeshCatalog.CreateMesh(stack));
            Assert(resized.IsValid, "Resizing a stacked solid to 1x1x1 lost its arbitrary section.");
            Assert(stack.SectionNormalOffset == 0,
                "Resizing a stack did not materialize the effective cut-plane offset.");
            double stackSupport = Math.Abs(resized.PlaneNormal.X) * 0.5 +
                Math.Abs(resized.PlaneNormal.Y) * 0.5 + Math.Abs(resized.PlaneNormal.Z) * 0.5;
            Assert(Math.Abs(resized.PlaneOffset) < stackSupport,
                "The resized stack section was not kept inside the solid.");

            SolidGeometryKind[] kinds =
            {
                SolidGeometryKind.Cuboid, SolidGeometryKind.StackedCubes,
                SolidGeometryKind.TriangularPrism, SolidGeometryKind.TriangularPyramid,
                SolidGeometryKind.SquarePyramid
            };
            foreach (SolidGeometryKind kind in kinds)
            {
                string preset = kind == SolidGeometryKind.TriangularPrism || kind == SolidGeometryKind.TriangularPyramid
                    ? "EquilateralTriangle" : "BoxHorizontalRectangle";
                var state = SolidGeometryState.CreateDefault(kind);
                state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors(preset, kind));
                CrossSectionResult section = CrossSectionSolver.ComputeSection(state, SolidMeshCatalog.CreateMesh(state));
                Assert(section.IsValid, $"The curated {kind} section preset is invalid.");
                string expected = kind == SolidGeometryKind.TriangularPyramid ? "正三角形" :
                    kind == SolidGeometryKind.Cuboid
                        ? "矩形" : "正三角形";
                if (kind == SolidGeometryKind.StackedCubes || kind == SolidGeometryKind.SquarePyramid)
                    expected = "正方形";
                Assert(section.ShapeName == expected,
                    $"The {kind} preset expected '{expected}', got '{section.ShapeName}'.");
            }
        }

        private static void NonCubeArbitrarySectionUsesPersistedWorldPlane()
        {
            Quat orientation = Quat.Identity;
            bool built = CrossSectionSolver.TryBuildPlaneFromViewCutLine(
                orientation, new Vec2(-1.2, -0.2), new Vec2(1.2, 0.2),
                out Vec3 normal, out double offset);
            Assert(built, "Could not build a cut plane from the view line.");

            List<SolidEdgeAnchor> legacyAnchors = CrossSectionSolver.BuildAnchorsFromViewCutLine(
                orientation, new Vec2(-1.2, -0.2), new Vec2(1.2, 0.2));
            Assert(legacyAnchors != null && legacyAnchors.Count == 3,
                "The view line did not produce legacy handles for persistence.");

            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cuboid);
            state.SetArbitrarySectionPlane(normal, offset, 0, legacyAnchors);
            CrossSectionResult direct = CrossSectionSolver.ComputePlaneSectionByEquation(
                SolidMeshCatalog.CreateMesh(state), normal, offset, state.Kind);
            CrossSectionResult stored = CrossSectionSolver.ComputeSection(
                state, SolidMeshCatalog.CreateMesh(state));
            Assert(direct.IsValid && stored.IsValid && direct.WorldPolygon.Count == stored.WorldPolygon.Count &&
                Math.Abs(Vec3.Dot(direct.PlaneNormal, stored.PlaneNormal)) > 0.9999 &&
                Math.Abs(direct.PlaneOffset - stored.PlaneOffset) < 1e-6,
                "Non-cube arbitrary section did not use its persisted world plane.");

            SolidGeometryState restored = SolidGeometryState.FromJson(state.ToJson());
            CrossSectionResult roundTrip = CrossSectionSolver.ComputeSection(
                restored, SolidMeshCatalog.CreateMesh(restored));
            Assert(roundTrip.IsValid && Math.Abs(roundTrip.PlaneOffset - stored.PlaneOffset) < 1e-6,
                "Non-cube arbitrary section plane did not survive JSON round-trip.");

            bool edgeFreePlane = CrossSectionSolver.TryBuildPlaneFromViewCutLine(
                orientation, new Vec2(1.1, -1.0), new Vec2(1.1, 1.0),
                out Vec3 edgeFreeNormal, out double edgeFreeOffset);
            Assert(edgeFreePlane && CrossSectionSolver.BuildAnchorsFromViewCutLine(
                orientation, new Vec2(1.1, -1.0), new Vec2(1.1, 1.0)) == null,
                "The non-cube regression setup unexpectedly found cube-edge anchors.");
            var edgeFreeState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cuboid);
            edgeFreeState.SetArbitrarySectionPlane(edgeFreeNormal, edgeFreeOffset);
            CrossSectionResult edgeFreeSection = CrossSectionSolver.ComputeSection(
                edgeFreeState, SolidMeshCatalog.CreateMesh(edgeFreeState));
            Assert(edgeFreeSection.IsValid && edgeFreeState.SectionAnchors.Count == 0,
                "A valid non-cube plane without cube anchors was rejected.");

            var bounds = new Rect2D(0, 0, 640, 480);
            Assert(SolidSceneBuilder.Build(edgeFreeState, bounds, includeInteractiveHandles: true).NormalHandle == null,
                "A non-cube section showed a handle while controls were hidden.");
            edgeFreeState.ShowSectionHandles = true;
            SolidRenderScene scene = SolidSceneBuilder.Build(edgeFreeState, bounds, includeInteractiveHandles: true);
            Assert(scene.NormalHandle != null && scene.AnchorHandles.Count == 0,
                "A non-cube section did not show its normal handle independently of cube anchors.");

            var (minOffset, maxOffset) = CrossSectionSolver.GetValidNormalOffsetRange(edgeFreeState);
            Assert(minOffset < -0.1 && maxOffset > minOffset, "The plane could not be translated inside the cuboid.");
            edgeFreeState.SetSectionNormalOffset(-0.1);
            SolidMesh cuboid = SolidMeshCatalog.CreateMesh(edgeFreeState);
            CrossSectionResult translated = CrossSectionSolver.ComputeSection(edgeFreeState, cuboid);
            Assert(translated.IsValid && Math.Abs(translated.PlaneOffset - (edgeFreeSection.PlaneOffset - 0.1)) < 1e-6,
                "Normal translation did not move the persisted plane.");
            Assert(CrossSectionSolver.TryRotateArbitrarySectionPlane(edgeFreeState, 0, 12,
                out Vec3 rotatedNormal, out double rotatedOffset, out List<SolidEdgeAnchor> rotatedAnchors),
                "A valid non-cube plane could not be tilted without anchors.");
            edgeFreeState.SetArbitrarySectionPlane(rotatedNormal, rotatedOffset, 0, rotatedAnchors);
            CrossSectionResult rotated = CrossSectionSolver.ComputeSection(edgeFreeState, cuboid);
            Assert(rotated.IsValid && edgeFreeState.SectionAnchors.Count == 0 &&
                Math.Abs(Vec3.Dot(rotated.PlaneNormal, translated.PlaneNormal)) < 0.99 &&
                Math.Abs(Vec3.Dot(rotated.PlaneNormal, translated.Centroid) - rotated.PlaneOffset) < 1e-6,
                "Tilting a translated plane did not rotate it around its current centroid.");

            restored.SetKind(SolidGeometryKind.Cylinder);
            Assert(restored.SectionMode == SolidSectionMode.Horizontal &&
                restored.SectionPlaneNormal == null && restored.SectionAnchors.Count == 0,
                "Changing solid type retained an incompatible arbitrary section plane.");
        }

        private static void EverySolidBuildsValidMeshSceneAndThreeViews()
        {
            foreach (SolidGeometryKind kind in Enum.GetValues(typeof(SolidGeometryKind)))
            {
                var state = SolidGeometryState.CreateDefault(kind);
                state.SetSectionEnabled(true);
                state.SetSectionPosition(0.5);
                state.ShowThreeViews = true;
                state.ShowVertexLabels = true;
                state.Validate();

                SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
                Assert(mesh != null && mesh.Faces.Count >= 2,
                    $"{kind} did not produce a usable mesh.");
                Assert(mesh.Edges.Count > 0,
                    $"{kind} did not produce topology edges.");

                List<Vec3> allVertices = mesh.Faces.SelectMany(face => face.Vertices).ToList();
                Vec3 meshCenter = new Vec3(allVertices.Average(v => v.X), allVertices.Average(v => v.Y),
                    allVertices.Average(v => v.Z));
                int outwardSigns = 0;
                foreach (SolidMeshFace face in mesh.Faces)
                {
                    Assert(face.Vertices.Count >= 3,
                        $"{kind} contains a face with fewer than 3 vertices.");
                    Assert(face.Vertices.All(IsFinite),
                        $"{kind} contains a non-finite face vertex.");
                    Vec3 normal = face.ComputeNormal();
                    Assert(IsFinite(normal) && normal.Length > 0.5,
                        $"{kind} contains a degenerate face normal.");
                    Vec3 center = new Vec3(face.Vertices.Average(v => v.X), face.Vertices.Average(v => v.Y),
                        face.Vertices.Average(v => v.Z));
                    double outward = Vec3.Dot(normal, center - meshCenter);
                    if (Math.Abs(outward) > 1e-4)
                        outwardSigns += outward > 0 ? 1 : -1;
                }
                Assert(Math.Abs(outwardSigns) >= mesh.Faces.Count - 1,
                    $"{kind} has inconsistent face winding ({outwardSigns}/{mesh.Faces.Count}).");

                SolidRenderScene scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 520, 380),
                    includeInteractiveHandles: true);
                Assert(scene.Camera != null && scene.FrontFaces.Count + scene.BackFaces.Count > 0,
                    $"{kind} did not build a render scene with faces.");
                Assert(scene.VisibleEdges.Count + scene.HiddenEdges.Count > 0,
                    $"{kind} did not build render edges.");
                Assert(scene.Section == null || !scene.Section.IsValid || scene.Section.WorldPolygon.Count >= 3,
                    $"{kind} produced a malformed section polygon.");

                ThreeViewsResult views = ThreeViewsSolver.ComputeThreeViews(state);
                foreach (OrthographicViewData view in new[] { views.FrontView, views.LeftView, views.TopView })
                {
                    Assert(view != null && view.Bounds.Width > 0 && view.Bounds.Height > 0,
                        $"{kind} produced an empty orthographic view.");
                    Assert(view.FilledPolygons.Count > 0 && view.Segments.Count > 0,
                        $"{kind} produced an incomplete orthographic view.");
                    Assert(view.FilledPolygons.All(p => p.Count >= 3 && p.All(IsFinite)),
                        $"{kind} produced an invalid orthographic polygon.");
                }
            }
        }

        private static void CodeReviewRegressionFixes()
        {
            // [H1] BoxVerticalRectangle vs BoxHorizontalRectangle presets on Cuboid and StackedCubes
            foreach (SolidGeometryKind boxKind in new[] { SolidGeometryKind.Cuboid, SolidGeometryKind.StackedCubes })
            {
                var hState = SolidGeometryState.CreateDefault(boxKind);
                hState.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("BoxHorizontalRectangle", boxKind));
                CrossSectionResult hSec = CrossSectionSolver.ComputeSection(hState, SolidMeshCatalog.CreateMesh(hState));

                var vState = SolidGeometryState.CreateDefault(boxKind);
                vState.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("BoxVerticalRectangle", boxKind));
                CrossSectionResult vSec = CrossSectionSolver.ComputeSection(vState, SolidMeshCatalog.CreateMesh(vState));

                Assert(hSec.IsValid && Math.Abs(hSec.PlaneNormal.Z) > 0.99,
                    $"{boxKind} BoxHorizontalRectangle expected horizontal normal, got Z={hSec.PlaneNormal.Z:F4}.");
                Assert(vSec.IsValid && Math.Abs(vSec.PlaneNormal.Z) < 1e-6,
                    $"{boxKind} BoxVerticalRectangle expected vertical normal, got Z={vSec.PlaneNormal.Z:F4}.");
                Assert(Math.Abs(Vec3.Dot(hSec.PlaneNormal, vSec.PlaneNormal)) < 1e-6,
                    $"{boxKind} BoxVerticalRectangle was not distinct from BoxHorizontalRectangle.");
            }

            // [H15] ClipPolygonByPlane must clamp t to [0, 1] and not extrapolate near-coplanar edges
            // With n ≈ (0, 5e-5, 1) and d = -1 + 1e-4, bottom-face edges span sa ≈ -0.5e-4 (in) to sb ≈ -1.5e-4 (out),
            // which previously yielded unclamped t = -0.5 and extrapolated vertices to Y = +2.0.
            SolidMesh cube = SolidMeshCatalog.CreateCubeMesh();
            Vec3 nearCoplanarNormal = new Vec3(0.0, 5e-5, 1.0).Normalized();
            double nearCoplanarOffset = -1.0 + 1e-4;
            CrossSectionResult nearSec = CrossSectionSolver.ComputePlaneSectionByEquation(
                cube, nearCoplanarNormal, nearCoplanarOffset, SolidGeometryKind.Cube);
            Assert(nearSec.IsValid, "Near-coplanar test plane should produce a valid section.");
            const double gap = 0.4;
            double shift = gap * 0.62;
            SplitCubeResult nearSplit = CrossSectionSolver.BuildSplitCubeMeshes(cube, nearSec, gap);
            Assert(nearSplit != null, "Near-coplanar split returned null.");
            foreach (SolidMesh half in new[] { nearSplit.PositiveHalf, nearSplit.NegativeHalf })
            {
                foreach (Vec3 v in half.Faces.SelectMany(f => f.Vertices))
                {
                    Assert(IsFinite(v) &&
                        Math.Abs(v.X) <= 1.0 + shift + 0.02 &&
                        Math.Abs(v.Y) <= 1.0 + shift + 0.02 &&
                        Math.Abs(v.Z) <= 1.0 + shift + 0.02,
                        $"Near-coplanar split extrapolated vertex ({v.X:F4}, {v.Y:F4}, {v.Z:F4}).");
                }
            }

            // [H18] NormalizeAngle360 never returns 360.0 (even for tiny negative angles like -1e-15)
            Assert(SolidGeometryState.NormalizeAngle360(-1e-15) == 0.0,
                "NormalizeAngle360(-1e-15) did not wrap to 0.0.");
            Assert(SolidGeometryState.NormalizeAngle360(360.0) == 0.0,
                "NormalizeAngle360(360.0) did not wrap to 0.0.");
            Assert(SolidGeometryState.NormalizeAngle360(double.NaN) == 0.0,
                "NormalizeAngle360(NaN) did not return 0.0.");
            var angleState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            angleState.SetRotation(-1e-15, 0.0);
            angleState.Validate();
            Assert(angleState.YawDegrees >= 0.0 && angleState.YawDegrees < 360.0,
                $"SetRotation(-1e-15, 0) produced out-of-range YawDegrees={angleState.YawDegrees}.");

            // [M9] Front-facing split-half section cap contour edges must be visible (not misclassified as hidden)
            var splitState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            splitState.SetRotation(35, 30);
            splitState.ShowHiddenEdges = true;
            splitState.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("BoxHorizontalRectangle"));
            splitState.SetSectionSplitGap(0.5);
            SolidMesh splitCubeMesh = SolidMeshCatalog.CreateMesh(splitState);
            CrossSectionResult splitSec = CrossSectionSolver.ComputeSection(splitState, splitCubeMesh);
            SplitCubeResult splitMeshes = CrossSectionSolver.BuildSplitCubeMeshes(splitCubeMesh, splitSec, splitState.SectionSplitGap);
            SolidMeshFace negCap = splitMeshes.NegativeHalf.Faces.First(f => f.IsSectionCap);
            Assert(negCap.FaceIndex >= 0, "Section cap face must have a non-negative topology FaceIndex.");
            SolidRenderScene splitScene = SolidSceneBuilder.Build(splitState, new Rect2D(0, 0, 480, 360));
            // For negative half, the section cap normal is +Z (front-facing at pitch=30), while Back face (Y=+1) is back-facing.
            // The contour edge between the front-facing cap and Back face must be rendered in VisibleEdges, not HiddenEdges.
            double negShift = splitState.SectionSplitGap * 0.62;
            Vec2 capBackStart = splitScene.Camera.ProjectToScreen(new Vec3(-1, 1, -negShift));
            Vec2 capBackEnd = splitScene.Camera.ProjectToScreen(new Vec3(1, 1, -negShift));
            bool capBackEdgeVisible = splitScene.VisibleEdges.Any(seg =>
                (Vec2.Distance(seg.Start, capBackStart) < 1.0 && Vec2.Distance(seg.End, capBackEnd) < 1.0) ||
                (Vec2.Distance(seg.Start, capBackEnd) < 1.0 && Vec2.Distance(seg.End, capBackStart) < 1.0));
            Assert(capBackEdgeVisible,
                "Front-facing split-half section cap contour edge adjacent to back face was misclassified as hidden.");
            SolidRenderPolygon capPoly = splitScene.FrontFaces.First(p => p.IsSection);
            Assert(capPoly.FaceIndex == -1, "Section cap render polygon must not expose a paintable FaceIndex.");

            // [M14] SetStackDimensions must ignore non-StackedCubes and canonicalize non-canonical SectionPlaneNormal
            var cuboidState = SolidGeometryState.CreateDefault(SolidGeometryKind.Cuboid);
            cuboidState.SetArbitrarySectionPlane(Vec3.UnitZ, 0.25);
            cuboidState.SetStackDimensions(4, 4, 4);
            Assert(cuboidState.TryGetSectionPlane(out Vec3 cubN, out double cubD) &&
                Math.Abs(cubN.Z - 1.0) < 1e-6 && Math.Abs(cubD - 0.25) < 1e-6,
                "SetStackDimensions modified section plane on non-StackedCubes solid.");

            var stackState = SolidGeometryState.CreateDefault(SolidGeometryKind.StackedCubes);
            stackState.SetArbitrarySectionPlane(Vec3.UnitZ, 0.5);
            // Inject non-canonical normal (0, 0, -2) with offset -1.0, which represents canonical n=(0,0,1), d=+0.5
            stackState.SectionPlaneNormal = new[] { 0.0, 0.0, -2.0 };
            stackState.SectionPlaneBaseOffset = -1.0;
            stackState.SetStackDimensions(4, 4, 4);
            Assert(stackState.SectionPlaneNormal != null &&
                Math.Abs(stackState.SectionPlaneNormal[2] - 1.0) < 1e-6,
                "SetStackDimensions did not write canonical SectionPlaneNormal.");
            Assert(stackState.TryGetSectionPlane(out Vec3 stN, out double stD) &&
                Math.Abs(stN.Z - 1.0) < 1e-6 && Math.Abs(stD - 1.0) < 1e-6,
                $"SetStackDimensions double-scaled or flipped offset: normal.Z={stN.Z:F4}, offset={stD:F4}.");
        }

        private static void CurvedPaintingAndPerspectiveCutLines()
        {
            foreach (SolidGeometryKind kind in new[] { SolidGeometryKind.Sphere, SolidGeometryKind.Cylinder, SolidGeometryKind.Cone })
            {
                SolidGeometryState state = SolidGeometryState.CreateDefault(kind);
                SolidMesh mesh = SolidMeshCatalog.CreateMesh(state);
                foreach (SolidMeshFace face in mesh.Faces) state.SetFaceColor(face.FaceIndex, "#EF4444");
                state.Validate();
                Assert(state.FaceColors.Count == (kind == SolidGeometryKind.Sphere ? 1 : kind == SolidGeometryKind.Cylinder ? 3 : 2),
                    "Tessellation created independent paint records for " + kind);
                Assert(mesh.Faces.All(face => state.GetFaceColorHex(face.FaceIndex) == "#EF4444"), "A curved face did not receive its paint color.");
                SolidGeometryState restored = SolidGeometryState.FromJson(state.ToJson());
                Assert(mesh.Faces.All(face => restored.GetFaceColorHex(face.FaceIndex) == "#EF4444"), "Curved colors were lost in JSON.");
            }
            var legacySphere = SolidGeometryState.CreateDefault(SolidGeometryKind.Sphere);
            legacySphere.FaceColors.Add(new SolidFaceColor(10, "#10B981"));
            legacySphere.FaceColors.Add(new SolidFaceColor(35, "#EF4444"));
            Assert(legacySphere.GetFaceColorHex(128) == "#EF4444", "Legacy curved colors were not resolved consistently.");
            legacySphere.SetFaceColor(128, "#2563EB");
            Assert(legacySphere.FaceColors.Count == 1 && legacySphere.GetFaceColorHex(199) == "#2563EB", "Painting failed to consolidate legacy curved colors.");
            AssertThrows<ArgumentOutOfRangeException>(() => legacySphere.SetFaceColor(-1, "#EF4444"), "Section caps became paintable.");

            foreach (SolidGeometryKind kind in Enum.GetValues(typeof(SolidGeometryKind)))
            foreach (bool orthographic in new[] { true, false })
            {
                SolidGeometryState state = SolidGeometryState.CreateDefault(kind);
                if (kind == SolidGeometryKind.StackedCubes) state.SetStackDimensions(5, 5, 5);
                state.OrthographicProjection = orthographic;
                var scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 480, 360));
                Vec2 start = new Vec2(scene.Camera.OffsetX - 160, scene.Camera.OffsetY - 40);
                Vec2 end = new Vec2(scene.Camera.OffsetX + 160, scene.Camera.OffsetY - 40);
                Assert(scene.Camera.TryBuildPlaneFromScreenCutLine(start, end, out Vec3 normal, out double offset), "Unable to construct a cut plane.");
                CrossSectionResult section = CrossSectionSolver.ComputePlaneSectionByEquation(SolidMeshCatalog.CreateMesh(state), normal, offset, kind);
                Assert(section.IsValid && section.WorldPolygon.All(point => Math.Abs(scene.Camera.ProjectToScreen(point).Y - start.Y) < 1e-7),
                    "Cut projection did not follow the gesture: " + kind + "/" + orthographic);
                if (kind == SolidGeometryKind.Cube)
                {
                    var anchors = CrossSectionSolver.BuildAnchorsFromPlane(normal, offset);
                    Assert(anchors != null && anchors.Count == 3 && anchors.All(anchor => Math.Abs(Vec3.Dot(normal,
                        SolidMeshCatalog.EvaluateCubeEdge(anchor.EdgeIndex, anchor.Parameter)) - offset) < 1e-4),
                        "Cube handles left the perspective cutting plane.");
                }
            }
        }

        private static bool IsFinite(Vec3 value) =>
            !double.IsNaN(value.X) && !double.IsInfinity(value.X) &&
            !double.IsNaN(value.Y) && !double.IsInfinity(value.Y) &&
            !double.IsNaN(value.Z) && !double.IsInfinity(value.Z);

        private static bool IsFinite(Vec2 value) =>
            !double.IsNaN(value.X) && !double.IsInfinity(value.X) &&
            !double.IsNaN(value.Y) && !double.IsInfinity(value.Y);

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Assertion failed: " + message);
        }

        private static void AssertThrows<TException>(Action action, string message) where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException("Assertion failed: " + message);
        }
    }
}
