using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace FrontyardBaseball
{
    /// <summary>
    /// A line (or lines) of on-screen text in the menu blocks' lettering
    /// (see <see cref="ComicFont"/>). Stands in for Unity's Text, which only
    /// draws from real font files. Lined up against its box's top edge, on
    /// the left, centre or right as <see cref="Align"/> says.
    /// </summary>
    internal sealed class ComicText : MaskableGraphic
    {
        static readonly List<ComicFont.Quad> Quads = new List<ComicFont.Quad>();

        ComicFont _lettering;
        string _text = "";
        float _size = 44f;
        TextAlignment _align = TextAlignment.Left;
        bool _wrap;

        public ComicFont Lettering { get => _lettering; set { _lettering = value; SetAllDirty(); } }

        /// <summary>The height of an em, in canvas pixels.</summary>
        public float Size { get => _size; set { _size = value; SetVerticesDirty(); } }

        public TextAlignment Align { get => _align; set { _align = value; SetVerticesDirty(); } }

        /// <summary>Whether long lines break to stay within the box's width.</summary>
        public bool Wrap { get => _wrap; set { _wrap = value; SetVerticesDirty(); } }

        public string Text
        {
            get => _text;
            set
            {
                value = value ?? "";
                if (value == _text) return;
                _text = value;
                SetVerticesDirty();
            }
        }

        public override Texture mainTexture => _lettering != null ? _lettering.Sheet : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_lettering == null || _text.Length == 0) return;
            Rect box = rectTransform.rect;
            _lettering.Layout(_text, _size, _wrap ? box.width : 0f, _align, Quads);
            float x = _align == TextAlignment.Left ? box.xMin
                : _align == TextAlignment.Center ? box.center.x : box.xMax;
            var origin = new Vector3(x, box.yMax, 0f);
            Color32 tint = color;
            foreach (ComicFont.Quad q in Quads)
            {
                int first = vh.currentVertCount;
                vh.AddVert(origin + new Vector3(q.Min.x, q.Min.y), tint, new Vector2(q.Uv.xMin, q.Uv.yMin));
                vh.AddVert(origin + new Vector3(q.Min.x, q.Max.y), tint, new Vector2(q.Uv.xMin, q.Uv.yMax));
                vh.AddVert(origin + new Vector3(q.Max.x, q.Max.y), tint, new Vector2(q.Uv.xMax, q.Uv.yMax));
                vh.AddVert(origin + new Vector3(q.Max.x, q.Min.y), tint, new Vector2(q.Uv.xMax, q.Uv.yMin));
                vh.AddTriangle(first, first + 1, first + 2);
                vh.AddTriangle(first + 2, first + 3, first);
            }
        }
    }
}
