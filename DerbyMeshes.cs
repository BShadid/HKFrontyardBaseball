using System.Collections.Generic;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// Builds the derby's meshes in code: flat panels, boxes, the ball and the
    /// bat (turned like on a lathe, so no model file ships with the mod).
    ///
    /// Every triangle is wound so that Cross(b - a, c - a) points out of the
    /// surface. ShadedMesh relies on that to light vertices and to drop
    /// triangles facing away from the camera.
    /// </summary>
    internal static class DerbyMeshes
    {
        /// <summary>A flat panel facing the camera (-z), centered on its origin.</summary>
        public static Mesh Panel(float width, float height) => Panel(width, height, Vector2.one);

        /// <summary>A panel with its texture repeated <paramref name="repeats"/>
        /// times across and up (for a texture set to repeat).</summary>
        public static Mesh Panel(float width, float height, Vector2 repeats)
        {
            var b = new Builder();
            b.Face(Vector3.zero, Vector3.right * (width / 2f), Vector3.up * (height / 2f), repeats);
            return b.Build("Panel");
        }

        /// <summary>A flat panel lying on the ground, facing up, with the
        /// texture's top toward the outfield (+z).</summary>
        public static Mesh Ground(float width, float depth)
        {
            var b = new Builder();
            b.Face(Vector3.zero, Vector3.right * (width / 2f), Vector3.forward * (depth / 2f));
            return b.Build("Ground");
        }

        /// <summary>
        /// A menu block: a slab whose front and back are rounded rectangles
        /// matching the rounded corners painted in the menu textures, with the
        /// sides following the curve. The front and back show the texture;
        /// the sides take the colour just inside its border (the navy edge),
        /// so they read as the block's solid edge.
        ///
        /// (The original used a plain box with the whole texture on every
        /// face. The texture's see-through corners then showed into the box,
        /// and the top face carried a squashed copy of the picture.)
        /// </summary>
        /// <param name="cornerPixels">Corner radius in the texture, pixels.</param>
        /// <param name="texturePixels">The texture's size, pixels.</param>
        public static Mesh RoundedBlock(Vector3 size, float cornerPixels, Vector2 texturePixels, int cornerSteps = 6)
        {
            float hw = size.x / 2f, hh = size.y / 2f, hd = size.z / 2f;
            float rx = cornerPixels / texturePixels.x * size.x;
            float ry = cornerPixels / texturePixels.y * size.y;

            // The outline, anticlockwise from the bottom of the right side, with
            // each point's outward direction.
            var outline = new List<Vector2>();
            var outward = new List<Vector2>();
            Vector2[] corners =
            {
                new Vector2(hw - rx, -hh + ry), new Vector2(hw - rx, hh - ry),
                new Vector2(-hw + rx, hh - ry), new Vector2(-hw + rx, -hh + ry)
            };
            for (int c = 0; c < 4; c++)
            {
                float start = -90f + 90f * c;
                for (int k = 0; k <= cornerSteps; k++)
                {
                    float a = (start + 90f * k / cornerSteps) * Mathf.Deg2Rad;
                    var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                    outline.Add(corners[c] + new Vector2(dir.x * rx, dir.y * ry));
                    outward.Add(dir);
                }
            }
            int n = outline.Count;

            Vector2 FaceUv(Vector2 p) => new Vector2((p.x + hw) / size.x, (p.y + hh) / size.y);

            // The sides sample a few pixels in from the edge: solid border colour,
            // clear of the soft (part see-through) outermost pixels.
            float insetU = 4f / texturePixels.x, insetV = 4f / texturePixels.y;
            Vector2 SideUv(Vector2 p)
            {
                Vector2 uv = FaceUv(p);
                return new Vector2(Mathf.Clamp(uv.x, insetU, 1f - insetU), Mathf.Clamp(uv.y, insetV, 1f - insetV));
            }

            var b = new Builder();

            // Front (toward the camera, -z) and back: fans from the middle.
            foreach (float z in new[] { -hd, hd })
            {
                var normal = new Vector3(0f, 0f, Mathf.Sign(z));
                int center = b.Vertex(new Vector3(0f, 0f, z), normal, new Vector2(0.5f, 0.5f));
                int first = -1;
                for (int i = 0; i < n; i++)
                {
                    Vector2 p = outline[i];
                    int v = b.Vertex(new Vector3(p.x, p.y, z), normal, FaceUv(p));
                    if (i == 0) first = v;
                }
                for (int i = 0; i < n; i++)
                {
                    int a = first + i, c = first + (i + 1) % n;
                    b.TriFacing(center, a, c, normal);
                }
            }

            // The sides: a strip around the outline, front edge to back edge.
            int sideStart = -1;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = outline[i];
                var normal = new Vector3(outward[i].x, outward[i].y, 0f);
                int f = b.Vertex(new Vector3(p.x, p.y, -hd), normal, SideUv(p));
                b.Vertex(new Vector3(p.x, p.y, hd), normal, SideUv(p));
                if (i == 0) sideStart = f;
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                int f0 = sideStart + 2 * i, b0 = f0 + 1, f1 = sideStart + 2 * j, b1 = f1 + 1;
                Vector2 mid = (outward[i] + outward[j]).normalized;
                b.QuadFacing(f0, b0, b1, f1, new Vector3(mid.x, mid.y, 0f), isDirection: true);
            }
            return b.Build("Menu block");
        }

        public static Mesh Ball(float radius, int around = 20, int rings = 14)
        {
            var b = new Builder();
            for (int i = 0; i <= rings; i++)
            {
                float lat = Mathf.PI * i / rings - Mathf.PI / 2f;
                for (int j = 0; j <= around; j++)
                {
                    float lon = 2f * Mathf.PI * j / around;
                    var n = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon), Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon));
                    b.Vertex(n * radius, n, new Vector2((float)j / around, (float)i / rings));
                }
            }
            int row = around + 1;
            for (int i = 0; i < rings; i++)
                for (int j = 0; j < around; j++)
                {
                    int a = i * row + j, c = (i + 1) * row + j;
                    b.QuadFacing(a, c, c + 1, a + 1, Vector3.zero);
                }
            return b.Build("Ball");
        }

        // The bat's outline, knob to end cap: (distance along the bat, radius),
        // both as fractions of its length. A generic wooden bat, a little
        // chunky to match the original game's.
        internal static readonly Vector2[] BatProfile =
        {
            new Vector2(0.000f, 0.000f),
            new Vector2(0.000f, 0.031f),
            new Vector2(0.008f, 0.036f),
            new Vector2(0.020f, 0.034f),
            new Vector2(0.035f, 0.018f),
            new Vector2(0.060f, 0.016f),
            new Vector2(0.250f, 0.017f),
            new Vector2(0.400f, 0.022f),
            new Vector2(0.550f, 0.034f),
            new Vector2(0.680f, 0.045f),
            new Vector2(0.780f, 0.050f),
            new Vector2(0.900f, 0.051f),
            new Vector2(0.970f, 0.051f),
            new Vector2(0.990f, 0.046f),
            new Vector2(1.000f, 0.031f),
            new Vector2(1.000f, 0.000f),
        };

        /// <summary>The bat, along +y from the knob (at the origin) to the end cap.</summary>
        public static Mesh Bat(float length, int around = 24)
        {
            var b = new Builder();
            int n = BatProfile.Length;

            // Each outline point's outward direction in (radial, along) terms:
            // the average of the segments either side, each segment's being its
            // direction turned a quarter outward.
            var outward = new Vector2[n];
            for (int k = 0; k < n; k++)
            {
                Vector2 sum = Vector2.zero;
                if (k > 0) sum += SegmentOutward(BatProfile[k - 1], BatProfile[k]);
                if (k < n - 1) sum += SegmentOutward(BatProfile[k], BatProfile[k + 1]);
                outward[k] = sum.sqrMagnitude > 0f ? sum.normalized : Vector2.right;
            }

            for (int k = 0; k < n; k++)
            {
                float along = BatProfile[k].x * length;
                float radius = BatProfile[k].y * length;
                for (int j = 0; j <= around; j++)
                {
                    float a = 2f * Mathf.PI * j / around;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 normal = radial * outward[k].x + Vector3.up * outward[k].y;
                    b.Vertex(radial * radius + Vector3.up * along, normal, new Vector2((float)j / around, BatProfile[k].x));
                }
            }

            int row = around + 1;
            for (int k = 0; k < n - 1; k++)
            {
                Vector2 seg = SegmentOutward(BatProfile[k], BatProfile[k + 1]);
                for (int j = 0; j < around; j++)
                {
                    float a = 2f * Mathf.PI * (j + 0.5f) / around;
                    var radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    Vector3 hint = radial * seg.x + Vector3.up * seg.y;
                    int p = k * row + j, q = (k + 1) * row + j;
                    b.QuadFacing(p, q, q + 1, p + 1, hint, isDirection: true);
                }
            }
            return b.Build("Bat");
        }

        static Vector2 SegmentOutward(Vector2 from, Vector2 to)
        {
            // Outline runs knob to cap; (radial, along). Turning (dAlong, dRadius)
            // a quarter gives (dAlong, -dRadius): away from the axis on the sides,
            // off the ends at the knob and cap.
            var d = new Vector2(to.x - from.x, to.y - from.y);
            var n = new Vector2(d.x, -d.y);
            return n.sqrMagnitude > 0f ? n.normalized : Vector2.zero;
        }

        /// <summary>Collects vertices and outward-wound triangles.</summary>
        sealed class Builder
        {
            readonly List<Vector3> _v = new List<Vector3>();
            readonly List<Vector3> _n = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<int> _t = new List<int>();

            public int Vertex(Vector3 p, Vector3 n, Vector2 uv)
            {
                _v.Add(p); _n.Add(n.normalized); _uv.Add(uv);
                return _v.Count - 1;
            }

            /// <summary>A flat four-cornered face: center, half-width direction
            /// (texture right) and half-height direction (texture up). Faces
            /// out along Cross(up, right).</summary>
            public void Face(Vector3 center, Vector3 right, Vector3 up) => Face(center, right, up, Vector2.one);

            public void Face(Vector3 center, Vector3 right, Vector3 up, Vector2 uvMax)
            {
                Vector3 n = Vector3.Cross(up, right).normalized;
                int a = Vertex(center - right - up, n, new Vector2(0f, 0f));
                int b = Vertex(center - right + up, n, new Vector2(0f, uvMax.y));
                int c = Vertex(center + right + up, n, new Vector2(uvMax.x, uvMax.y));
                int d = Vertex(center + right - up, n, new Vector2(uvMax.x, 0f));
                _t.AddRange(new[] { a, b, c, a, c, d });
            }

            /// <summary>Two triangles over four existing vertices, flipped if
            /// needed so they face away from <paramref name="hint"/> (a point
            /// inside the shape) or along it (an outward direction).</summary>
            public void QuadFacing(int a, int b, int c, int d, Vector3 hint, bool isDirection = false)
            {
                Tri(a, b, c, hint, isDirection);
                Tri(a, c, d, hint, isDirection);
            }

            /// <summary>One triangle, flipped if needed to face along <paramref name="outward"/>.</summary>
            public void TriFacing(int a, int b, int c, Vector3 outward) => Tri(a, b, c, outward, true);

            void Tri(int a, int b, int c, Vector3 hint, bool isDirection)
            {
                Vector3 pa = _v[a], pb = _v[b], pc = _v[c];
                Vector3 n = Vector3.Cross(pb - pa, pc - pa);
                if (n.sqrMagnitude < 1e-12f) return; // collapsed at a pole or axis
                Vector3 outward = isDirection ? hint : (pa + pb + pc) / 3f - hint;
                if (Vector3.Dot(n, outward) < 0f) _t.AddRange(new[] { a, c, b });
                else _t.AddRange(new[] { a, b, c });
            }

            public Mesh Build(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(_v);
                m.SetNormals(_n);
                m.SetUVs(0, _uv);
                m.SetTriangles(_t, 0);
                m.RecalculateBounds();
                return m;
            }
        }
    }

    /// <summary>
    /// Draws a mesh without relying on any of the game's shaders being able to
    /// light or depth-test 3D objects. Hollow Knight is a 2D game, so the one
    /// shader the mod can count on is the sprite shader, which does neither.
    /// So this component does both itself, like it's 1996:
    ///
    /// - Lighting: each vertex is lit on the CPU by the original game's lights
    ///   (an ambient 0.4 plus a warm point light behind and above the
    ///   camera), and the result goes in the vertex colours.
    /// - Hidden surfaces: triangles facing away from the camera are dropped
    ///   every frame. Most shapes here are convex, so what's left never
    ///   overlaps itself; the bat isn't quite (its knob flares out), so its
    ///   remaining faces are also drawn far to near. Between objects, the
    ///   scene sets the order (see DerbyScene's queues).
    /// </summary>
    internal sealed class ShadedMesh : MonoBehaviour
    {
        public Camera Viewer;
        public Vector3 LightPosition;
        public Color Albedo = Color.white;
        public float Opacity = 1f;
        public bool Lit = true;
        public bool CullBackFaces = true;
        public bool Moves;             // relight every frame (it moves or turns)
        public bool SortFaces;         // draw its faces far to near (not quite convex)

        static readonly Color AmbientLight = new Color(0.4f, 0.4f, 0.4f);
        static readonly Color PointLight = new Color(1f, 1f, 2f / 3f) * 2f;

        Mesh _mesh;
        Vector3[] _verts, _normals;
        int[] _allTris;
        Color[] _colors;
        readonly List<int> _visible = new List<int>();
        float[] _faceDistance;
        int[] _faceOrder;
        bool _lit;

        /// <summary>Takes over a freshly built mesh (it's changed in place and
        /// destroyed with this component).</summary>
        public void Init(Mesh mesh)
        {
            _mesh = mesh;
            _mesh.MarkDynamic();
            _verts = _mesh.vertices;
            _normals = _mesh.normals;
            _allTris = _mesh.triangles;
            _colors = new Color[_verts.Length];
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        void LateUpdate()
        {
            if (_mesh == null || Viewer == null) return;
            if (!_lit || Moves) Relight();
            if (CullBackFaces) DropHiddenFaces();
        }

        public void Relight()
        {
            Transform t = transform;
            for (int i = 0; i < _verts.Length; i++)
            {
                Color c = Albedo;
                if (Lit)
                {
                    Vector3 p = t.TransformPoint(_verts[i]);
                    Vector3 n = t.TransformDirection(_normals[i]);
                    float facing = Mathf.Max(0f, Vector3.Dot(n, (LightPosition - p).normalized));
                    Color light = AmbientLight + PointLight * facing;
                    c = new Color(c.r * Mathf.Min(1f, light.r), c.g * Mathf.Min(1f, light.g), c.b * Mathf.Min(1f, light.b));
                }
                c.a = Opacity;
                _colors[i] = c;
            }
            _mesh.colors = _colors;
            _lit = true;
        }

        void DropHiddenFaces()
        {
            Vector3 eye = transform.InverseTransformPoint(Viewer.transform.position);
            if (_faceDistance == null)
            {
                _faceDistance = new float[_allTris.Length / 3];
                _faceOrder = new int[_allTris.Length / 3];
            }

            int count = 0;
            for (int i = 0; i < _allTris.Length; i += 3)
            {
                Vector3 a = _verts[_allTris[i]], b = _verts[_allTris[i + 1]], c = _verts[_allTris[i + 2]];
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), eye - a) <= 0f) continue;
                // Farthest first: sort keys ascending, so use minus the distance.
                _faceDistance[count] = -((a + b + c) / 3f - eye).sqrMagnitude;
                _faceOrder[count] = i;
                count++;
            }
            if (SortFaces) System.Array.Sort(_faceDistance, _faceOrder, 0, count);

            _visible.Clear();
            for (int f = 0; f < count; f++)
            {
                int i = _faceOrder[f];
                _visible.Add(_allTris[i]);
                _visible.Add(_allTris[i + 1]);
                _visible.Add(_allTris[i + 2]);
            }
            _mesh.SetTriangles(_visible, 0);
        }

        void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
        }
    }
}
