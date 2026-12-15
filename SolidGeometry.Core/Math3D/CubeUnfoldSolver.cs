using System;
using System.Collections.Generic;
using System.Linq;
using SolidGeometry.Core.Models;

namespace SolidGeometry.Core.Math3D
{
    public static class CubeUnfoldSolver
    {
        // Cube face indices:
        // 0: Bottom (Z=-1, normal 0,0,-1)
        // 1: Front  (Y=-1, normal 0,-1,0)
        // 2: Right  (X=+1, normal 1,0,0)
        // 3: Back   (Y=+1, normal 0,1,0)
        // 4: Left   (X=-1, normal -1,0,0)
        // 5: Top    (Z=+1, normal 0,0,1)
        private static readonly Vec3[] FaceNormals =
        {
            new Vec3( 0,  0, -1), // 0: Bottom
            new Vec3( 0, -1,  0), // 1: Front
            new Vec3( 1,  0,  0), // 2: Right
            new Vec3( 0,  1,  0), // 3: Back
            new Vec3(-1,  0,  0), // 4: Left
            new Vec3( 0,  0,  1)  // 5: Top
        };

        public static string GetPatternDisplayName(CubeNetPattern pattern)
        {
            switch (pattern)
            {
                case CubeNetPattern.Cross141: return "1-4-1 十字型";
                case CubeNetPattern.Offset141: return "1-4-1 错位型";
                case CubeNetPattern.Shift141: return "1-4-1 移位型";
                case CubeNetPattern.Edge141: return "1-4-1 T 字型";
                case CubeNetPattern.Tail141: return "1-4-1 侧边型";
                case CubeNetPattern.Step141: return "1-4-1 阶翼型";
                case CubeNetPattern.Pattern231A: return "2-3-1 型 (一)";
                case CubeNetPattern.Pattern231B: return "2-3-1 型 (二)";
                case CubeNetPattern.Pattern231C: return "2-3-1 型 (三)";
                case CubeNetPattern.Stairs222: return "2-2-2 阶梯型";
                case CubeNetPattern.Pattern33: return "3-3 型";
                default: return "1-4-1 十字型";
            }
        }

