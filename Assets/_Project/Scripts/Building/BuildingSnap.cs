using System.Collections.Generic;
using UnityEngine;

namespace Sweep.Building
{
    /// <summary>A pose a new piece can take, and the point the player has to aim near to pick it.</summary>
    public struct BuildCandidate
    {
        public Vector3 Position;
        public float Yaw;
        public Vector3 Anchor;
        public int Socket;
    }

    /// <summary>
    /// The attachment rules. Both the client (preview) and the server (placement) enumerate the same sockets
    /// for a parent piece, so the client only sends "parent, socket, variant" and the server rebuilds the pose.
    /// All pieces turn around Y only; cells share edges, walls stand on edges, roofs and floors rest on wall tops.
    /// </summary>
    public static class BuildingSnap
    {
        private static readonly Vector2[] Square =
        {
            new Vector2(-1.5f, -1.5f), new Vector2(1.5f, -1.5f), new Vector2(1.5f, 1.5f), new Vector2(-1.5f, 1.5f)
        };

        private static readonly Vector2[] Triangle =
        {
            new Vector2(0f, 1.7320508f), new Vector2(-1.5f, -0.8660254f), new Vector2(1.5f, -0.8660254f)
        };

        /// <summary>Corners of a cell at local y = 0, counter-clockwise seen from above (x, z).</summary>
        public static Vector2[] Polygon(BuildShape shape) => shape == BuildShape.Triangle ? Triangle : Square;

        public static Quaternion Rotation(float yaw) => Quaternion.Euler(0f, yaw, 0f);

        public static void Edge(BuildShape shape, int index, out Vector2 mid, out Vector2 normal)
        {
            Vector2[] polygon = Polygon(shape);
            Vector2 a = polygon[index];
            Vector2 b = polygon[(index + 1) % polygon.Length];
            mid = (a + b) * 0.5f;
            Vector2 d = b - a;
            normal = new Vector2(d.y, -d.x).normalized;
        }

        private static Vector3 World(Vector3 position, float yaw, Vector2 local, float y = 0f)
        {
            return position + Rotation(yaw) * new Vector3(local.x, y, local.y);
        }

        private static float YawOf(Vector3 direction)
        {
            return Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
        }

        /// <summary>Yaw that turns the child's local edge normal (x, z) into the world direction.</summary>
        private static float AlignYaw(Vector2 localNormal, Vector3 worldDirection)
        {
            return YawOf(worldDirection) - Mathf.Atan2(localNormal.x, localNormal.y) * Mathf.Rad2Deg;
        }

        public static int VariantCount(BuildingPieceDefinition child)
        {
            switch (child.Kind)
            {
                case BuildKind.Stairs: return 4;
                case BuildKind.Wall:
                case BuildKind.Door: return 2;
                default: return 1;
            }
        }

        /// <summary>Every pose the child can take on this parent, for one variant (rotation / side).</summary>
        public static void Enumerate(BuildingPieceDefinition parent, Vector3 parentPosition, float parentYaw, BuildingPieceDefinition child, int variant, List<BuildCandidate> results)
        {
            results.Clear();
            if (parent == null || child == null)
            {
                return;
            }

            bool flip = (variant & 1) == 1;
            Vector2[] polygon = Polygon(parent.Shape);
            int edges = polygon.Length;
            bool parentIsGroundCell = parent.Kind == BuildKind.Foundation || parent.Kind == BuildKind.Floor;

            switch (child.Kind)
            {
                case BuildKind.Foundation:
                case BuildKind.Floor:
                case BuildKind.Ramp:
                {
                    bool sameLevel = (child.Kind == BuildKind.Foundation && parent.Kind == BuildKind.Foundation)
                        || (child.Kind == BuildKind.Floor && parent.Kind == BuildKind.Floor)
                        || (child.Kind == BuildKind.Ramp && parentIsGroundCell);
                    if (sameLevel)
                    {
                        for (int e = 0; e < edges; e++)
                        {
                            Edge(parent.Shape, e, out Vector2 mid, out Vector2 normal);
                            Vector3 worldMid = World(parentPosition, parentYaw, mid);
                            Vector3 worldNormal = Rotation(parentYaw) * new Vector3(normal.x, 0f, normal.y);
                            AddCellOnEdge(child, worldMid, worldNormal, e, results);
                        }
                    }
                    else if (child.Kind == BuildKind.Floor && parent.Kind == BuildKind.Wall && parent.Height >= 2.9f)
                    {
                        AddCellsOnWallTop(parent, parentPosition, parentYaw, child, results);
                    }

                    break;
                }

                case BuildKind.Roof:
                    if (parent.Kind == BuildKind.Wall && parent.Height >= 2.9f)
                    {
                        AddCellsOnWallTop(parent, parentPosition, parentYaw, child, results);
                    }

                    break;

                case BuildKind.Wall:
                    if (parentIsGroundCell)
                    {
                        for (int e = 0; e < edges; e++)
                        {
                            Edge(parent.Shape, e, out Vector2 mid, out Vector2 normal);
                            Vector3 worldMid = World(parentPosition, parentYaw, mid);
                            Vector3 worldNormal = Rotation(parentYaw) * new Vector3(normal.x, 0f, normal.y);
                            float yaw = YawOf(flip ? -worldNormal : worldNormal);
                            results.Add(new BuildCandidate { Position = worldMid, Yaw = yaw, Anchor = worldMid + Vector3.up * 1.2f - worldNormal * 0.3f, Socket = e });
                        }
                    }
                    else if (parent.Kind == BuildKind.Wall && parent.Height >= 2.9f)
                    {
                        Vector3 top = parentPosition + Vector3.up * parent.Height;
                        results.Add(new BuildCandidate { Position = top, Yaw = parentYaw + (flip ? 180f : 0f), Anchor = top + Vector3.up * Mathf.Min(1.2f, child.Height * 0.5f), Socket = 0 });
                    }

                    break;

                case BuildKind.Door:
                    if (parent.Kind == BuildKind.Wall && parent.Opening != BuildOpening.None && parent.Opening == child.Opening)
                    {
                        results.Add(new BuildCandidate { Position = parentPosition, Yaw = parentYaw + (flip ? 180f : 0f), Anchor = parentPosition + Vector3.up * 1.1f, Socket = 0 });
                    }

                    break;

                case BuildKind.Stairs:
                    if (parentIsGroundCell && parent.Shape == BuildShape.Square)
                    {
                        results.Add(new BuildCandidate { Position = parentPosition, Yaw = parentYaw + 90f * (variant & 3), Anchor = parentPosition + Vector3.up * 0.6f, Socket = 0 });
                    }

                    break;

                case BuildKind.Pillar:
                    if (parentIsGroundCell)
                    {
                        for (int c = 0; c < edges; c++)
                        {
                            Vector3 corner = World(parentPosition, parentYaw, polygon[c]);
                            results.Add(new BuildCandidate { Position = corner, Yaw = parentYaw, Anchor = corner + Vector3.up * 1.2f, Socket = c });
                        }
                    }

                    break;

                case BuildKind.FoundationSteps:
                    if (parent.Kind == BuildKind.Foundation)
                    {
                        for (int e = 0; e < edges; e++)
                        {
                            Edge(parent.Shape, e, out Vector2 mid, out Vector2 normal);
                            Vector3 worldMid = World(parentPosition, parentYaw, mid);
                            Vector3 worldNormal = Rotation(parentYaw) * new Vector3(normal.x, 0f, normal.y);
                            results.Add(new BuildCandidate { Position = worldMid, Yaw = YawOf(worldNormal), Anchor = worldMid + worldNormal * 0.6f - Vector3.up * 0.4f, Socket = e });
                        }
                    }

                    break;
            }
        }

