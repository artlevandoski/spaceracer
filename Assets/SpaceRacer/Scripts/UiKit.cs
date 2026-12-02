using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SpaceRacer
{
    public static class Palette
    {
        public static Color32 Rgb(int rgb, float alpha = 1f)
        {
            return new Color32((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF),
                (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha) * 255f));
        }

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString(hex, out var c);
            return c;
        }
    }

    /// <summary>Equivalent of the PIXI.TextStyle objects in the original (all bold system-ui).</summary>
    public sealed class TextStyle
    {
        public float fontSize;
        public string fill;
        public string stroke;
        public float strokeWidth;
        public float lineHeight;

        public TextStyle(float fontSize, string fill, string stroke = null, float strokeWidth = 0f, float lineHeight = 0f)
        {
            this.fontSize = fontSize;
            this.fill = fill;
            this.stroke = stroke;
            this.strokeWidth = strokeWidth;
            this.lineHeight = lineHeight;
        }
    }

    /// <summary>
    /// Resolves the font. The web build used <c>system-ui, "Roboto", sans-serif</c> at weight 700,
    /// so on Board (Android) this loads the system Roboto; in the editor it uses Segoe UI Bold.
    /// The last resort is Unity's built-in runtime font (already in every player), so the game
    /// ships no font files of its own.
    /// </summary>
    public static class Fonts
    {
        static TMP_FontAsset s_Font;
        static bool s_FauxBold;

        public static TMP_FontAsset Font
        {
            get { Resolve(); return s_Font; }
        }

        public static bool FauxBold
        {
            get { Resolve(); return s_FauxBold; }
        }

        static void Resolve()
        {
            if (s_Font != null) return;

            TMP_FontAsset fallback = null;
            try
            {
                var builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                if (builtin != null) fallback = TMP_FontAsset.CreateFontAsset(builtin);
            }
            catch (System.Exception)
            {
                // No built-in font on this platform; system fonts below still apply.
            }

            (string family, string style, bool faux)[] candidates =
            {
                ("Roboto", "Bold", false),
                ("Segoe UI", "Bold", false),
                ("Roboto", "Regular", true),
            };

            foreach (var (family, style, faux) in candidates)
            {
                try
                {
                    var asset = TMP_FontAsset.CreateFontAsset(family, style, 64);
                    if (asset == null) continue;
                    // Fill the atlas up front so it never changes after outline materials copy its texture.
                    var chars = new System.Text.StringBuilder("▾");
                    for (char ch = ' '; ch <= '~'; ch++) chars.Append(ch);
                    asset.TryAddCharacters(chars.ToString(), out _);
                    asset.atlasPopulationMode = AtlasPopulationMode.Static;
                    if (fallback != null)
                    {
                        asset.fallbackFontAssetTable = new System.Collections.Generic.List<TMP_FontAsset> { fallback };
                    }
                    s_Font = asset;
                    s_FauxBold = faux;
                    return;
                }
                catch (System.Exception)
                {
                    // Font not present on this platform; try the next one.
                }
            }

            s_Font = fallback;
            s_FauxBold = true;
        }
    }

    /// <summary>
    /// Builds uGUI nodes that behave like Pixi containers: positioned from their parent's
    /// top-left origin, in pixels, y down.
    /// </summary>
    public static class Ui
    {
        public static RectTransform Node(string name, Transform parent, float x = 0f, float y = 0f)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.sizeDelta = Vector2.zero;
            rt.anchoredPosition = new Vector2(x, -y);
            return rt;
        }

        public static void SetPos(Component c, float x, float y)
        {
            ((RectTransform)c.transform).anchoredPosition = new Vector2(x, -y);
        }

        public static Shape Shape(string name, Transform parent, float x = 0f, float y = 0f)
        {
            var rt = Node(name, parent, x, y);
            rt.gameObject.AddComponent<CanvasRenderer>();
            return rt.gameObject.AddComponent<Shape>();
        }

        /// <summary>A sprite stretched to the given size, anchored at its top-left (Pixi anchor 0,0).</summary>
        public static RawImage Image(string name, Transform parent, Texture2D tex, float x, float y, float w, float h)
        {
            var rt = Node(name, parent, x, y);
            var img = rt.gameObject.AddComponent<RawImage>();
            img.raycastTarget = false;
            img.texture = tex;
            rt.sizeDelta = new Vector2(w, h);
            return img;
        }

        /// <summary>A sprite centred on its position (Pixi anchor 0.5).</summary>
        public static RawImage CenteredImage(string name, Transform parent, Texture2D tex)
        {
            var img = Image(name, parent, tex, 0f, 0f, 0f, 0f);
            img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            return img;
        }

        public static TextMeshProUGUI Text(string name, Transform parent, string text, TextStyle style,
            float x, float y, bool centered = false)
        {
            var rt = Node(name, parent, x, y);
            var tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.raycastTarget = false;
            tmp.font = Fonts.Font;
            tmp.fontStyle = Fonts.FauxBold ? FontStyles.Bold : FontStyles.Normal;
            tmp.fontSize = style.fontSize;
            tmp.color = Palette.Hex(style.fill);
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.richText = false;
            tmp.text = text;

            if (centered)
            {
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(1600f, 400f);
                tmp.alignment = TextAlignmentOptions.Center;
            }
            else
            {
                rt.sizeDelta = new Vector2(1200f, 200f);
                tmp.alignment = TextAlignmentOptions.TopLeft;
            }

            var face = tmp.font != null ? tmp.font.faceInfo : default;
            if (style.lineHeight > 0f && face.pointSize > 0)
            {
                float natural = face.lineHeight * style.fontSize / face.pointSize;
                tmp.lineSpacing = (style.lineHeight - natural) / style.fontSize * 100f;
            }

            if (!string.IsNullOrEmpty(style.stroke) && style.strokeWidth > 0f && tmp.font != null && face.pointSize > 0)
            {
                tmp.fontSharedMaterial = OutlineMaterial(tmp.font, style);
            }

            return tmp;
        }

        static readonly System.Collections.Generic.Dictionary<TextStyle, Material> s_OutlineMaterials =
            new System.Collections.Generic.Dictionary<TextStyle, Material>();

        /// <summary>One SDF material per stroked style, converting Pixi's pixel stroke to TMP outline units.</summary>
        static Material OutlineMaterial(TMP_FontAsset font, TextStyle style)
        {
            if (s_OutlineMaterials.TryGetValue(style, out var cached) && cached != null) return cached;

            var mat = new Material(font.material) { name = $"{font.name} Outline {style.stroke} {style.strokeWidth}" };
            // Outline width is in SDF gradient units: 1.0 spans the atlas padding at the font's sampling size.
            float gradient = font.atlasPadding + 1f;
            float pxPerUnit = gradient * style.fontSize / font.faceInfo.pointSize;
            // Pixi fills over a centred stroke, so only its outer half shows: dilate the face outward
            // by the same amount the outline extends, leaving an outline of strokeWidth/2 outside the glyph.
            float width = Mathf.Clamp01(style.strokeWidth / (2f * pxPerUnit));
            mat.EnableKeyword(ShaderUtilities.Keyword_Outline);
            mat.SetFloat(ShaderUtilities.ID_OutlineWidth, width);
            mat.SetFloat(ShaderUtilities.ID_FaceDilate, width);
            mat.SetColor(ShaderUtilities.ID_OutlineColor, Palette.Hex(style.stroke));
            ShaderUtilities.UpdateShaderRatios(mat);
            s_OutlineMaterials[style] = mat;
            return mat;
        }
    }
}