        /// <summary>
        /// Returns parent face index for each face 0..5 (-1 means root face 0: Bottom).
        /// Every spanning tree of the cube's 6 faces corresponds to a valid non-overlapping net among all 11 standard cube nets.
        /// </summary>
        private static int[] GetParentMap(CubeNetPattern pattern)
        {
            // Indices: [0:Bottom, 1:Front, 2:Right, 3:Back, 4:Left, 5:Top]
            // Valid adjacencies: 0 adj {1,2,3,4}; 5 adj {1,2,3,4}; 1 adj {0,2,4,5}; 2 adj {0,1,3,5}; 3 adj {0,2,4,5}; 4 adj {0,1,3,5}
            switch (pattern)
            {
                case CubeNetPattern.Cross141:
                    // Strip along Y: 1(0,-1) - 0(0,0) - 3(0,1) - 5(0,2); wings 4(-1,0), 2(1,0)
                    return new[] { -1, 0, 0, 0, 0, 3 };
                case CubeNetPattern.Offset141:
                    // Strip along Y: 1 - 0 - 3 - 5; wing 4 on 0(-1,0), wing 2 on 3(1,1)
                    return new[] { -1, 0, 3, 0, 0, 3 };
                case CubeNetPattern.Shift141:
                    // Strip along Y: 1 - 0 - 3 - 5; wing 4 on 1(-1,-1), wing 2 on 3(1,1)
                    return new[] { -1, 0, 3, 0, 1, 3 };
                case CubeNetPattern.Edge141:
                    // Strip along Y: 1 - 0 - 3 - 5; wing 4 on 1(-1,-1), wing 2 on 1(1,-1) -> T-shape
                    return new[] { -1, 0, 1, 0, 1, 3 };
                case CubeNetPattern.Tail141:
                    // Strip along Y: 1 - 0 - 3 - 5; wing 4 on 1(-1,-1), wing 2 on 0(1,0)
                    return new[] { -1, 0, 0, 0, 1, 3 };
                case CubeNetPattern.Step141:
                    // Strip along Y: 1 - 0 - 3 - 5; wing 4 on 1(-1,-1), wing 2 on 5(1,2)
                    return new[] { -1, 0, 5, 0, 1, 3 };
                case CubeNetPattern.Pattern231A:
                    // Row 1 (2): 4(-1,0), 1(-1,-1)? Let's verify exact chains:
                    // 0(0,0), 3(0,1), 5(0,2) [3 vertical]; 2 on 0 -> (1,0) [1 right]; 4 on 3 -> (-1,1), 1 on 4 -> (-1,0)? NO, 1 on 4 is at (-2,1) wait:
                    // Let's trace carefully!
                    // On 0(Bottom), Front(1) is -Y, Back(3) is +Y, Right(2) is +X, Left(4) is -X.
                    // If 4 is child of 0 -> 4 is at (-1,0). Child of 4: 1(Front) is at (-1,-1)! And 5(Top) on 4 is at (-2,0)!
                    // Wait: 3(0,1), 0(0,0), 4(-1,0), 1(-1,-1) -> Let's verify exact 2-3-1 nets:
                    // 2-3-1 A: middle row (3): 4(-1,0), 0(0,0), 2(1,0); top row (2): 3(0,1), 5(1,1) via 5->2? No, 5 on 2 is (2,0). 5 on 3 is (0,2).
                    // Better: trace 2D coordinates of each face when folded to Z=-1!
                    //   From 0(0,0): 1->(0,-1), 2->(1,0), 3->(0,1), 4->(-1,0).
                    //   From 3(0,1): 5->(0,2), 2->(1,1), 4->(-1,1).
                    //   From 1(0,-1): 5->(0,-2), 2->(1,-1), 4->(-1,-1).
                    //   From 2(1,0): 5->(2,0), 1->(1,-1), 3->(1,1).
                    //   From 4(-1,0): 5->(-2,0), 1->(-1,-1), 3->(-1,1).
                    //   From 2 on 3 -> 2 is at (1,1), then 5 on 2 is at (2,1)!
                    //   From 4 on 1 -> 4 is at (-1,-1), then 5 on 4 is at (-2,-1)!
                    // Now look how clean 2-3-1, 2-2-2, and 3-3 are:
                    // Pattern231A: 0(0,0), 3(0,1), 1(0,-1) [col x=0, len 3]; 4 on 0 -> (-1,0) [col x=-1, len 1]; 2 on 3 -> (1,1), 5 on 2 -> (2,1)? Wait: 5 on 2(at 1,1) goes to (1,2)!
                    //   Let's check normal of 2 when attached to 3: 2 folds across edge C-C1, so top(5) attached to 2 goes to (1,2)!!
                    //   So col x=-1 has {4(-1,0)} [1]; col x=0 has {1(0,-1), 0(0,0), 3(0,1)} [3]; col x=1 has {2(1,1), 5(1,2)} [2] => 1-3-2 = 2-3-1 A!
                    return new[] { -1, 0, 3, 0, 0, 2 };
                case CubeNetPattern.Pattern231B:
                    // col x=-1: {4 on 1 -> (-1,-1)} [1]; col x=0: {1(0,-1), 0(0,0), 3(0,1)} [3]; col x=1: {2 on 3 -> (1,1), 5 on 2 -> (1,2)} [2] => 2-3-1 B!
                    return new[] { -1, 0, 3, 0, 1, 2 };
                case CubeNetPattern.Pattern231C:
                    // col x=-1: {4 on 3 -> (-1,1)} [1]; col x=0: {1(0,-1), 0(0,0), 3(0,1)} [3]; col x=1: {2 on 3 -> (1,1), 5 on 2 -> (1,2)} [2] => 2-3-1 C!
                    return new[] { -1, 0, 3, 0, 3, 2 };
                case CubeNetPattern.Stairs222:
                    // Stairs 2-2-2:
                    // col x=-1: {4 on 1 -> (-1,-1), ?} -> Let's do:
                    // 0(0,0), 3(0,1) [col x=0, len 2]
                    // 2 on 3 -> (1,1), 5 on 2 -> (1,2) [col x=1, len 2]
                    // 4 on 0 -> (-1,0), 1 on 4 -> (-1,-1) [col x=-1, len 2]
                    // Exact 2-2-2 staircase! (-1,-1),(-1,0),(0,0),(0,1),(1,1),(1,2)!
                    return new[] { -1, 4, 3, 0, 0, 2 };
                case CubeNetPattern.Pattern33:
                    // Two columns of 3 (3-3):
                    // col x=0: 1(0,-1), 0(0,0), 3(0,1) [len 3]
                    // col x=1: 2 on 3 -> (1,1), 5 on 2 -> (1,2), 4 on 5 -> (1,3)!
                    // Wait: on cube, 4(Left) is adjacent to 5(Top)! When 5 is at (1,2) via 3->2->5, 4 attached to 5 unfolds to (1,3)!
                    // So col x=0 has 3: (0,-1),(0,0),(0,1); col x=1 has 3: (1,1),(1,2),(1,3) -> exact 3-3 net!
                    return new[] { -1, 0, 3, 0, 5, 2 };
                default:
                    return new[] { -1, 0, 0, 0, 0, 3 };
            }
        }