        // Child edge 0 lies on the parent's edge, the child on the far side of it.
        private static void AddCellOnEdge(BuildingPieceDefinition child, Vector3 worldMid, Vector3 worldNormal, int socket, List<BuildCandidate> results)
        {
            Edge(child.Shape, 0, out Vector2 childMid, out Vector2 childNormal);
            float yaw = AlignYaw(childNormal, -worldNormal);
            Vector3 position = worldMid - Rotation(yaw) * new Vector3(childMid.x, 0f, childMid.y);
            position.y = worldMid.y;
            results.Add(new BuildCandidate { Position = position, Yaw = yaw, Anchor = worldMid + worldNormal * 0.9f, Socket = socket });
        }

        // Floors and roofs on top of a wall, on either side of it.
        private static void AddCellsOnWallTop(BuildingPieceDefinition wall, Vector3 wallPosition, float wallYaw, BuildingPieceDefinition child, List<BuildCandidate> results)
        {
            Vector3 top = wallPosition + Vector3.up * wall.Height;
            Vector3 forward = Rotation(wallYaw) * Vector3.forward;
            for (int side = 0; side < 2; side++)
            {
                Vector3 outward = side == 0 ? forward : -forward;
                // The cell lies on the side opposite to "outward" of its own edge 0.
                AddCellOnEdge(child, top, outward, side, results);
                BuildCandidate added = results[results.Count - 1];
                added.Anchor = top + outward * 0.9f + Vector3.down * 0.2f;
                results[results.Count - 1] = added;
            }
        }

        /// <summary>Free placement of a foundation on the ground in front of the player.</summary>
        public static BuildCandidate FreeFoundation(Vector3 aim, float playerYaw)
        {
            return new BuildCandidate { Position = aim, Yaw = Mathf.Round(playerYaw / 5f) * 5f, Anchor = aim, Socket = -1 };
        }

        /// <summary>World corners of a cell piece's footprint.</summary>
        public static void WorldPolygon(BuildShape shape, Vector3 position, float yaw, float shrink, List<Vector2> output)
        {
            output.Clear();
            Quaternion rotation = Rotation(yaw);
            foreach (Vector2 corner in Polygon(shape))
            {
                Vector3 world = position + rotation * new Vector3(corner.x * shrink, 0f, corner.y * shrink);
                output.Add(new Vector2(world.x, world.z));
            }
        }

        /// <summary>Separating-axis test for two convex polygons (x, z).</summary>
        public static bool Overlap(List<Vector2> a, List<Vector2> b)
        {
            return !Separated(a, b) && !Separated(b, a);
        }

        private static bool Separated(List<Vector2> a, List<Vector2> b)
        {
            for (int i = 0; i < a.Count; i++)
            {
                Vector2 edge = a[(i + 1) % a.Count] - a[i];
                Vector2 axis = new Vector2(-edge.y, edge.x);
                float minA = float.MaxValue, maxA = float.MinValue, minB = float.MaxValue, maxB = float.MinValue;
                foreach (Vector2 p in a)
                {
                    float d = Vector2.Dot(p, axis);
                    minA = Mathf.Min(minA, d);
                    maxA = Mathf.Max(maxA, d);
                }

                foreach (Vector2 p in b)
                {
                    float d = Vector2.Dot(p, axis);
                    minB = Mathf.Min(minB, d);
                    maxB = Mathf.Max(maxB, d);
                }

                if (maxA <= minB || maxB <= minA)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
