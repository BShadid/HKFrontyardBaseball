using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// The lettering of the original's menu blocks (WBXKomiX Medium), for the
    /// minigame's on-screen text: the score, the level line, How To Play and
    /// the prompt over the Dirtmouth bat. Drawn from a sheet of pre-lettered
    /// characters (comic_font.png, with comic_font.txt saying where each one
    /// is), made by Tools/font_atlas.py; the font file itself isn't shipped.
    /// </summary>
    internal sealed class ComicFont
    {
        struct Glyph
        {
            public Rect Uv;
            public float Left, Top, Width, Height, Advance;   // in ems
        }

        /// <summary>One placed character: its corners, in units of the size
        /// asked for, from the top of the first line (y up, so below is negative).</summary>
        public struct Quad
        {
            public Vector2 Min, Max;
            public Rect Uv;
        }

        static ComicFont _shared;

        /// <summary>The font, loaded the first time it's asked for and kept
        /// (the bat in Dirtmouth and the derby share it). Null if its files are
        /// missing from the mod.</summary>
        public static ComicFont Shared => _shared ?? (_shared = Load());

        public readonly Texture2D Sheet;
        readonly Dictionary<char, Glyph> _glyphs = new Dictionary<char, Glyph>();
        readonly float _ascent, _descent, _line, _space;
        Material _worldMaterial;

        ComicFont(Texture2D sheet, string metrics)
        {
            Sheet = sheet;
            string[] lines = metrics.Split('\n');
            float[] head = Numbers(lines[0]);
            float size = head[0];
            _ascent = head[1] / size;
            _descent = head[2] / size;
            _line = head[3] / size;
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length == 0) continue;
                float[] n = Numbers(lines[i]);
                // code x y w h left top advance
                var g = new Glyph
                {
                    Uv = new Rect(n[1] / sheet.width, 1f - (n[2] + n[4]) / sheet.height,
                        n[3] / sheet.width, n[4] / sheet.height),
                    Left = n[5] / size,
                    Top = n[6] / size,
                    Width = n[3] / size,
                    Height = n[4] / size,
                    Advance = n[7] / size
                };
                _glyphs[(char)(int)n[0]] = g;
            }
            _space = _glyphs.TryGetValue(' ', out Glyph space) ? space.Advance : 0.4f;
        }

        /// <summary>The height of a line of text, in ems.</summary>
        public float LineHeight => _line;

        /// <summary>From the top of a line to the bottom of its letters, in ems.</summary>
        public float LetterHeight => _ascent + _descent;

        /// <summary>A material for lettering in the world (not on the screen's
        /// canvas), tinted by vertex colour.</summary>
        public Material WorldMaterial
        {
            get
            {
                if (_worldMaterial == null)
                    _worldMaterial = new Material(Shader.Find("Sprites/Default"))
                    {
                        name = "Frontyard lettering",
                        mainTexture = Sheet,
                        hideFlags = HideFlags.DontUnloadUnusedAsset
                    };
                return _worldMaterial;
            }
        }

        /// <summary>
        /// Places <paramref name="text"/> line by line at <paramref name="size"/>
        /// (the height of an em), breaking lines at spaces to keep within
        /// <paramref name="wrapWidth"/> (0 for no limit). Lines are lined up on
        /// x = 0 by <paramref name="align"/>: left (start there), centre or
        /// right (end there). Returns the width of the widest line and the
        /// height of the block, from the top of the first line to the bottom
        /// of the last one's letters.
        /// </summary>
        public Vector2 Layout(string text, float size, float wrapWidth, TextAlignment align, List<Quad> into)
        {
            into.Clear();
            if (string.IsNullOrEmpty(text)) return Vector2.zero;
            List<string> lines = Wrap(text, wrapWidth > 0f ? wrapWidth / size : 0f);
            float widest = 0f;
            for (int i = 0; i < lines.Count; i++)
            {
                string line = lines[i];
                float width = Width(line);
                widest = Mathf.Max(widest, width);
                float x = align == TextAlignment.Left ? 0f : align == TextAlignment.Center ? -width / 2f : -width;
                float baseline = -(_ascent + i * _line);
                foreach (char c in line)
                {
                    if (!Find(c, out Glyph g)) { x += _space; continue; }
                    if (g.Width > 0f)
                    {
                        var min = new Vector2(x + g.Left, baseline + g.Top - g.Height);
                        into.Add(new Quad
                        {
                            Min = min * size,
                            Max = (min + new Vector2(g.Width, g.Height)) * size,
                            Uv = g.Uv
                        });
                    }
                    x += g.Advance;
                }
            }
            return new Vector2(widest, (lines.Count - 1) * _line + _ascent + _descent) * size;
        }

        bool Find(char c, out Glyph g)
        {
            if (_glyphs.TryGetValue(c, out g)) return true;
            // Curly quotes and the like, as the plain ones the sheet has.
            switch (c)
            {
                case '\u2018': case '\u2019': return _glyphs.TryGetValue('\'', out g);
                case '\u201C': case '\u201D': return _glyphs.TryGetValue('"', out g);
                case '\u2013': case '\u2014': return _glyphs.TryGetValue('-', out g);
                case '\u00A0': return _glyphs.TryGetValue(' ', out g);   // a space lines don't break at
            }
            return false;
        }

        float Width(string line)
        {
            float w = 0f;
            foreach (char c in line) w += Find(c, out Glyph g) ? g.Advance : _space;
            return w;
        }

        /// <summary>Splits at newlines, then at spaces where a line would run
        /// past <paramref name="maxWidth"/> ems (0: never). Spaces at the start
        /// of a line are kept, for indents.</summary>
        List<string> Wrap(string text, float maxWidth)
        {
            var lines = new List<string>();
            foreach (string paragraph in text.Replace("\r", "").Split('\n'))
            {
                if (maxWidth <= 0f || Width(paragraph) <= maxWidth)
                {
                    lines.Add(paragraph);
                    continue;
                }
                int start = 0;          // the current line's first character
                int lastBreak = -1;     // the last space it could break at
                for (int i = 0; i < paragraph.Length; i++)
                {
                    if (paragraph[i] == ' ' && i > start && paragraph[i - 1] != ' ') lastBreak = i;
                    if (lastBreak > start && Width(paragraph.Substring(start, i + 1 - start).TrimEnd()) > maxWidth)
                    {
                        lines.Add(paragraph.Substring(start, lastBreak - start));
                        start = lastBreak;
                        while (start < paragraph.Length && paragraph[start] == ' ') start++;
                        lastBreak = -1;
                        i = start - 1;
                    }
                }
                if (start < paragraph.Length) lines.Add(paragraph.Substring(start));
            }
            return lines;
        }

        static float[] Numbers(string line)
        {
            string[] parts = line.Trim().Split(' ');
            var n = new float[parts.Length];
            for (int i = 0; i < parts.Length; i++)
                n[i] = float.Parse(parts[i], CultureInfo.InvariantCulture);
            return n;
        }

        static ComicFont Load()
        {
            byte[] png = Resource("comic_font.png");
            byte[] txt = Resource("comic_font.txt");
            if (png == null || txt == null)
            {
                FrontyardMod.LogWarnStatic("The lettering sheet (comic_font) is missing from the mod.");
                return null;
            }
            var plain = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            plain.LoadImage(png);
            // With mipmaps: the sheet is lettered large and mostly drawn smaller.
            var sheet = new Texture2D(plain.width, plain.height, TextureFormat.RGBA32, true)
            {
                name = "Frontyard lettering",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                // Kept for the whole session: it's made here, not loaded, so a
                // scene change's clear-out of unused things would take it.
                hideFlags = HideFlags.DontUnloadUnusedAsset
            };
            sheet.SetPixels32(plain.GetPixels32());
            sheet.Apply(true);
            Object.Destroy(plain);
            return new ComicFont(sheet, System.Text.Encoding.UTF8.GetString(txt));
        }

        static byte[] Resource(string file)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("FrontyardBaseball." + file))
            {
                if (s == null) return null;
                var bytes = new byte[s.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int n = s.Read(bytes, read, bytes.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                return bytes;
            }
        }
    }
}