        public static SolidMesh BuildUnfoldedMesh(CubeNetPattern pattern, double progress)
        {
            double p = SolidGeometryState.Clamp(progress, 0.0, 1.0);
            double theta = p * Math.PI * 0.5;
            int[] parentMap = GetParentMap(pattern);

            var mesh = new SolidMesh();
            for (int f = 0; f < 6; f++)
            {
                int[] vIdx = SolidMeshCatalog.CubeFaceVertexIndices[f];
                List<Vec3> verts = vIdx.Select(i => SolidMeshCatalog.CubeVertices[i]).ToList();

                // Walk from face f up to root(0), applying each hinge rotation in child-to-root order
                int current = f;
                int guard = 0;
                while (parentMap[current] != -1 && guard++ < 8)
                {
                    int parent = parentMap[current];
                    (Vec3 hingeOrigin, Vec3 hingeAxis) = GetHinge(parent, current);
                    for (int i = 0; i < verts.Count; i++)
                    {
                        verts[i] = verts[i].RotateAroundAxis(hingeOrigin, hingeAxis, theta);
                    }
                    current = parent;
                }

                mesh.Faces.Add(new SolidMeshFace(f, verts));
            }

            SolidMeshCatalog.BuildEdgesFromFaces(mesh);
            return mesh;
        }

        /// <summary>
        /// Computes the exact shared hinge origin and outward-unfolding rotation axis between two adjacent cube faces.
        /// Rotating the child face around axis = Normalize(n_child x n_parent) by +90 degrees aligns n_child to n_parent cleanly outside.
        /// </summary>
        private static (Vec3 Origin, Vec3 Axis) GetHinge(int parentFace, int childFace)
        {
            int[] pVerts = SolidMeshCatalog.CubeFaceVertexIndices[parentFace];
            int[] cVerts = SolidMeshCatalog.CubeFaceVertexIndices[childFace];
            var shared = pVerts.Where(v => cVerts.Contains(v)).ToList();
            if (shared.Count < 2)
                throw new InvalidOperationException($"立方体面 {parentFace} 与面 {childFace} 不相邻，无法构成铰链。");

            Vec3 origin = SolidMeshCatalog.CubeVertices[shared[0]];
            Vec3 axis = Vec3.Cross(FaceNormals[childFace], FaceNormals[parentFace]).Normalized();
            return (origin, axis);
        }
    }
}
