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
            var state = SolidGeometryState.CreateDefault(SolidGeometryKind.Cube);
            state.SetArbitrarySection(CrossSectionSolver.CreatePresetAnchors("EquilateralTriangle"));
            SolidRenderScene scene = SolidSceneBuilder.Build(state, new Rect2D(0, 0, 420, 320), includeInteractiveHandles: true);
            Assert(scene.AnchorHandles.Count == 3 && scene.NormalHandle != null,
                "Interactive arbitrary section did not generate 3 anchor handles and normal handle.");

            // Drag anchor 0 (edge 4: A1-B1) past vertex B1 (5) along edge B1-C1 (5)
            Vec2 targetOnAdjacent = scene.Camera.ProjectToScreen(SolidMeshCatalog.EvaluateCubeEdge(5, 0.45));
            SolidEdgeAnchor moved = CrossSectionSolver.SolveDraggedAnchor(
                state.SectionAnchors, 0, targetOnAdjacent, scene.Camera.ProjectToScreen, enableSnapping: false);
            Assert(moved.EdgeIndex == 5 && moved.Parameter > 0.1 && moved.Parameter < 0.9,
                $"Expected anchor to cross onto edge 5, got edge {moved.EdgeIndex} t={moved.Parameter:F2}.");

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

            // Verify trivial 2D shapes are NOT falsely recognized as 3D
            var plainLine = new List<SketchStroke2D> { LineStroke(new Vec2(50, 50), new Vec2(250, 50)) };
            Assert(!SolidSketchRecognizer.Recognize(plainLine).IsRecognized, "Plain line was falsely recognized as 3D.");
            var plainCircle = new List<SketchStroke2D> { EllipseStroke(200, 200, 80, 80, 48) };
            Assert(!SolidSketchRecognizer.Recognize(plainCircle).IsRecognized, "Plain circle without equator was falsely recognized as 3D.");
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
