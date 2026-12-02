using System.Collections.Generic;
using UnityEngine;

namespace FrontyardBaseball
{
    /// <summary>
    /// The bat leaning in Dirtmouth: a sprite drawn from the same outline as
    /// the derby's 3D bat, in its colour, barrel down. When the Knight is
    /// within reach, a "Play Ball!" prompt fades in above it, the way the game's
    /// own Listen and Rest prompts do, lettered like the derby's menu blocks.
    /// </summary>
    internal sealed class DirtmouthBat : MonoBehaviour
    {
        const int TextureHeight = 300;          // pixels, knob to cap
        // 15% bigger than a life-size bat (256 pixels a unit), about 1.35 units
        // tall, so it catches the eye walking past.
        const float PixelsPerUnit = 256f / 1.15f;
        const float ReachX = 0.9f;
        const float ReachY = 0.7f;              // feet within this of the bat's foot
        const float PromptFadeSeconds = 0.2f;
        // Not "Swing": that read as an order to swing the nail at it.
        const string Prompt = "Play Ball!";
        const float PromptSize = 0.26f;         // units an em: about the game's own prompts' capitals
        const float PromptWrapWidth = 7f;       // units, for long reward notes

        static readonly Color Wood = new Color32(0xcc, 0xaa, 0x55, 0xff);
        static readonly Color Outline = new Color(0.10f, 0.08f, 0.12f, 1f);

        Vector2 _foot;
        ComicFont _lettering;
        GameObject _prompt;
        Mesh _promptMesh;
        string _promptText;
        float _promptAlpha = -1f;
        readonly List<ComicFont.Quad> _quads = new List<ComicFont.Quad>();
        string _note;          // shown in place of the prompt for a while (a reward)
        float _noteUntil;
        Texture2D _texture;
        Sprite _sprite;

        public Vector2 Foot => _foot;

        public static DirtmouthBat Create(Vector2 foot, float lean, ComicFont lettering)
        {
            var go = new GameObject("Frontyard Bat");
            var bat = go.AddComponent<DirtmouthBat>();
            bat._texture = DrawTexture();
            bat._sprite = Sprite.Create(bat._texture,
                new Rect(0f, 0f, bat._texture.width, bat._texture.height),
                new Vector2(0.5f, 0f), PixelsPerUnit);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = bat._sprite;

            if (lettering != null)
            {
                var promptObject = new GameObject("Play Ball prompt");
                promptObject.transform.SetParent(go.transform, false);
                bat._promptMesh = new Mesh { name = "Play Ball prompt" };
                promptObject.AddComponent<MeshFilter>().sharedMesh = bat._promptMesh;
                var meshRenderer = promptObject.AddComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = lettering.WorldMaterial;
                meshRenderer.sortingOrder = 100;
                bat._lettering = lettering;
                bat._prompt = promptObject;
                bat.SetPrompt(Prompt, 0f);
            }

            // Placed last, once the prompt exists, so it goes above the bat too.
            // (Placed before, the prompt sat at the bat's foot, tilted with it.)
            bat.MoveTo(foot, lean);
            return bat;
        }

        /// <summary>Stands the bat with its barrel end on <paramref name="foot"/>.</summary>
        public void MoveTo(Vector2 foot, float lean)
        {
            _foot = foot;
            // Just behind the Knight (z 0), in front of the house walls.
            transform.position = new Vector3(foot.x, foot.y, 0.02f);
            transform.rotation = Quaternion.Euler(0f, 0f, lean);
            if (_prompt != null)
            {
                // Keep the prompt upright and above the knob.
                _prompt.transform.position = new Vector3(foot.x, foot.y + 1.8f, 0f);
                _prompt.transform.rotation = Quaternion.identity;
            }
        }

        /// <summary>Whether the Knight's feet are close enough to pick it up.</summary>
        public bool InReach(HeroController hc)
        {
            Collider2D body = hc.GetComponent<Collider2D>();
            float feetY = body != null ? body.bounds.min.y : hc.transform.position.y;
            return Mathf.Abs(hc.transform.position.x - _foot.x) < ReachX
                && Mathf.Abs(feetY - _foot.y) < ReachY;
        }

        /// <summary>Shows <paramref name="note"/> above the bat for a while, in
        /// place of the Play Ball prompt.</summary>
        public void ShowNote(string note, float seconds)
        {
            _note = note;
            _noteUntil = Time.time + seconds;
        }

        /// <summary>Fades the prompt toward shown or hidden (a note, while one
        /// is up, is always shown).</summary>
        public void ShowPrompt(bool show)
        {
            if (_prompt == null) return;
            bool noting = _note != null && Time.time < _noteUntil;
            string text = noting ? _note : Prompt;
            float target = show || noting ? 1f : 0f;
            SetPrompt(text, Mathf.MoveTowards(Mathf.Max(_promptAlpha, 0f), target, Time.deltaTime / PromptFadeSeconds));
        }

