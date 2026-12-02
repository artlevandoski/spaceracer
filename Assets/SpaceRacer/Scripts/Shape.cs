using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceRacer
{
    /// <summary>
    /// A uGUI vector shape that mirrors the PIXI.Graphics calls the original game used:
    /// build a path (Rect / RoundRect / Circle / Poly), then Fill and/or Stroke it.
    /// Coordinates are in the original's pixel space: x right, y down, relative to this node.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class Shape : MaskableGraphic
    {
        readonly List<Vector2> m_Path = new List<Vector2>();
        bool m_PathConvex = true;

        readonly List<Vector2> m_Positions = new List<Vector2>();
        readonly List<Color32> m_Colors = new List<Color32>();
        readonly List<int> m_Indices = new List<int>();

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
        }

        public Shape Clear()
        {
            m_Path.Clear();
            m_Positions.Clear();
            m_Colors.Clear();
            m_Indices.Clear();
            SetVerticesDirty();
            return this;
        }

        public Shape Rect(float x, float y, float w, float h)
        {
            m_Path.Clear();
            m_Path.Add(new Vector2(x, y));
            m_Path.Add(new Vector2(x + w, y));
            m_Path.Add(new Vector2(x + w, y + h));
            m_Path.Add(new Vector2(x, y + h));
            m_PathConvex = true;
            return this;
        }

        public Shape RoundRect(float x, float y, float w, float h, float r)
        {
            r = Mathf.Max(0f, Mathf.Min(r, Mathf.Min(w, h) / 2f));
            if (r <= 0f) return Rect(x, y, w, h);

            m_Path.Clear();
            int seg = Mathf.Clamp(Mathf.CeilToInt(r / 2f), 4, 16);
            AddArc(x + w - r, y + r, r, -90f, 0f, seg);
            AddArc(x + w - r, y + h - r, r, 0f, 90f, seg);
            AddArc(x + r, y + h - r, r, 90f, 180f, seg);
            AddArc(x + r, y + r, r, 180f, 270f, seg);
            m_PathConvex = true;
            return this;
        }

        public Shape Circle(float cx, float cy, float r)
        {
            m_Path.Clear();
            int seg = Mathf.Clamp(Mathf.CeilToInt(r), 24, 64);
            for (int i = 0; i < seg; i++)
            {
                float a = i * Mathf.PI * 2f / seg;
                m_Path.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
            }
            m_PathConvex = true;
            return this;
        }

        public Shape Poly(params float[] points)
        {
            m_Path.Clear();
            for (int i = 0; i + 1 < points.Length; i += 2)
                m_Path.Add(new Vector2(points[i], points[i + 1]));
            m_PathConvex = false;
            return this;
        }

        public Shape Fill(int rgb, float alpha = 1f)
        {
            if (m_Path.Count < 3) return this;
            var col = Palette.Rgb(rgb, alpha);
            int start = m_Positions.Count;
            foreach (var p in m_Path) Add(p, col);

            if (m_PathConvex)
            {
                for (int i = 1; i < m_Path.Count - 1; i++)
                {
                    m_Indices.Add(start);
                    m_Indices.Add(start + i);
                    m_Indices.Add(start + i + 1);
                }
            }
            else
            {
                Triangulate(m_Path, start, m_Indices);
            }

            SetVerticesDirty();
            return this;
        }

        /// <summary>Strokes the current closed path, centred on the outline (Pixi's default alignment).</summary>
        public Shape Stroke(int rgb, float width, float alpha = 1f)
        {
            int n = m_Path.Count;
            if (n < 2) return this;
            var col = Palette.Rgb(rgb, alpha);
            float half = width / 2f;
            int start = m_Positions.Count;

            for (int i = 0; i < n; i++)
            {
                Vector2 prev = m_Path[(i - 1 + n) % n];
                Vector2 cur = m_Path[i];
                Vector2 next = m_Path[(i + 1) % n];
                Vector2 n0 = Normal(cur - prev);
                Vector2 n1 = Normal(next - cur);
                Vector2 miter = (n0 + n1);
                if (miter.sqrMagnitude < 1e-6f) miter = n1;
                miter.Normalize();
                float d = Vector2.Dot(miter, n1);
                float len = half / Mathf.Max(d, 0.25f);
                Add(cur + miter * len, col);
                Add(cur - miter * len, col);
            }

            for (int i = 0; i < n; i++)
            {
                int a = start + i * 2;
                int b = start + ((i + 1) % n) * 2;
                m_Indices.Add(a); m_Indices.Add(b); m_Indices.Add(a + 1);
                m_Indices.Add(b); m_Indices.Add(b + 1); m_Indices.Add(a + 1);
            }

            SetVerticesDirty();
            return this;
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Color tintColor = color;
            for (int i = 0; i < m_Positions.Count; i++)
            {
                var p = m_Positions[i];
                Color c = m_Colors[i];
                c *= tintColor;
                vh.AddVert(new Vector3(p.x, -p.y, 0f), c, Vector2.zero);
            }
            for (int i = 0; i + 2 < m_Indices.Count; i += 3)
                vh.AddTriangle(m_Indices[i], m_Indices[i + 1], m_Indices[i + 2]);
        }

        void Add(Vector2 p, Color32 c)
        {
            m_Positions.Add(p);
            m_Colors.Add(c);
        }

        void AddArc(float cx, float cy, float r, float fromDeg, float toDeg, int seg)
        {
            for (int i = 0; i <= seg; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(fromDeg, toDeg, i / (float)seg);
                m_Path.Add(new Vector2(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r));
            }
        }

        static Vector2 Normal(Vector2 d)
        {
            if (d.sqrMagnitude < 1e-8f) return Vector2.zero;
            d.Normalize();
            return new Vector2(-d.y, d.x);
        }

        /// <summary>Ear-clipping triangulation for simple (possibly concave) polygons.</summary>
        static void Triangulate(List<Vector2> pts, int baseIndex, List<int> outIndices)
        {
            int n = pts.Count;
            var idx = new List<int>(n);
            float area = 0f;
            for (int i = 0; i < n; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % n];
                area += a.x * b.y - b.x * a.y;
            }
            for (int i = 0; i < n; i++) idx.Add(area > 0 ? i : n - 1 - i);

            int guard = 0;
            while (idx.Count > 3 && guard++ < 1000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int i0 = idx[(i - 1 + idx.Count) % idx.Count];
                    int i1 = idx[i];
                    int i2 = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[i0], b = pts[i1], c = pts[i2];
                    if (Cross(b - a, c - b) <= 0f) continue; // reflex
                    bool inside = false;
                    foreach (int j in idx)
                    {
                        if (j == i0 || j == i1 || j == i2) continue;
                        if (PointInTriangle(pts[j], a, b, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    outIndices.Add(baseIndex + i0);
                    outIndices.Add(baseIndex + i1);
                    outIndices.Add(baseIndex + i2);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3)
            {
                outIndices.Add(baseIndex + idx[0]);
                outIndices.Add(baseIndex + idx[1]);
                outIndices.Add(baseIndex + idx[2]);
            }
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a);
            float d2 = Cross(c - b, p - b);
            float d3 = Cross(a - c, p - c);
            return d1 >= 0 && d2 >= 0 && d3 >= 0;
        }
    }
}