        /// <summary>Letters the prompt, centred with its bottom on the prompt's
        /// spot; only rebuilt when the words or the fade change.</summary>
        void SetPrompt(string text, float alpha)
        {
            bool newText = text != _promptText;
            if (!newText && alpha == _promptAlpha) return;
            _promptAlpha = alpha;
            var tint = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
            if (newText)
            {
                _promptText = text;
                Vector2 block = _lettering.Layout(text, PromptSize, PromptWrapWidth, TextAlignment.Center, _quads);
                var vertices = new Vector3[_quads.Count * 4];
                var uvs = new Vector2[vertices.Length];
                var triangles = new int[_quads.Count * 6];
                for (int i = 0; i < _quads.Count; i++)
                {
                    ComicFont.Quad q = _quads[i];
                    // Up by the block's height, so the last line's bottom sits on the spot.
                    Vector2 min = q.Min + new Vector2(0f, block.y), max = q.Max + new Vector2(0f, block.y);
                    vertices[i * 4] = new Vector3(min.x, min.y);
                    vertices[i * 4 + 1] = new Vector3(min.x, max.y);
                    vertices[i * 4 + 2] = new Vector3(max.x, max.y);
                    vertices[i * 4 + 3] = new Vector3(max.x, min.y);
                    uvs[i * 4] = new Vector2(q.Uv.xMin, q.Uv.yMin);
                    uvs[i * 4 + 1] = new Vector2(q.Uv.xMin, q.Uv.yMax);
                    uvs[i * 4 + 2] = new Vector2(q.Uv.xMax, q.Uv.yMax);
                    uvs[i * 4 + 3] = new Vector2(q.Uv.xMax, q.Uv.yMin);
                    int[] corners = { 0, 1, 2, 2, 3, 0 };
                    for (int k = 0; k < 6; k++) triangles[i * 6 + k] = i * 4 + corners[k];
                }
                _promptMesh.Clear();
                _promptMesh.vertices = vertices;
                _promptMesh.uv = uvs;
                _promptMesh.triangles = triangles;
                _promptMesh.RecalculateBounds();
            }
            var colors = new Color32[_promptMesh.vertexCount];
            for (int i = 0; i < colors.Length; i++) colors[i] = tint;
            _promptMesh.colors32 = colors;
        }

        void OnDestroy()
        {
            if (_sprite != null) Destroy(_sprite);
            if (_promptMesh != null) Destroy(_promptMesh);
            if (_texture != null) Destroy(_texture);
        }

        /// <summary>
        /// Paints the bat side-on from the shared outline: knob at the top,
        /// barrel at the bottom, rounded shading across its width and a dark
        /// edge like the game's ink lines.
        /// </summary>
        static Texture2D DrawTexture()
        {
            Vector2[] profile = DerbyMeshes.BatProfile;
            float maxRadius = 0f;
            foreach (Vector2 p in profile) maxRadius = Mathf.Max(maxRadius, p.y);

            int height = TextureHeight;
            int width = Mathf.CeilToInt(maxRadius * height * 2f) + 6;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Frontyard Bat",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };

            const float edge = 2.2f;   // outline thickness, pixels
            float center = (width - 1) / 2f;
            var pixels = new Color[width * height];
            for (int y = 0; y < height; y++)
            {
                // Row 0 is the bottom: the end cap. The top row is the knob.
                float along = 1f - (y + 0.5f) / height;
                float radius = RadiusAt(profile, along) * height;
                for (int x = 0; x < width; x++)
                {
                    float d = Mathf.Abs(x - center);
                    float inside = Mathf.Clamp01(radius - d + 0.5f);        // soft edge
                    if (inside <= 0f) { pixels[y * width + x] = Color.clear; continue; }

                    float across = radius > 0f ? d / radius : 1f;
                    float shade = Mathf.Lerp(1.08f, 0.62f, across * across);
                    // A soft highlight a little left of center.
                    float side = radius > 0f ? (x - center) / radius : 0f;
                    shade += 0.12f * Mathf.Exp(-Mathf.Pow((side + 0.35f) / 0.18f, 2f));
                    Color c = new Color(Wood.r * shade, Wood.g * shade, Wood.b * shade, 1f);

                    float outline = Mathf.Clamp01(edge - (radius - d) + 0.5f);
                    // The flat ends get the ink line too.
                    float endDist = Mathf.Min(along, 1f - along) * height;
                    outline = Mathf.Max(outline, Mathf.Clamp01(edge - endDist + 0.5f));
                    c = Color.Lerp(c, Outline, outline);
                    c.a = inside;
                    pixels[y * width + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        static float RadiusAt(Vector2[] profile, float along)
        {
            for (int i = 1; i < profile.Length; i++)
            {
                Vector2 a = profile[i - 1], b = profile[i];
                if (along <= b.x && b.x > a.x)
                    return Mathf.Lerp(a.y, b.y, (along - a.x) / (b.x - a.x));
            }
            return 0.03f;
        }
    }
}
