using Godot;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization.Fonts;

namespace SpireAdvisor;

internal sealed class UiDraw
{
    public static readonly Color Cream = StsColors.cream;
    public static readonly Color Gold = StsColors.gold;
    public static readonly Color Antique = new("c9a45c");
    public static readonly Color Sage = new("68c987");
    public static readonly Color Amber = new("e2a644");
    public static readonly Color Crimson = StsColors.red;
    public static readonly Color Sky = StsColors.blue;
    public static readonly Color Mist = new("c2cfd4");
    public static readonly Color Muted = new("8a989e");
    public static readonly Color InkWash = new("0d1b22");
    public static readonly Color Track = new("07121b");
    public static readonly Color Outline = new("060e13");

    readonly SystemFont fallback = new()
    {
        FontNames = ["Source Han Serif SC", "Noto Serif CJK SC", "Microsoft YaHei UI", "Yu Gothic UI", "Malgun Gothic", "Segoe UI"]
    };

    readonly StyleBoxFlat panelBox = new()
    {
        CornerRadiusTopLeft = 6,
        CornerRadiusTopRight = 6,
        CornerRadiusBottomRight = 6,
        CornerRadiusBottomLeft = 6,
        BorderWidthLeft = 0,
        BorderWidthTop = 0,
        BorderWidthRight = 0,
        BorderWidthBottom = 0,
        ShadowSize = 10,
        ShadowOffset = new Vector2(0, 3)
    };

    readonly StyleBoxFlat barBox = new()
    {
        CornerRadiusTopLeft = 3,
        CornerRadiusTopRight = 3,
        CornerRadiusBottomRight = 3,
        CornerRadiusBottomLeft = 3,
        BorderWidthLeft = 0,
        BorderWidthTop = 0,
        BorderWidthRight = 0,
        BorderWidthBottom = 0,
        ShadowSize = 0
    };

    readonly StyleBoxFlat highlightBox = new()
    {
        CornerRadiusTopLeft = 4,
        CornerRadiusTopRight = 4,
        CornerRadiusBottomRight = 4,
        CornerRadiusBottomLeft = 4,
        BorderWidthLeft = 0,
        BorderWidthTop = 0,
        BorderWidthRight = 0,
        BorderWidthBottom = 0,
        ShadowSize = 0
    };

    string loadedLocale = "\0";
    Font bold;
    Font regular;

    public UiDraw()
    {
        bold = fallback;
        regular = fallback;
    }

    public void EnsureLocale(string locale)
    {
        if (locale == loadedLocale) return;
        loadedLocale = locale;
        try
        {
            Font? b;
            Font? r;
            if (!string.IsNullOrEmpty(locale) && FontManager.NeedsFontSubstitution(locale))
            {
                b = FontManager.GetSubstituteFont(locale, FontType.Bold);
                r = FontManager.GetSubstituteFont(locale, FontType.Regular);
            }
            else
            {
                b = ResourceLoader.Load<Font>("res://fonts/kreon_bold.ttf");
                r = ResourceLoader.Load<Font>("res://fonts/kreon_regular.ttf");
            }
            bold = b ?? fallback;
            regular = r ?? fallback;
        }
        catch
        {
            bold = fallback;
            regular = fallback;
        }
    }

    public Vector2 Measure(string text, int size, bool useBold = false)
    {
        var font = useBold ? bold : regular;
        return font.GetStringSize(text, fontSize: size);
    }

    public void FadeStrip(Node2D c, Rect2 rect, Color baseColor, float alpha, float fadeRatio = 0.18f)
    {
        if (rect.Size.X <= 2f || rect.Size.Y <= 1f || alpha <= 0.001f) return;
        float x0 = rect.Position.X;
        float x3 = rect.End.X;
        float y0 = rect.Position.Y;
        float y1 = rect.End.Y;
        float edge = Math.Min(rect.Size.X * 0.49f, rect.Size.X * Math.Clamp(fadeRatio, 0.05f, 0.49f));
        float x1 = x0 + edge;
        float x2 = x3 - edge;
        var clear = new Color(baseColor, 0f);
        var solid = new Color(baseColor, alpha);

        c.DrawPolygon([new(x0, y0), new(x1, y0), new(x1, y1), new(x0, y1)], [clear, solid, solid, clear], [], null);
        if (x2 > x1)
            c.DrawPolygon([new(x1, y0), new(x2, y0), new(x2, y1), new(x1, y1)], [solid, solid, solid, solid], [], null);
        c.DrawPolygon([new(x2, y0), new(x3, y0), new(x3, y1), new(x2, y1)], [solid, clear, clear, solid], [], null);
    }

    public void Hairline(Node2D c, float x1, float x2, float y, Color color, float alpha, bool diamond = false, float thickness = 1.4f)
    {
        if (x2 <= x1 + 2f) return;
        FadeStrip(c, new Rect2(x1, y - thickness * 0.5f, x2 - x1, thickness), color, alpha, 0.25f);
        if (diamond)
        {
            float cx = (x1 + x2) * 0.5f;
            float rx = 4f;
            float ry = 3.5f;
            c.DrawColoredPolygon([new(cx, y - ry), new(cx + rx, y), new(cx, y + ry), new(cx - rx, y)], new Color(color, alpha));
        }
    }

    public void OpenPanel(Node2D c, Rect2 rect, float alpha, bool topDiamond = true)
    {
        panelBox.BgColor = new Color(InkWash, 0.78f * alpha);
        panelBox.ShadowColor = new Color(0f, 0f, 0f, 0.36f * alpha);
        c.DrawStyleBox(panelBox, rect);
        Hairline(c, rect.Position.X + 4f, rect.End.X - 4f, rect.Position.Y, Antique, 0.75f * alpha, topDiamond);
        Hairline(c, rect.Position.X + 4f, rect.End.X - 4f, rect.End.Y, Antique, 0.55f * alpha, false);
    }

    public float Text(Node2D c, Vector2 pos, string text, Color color, int size, bool useBold = false,
        HorizontalAlignment align = HorizontalAlignment.Left, float maxWidth = 0f, float alpha = 1f, int outline = 3)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        var font = useBold ? bold : regular;
        int actualSize = size;
        var textSize = font.GetStringSize(text, fontSize: actualSize);
        if (maxWidth > 0f && textSize.X > maxWidth)
        {
            while (actualSize > 11 && textSize.X > maxWidth)
            {
                actualSize--;
                textSize = font.GetStringSize(text, fontSize: actualSize);
            }
        }
        float drawX = align switch
        {
            HorizontalAlignment.Center => pos.X - textSize.X * 0.5f,
            HorizontalAlignment.Right => pos.X - textSize.X,
            _ => pos.X
        };
        var drawPos = new Vector2(drawX, pos.Y);
        c.DrawString(font, drawPos + new Vector2(0f, 1.5f), text, HorizontalAlignment.Left, -1f, actualSize, new Color(0f, 0f, 0f, 0.45f * alpha));
        if (outline > 0)
            c.DrawStringOutline(font, drawPos, text, HorizontalAlignment.Left, -1f, actualSize, outline, new Color(Outline, 0.88f * alpha));
        c.DrawString(font, drawPos, text, HorizontalAlignment.Left, -1f, actualSize, new Color(color, alpha));
        return textSize.X;
    }

    public float TopBanner(Node2D c, float centerX, float topY, string title, string? subtitle,
        Color titleColor, Color subColor, float maxWidth, float alpha, int fontDelta)
    {
        int titleSize = Math.Clamp(21 + fontDelta, 14, 28);
        int subSize = Math.Clamp(15 + fontDelta, 11, 21);
        float maxTextW = Math.Max(160f, maxWidth - 96f);

        float tW = Measure(title, titleSize, true).X;
        int actualTitle = titleSize;
        while (actualTitle > 11 && tW > maxTextW)
        {
            actualTitle--;
            tW = Measure(title, actualTitle, true).X;
        }

        bool hasSub = !string.IsNullOrEmpty(subtitle);
        int actualSub = subSize;
        float sW = hasSub ? Measure(subtitle!, actualSub, false).X : 0f;
        if (hasSub)
        {
            while (actualSub > 11 && sW > maxTextW)
            {
                actualSub--;
                sW = Measure(subtitle!, actualSub, false).X;
            }
        }

        float innerW = Math.Max(tW, sW);
        float width = Math.Min(maxWidth, innerW + 90f);
        float padTop = 9f;
        float titleLineH = actualTitle + 8f;
        float subLineH = hasSub ? actualSub + 8f : 0f;
        float height = padTop + titleLineH + (hasSub ? 7f + subLineH : 4f) + 6f;

        float x = Mathf.Clamp(centerX - width * 0.5f, 4f, Math.Max(4f, c.GetViewportRect().Size.X - width - 4f));
        var rect = new Rect2(x, topY, width, height);
        FadeStrip(c, rect, InkWash, 0.68f * alpha, 0.22f);

        float midX = x + width * 0.5f;
        float titleBaseline = topY + padTop + actualTitle;
        Text(c, new Vector2(midX, titleBaseline), title, titleColor, actualTitle, true, HorizontalAlignment.Center, maxTextW, alpha, 4);

        float ruleY = titleBaseline + 6f;
        float ruleHalf = Math.Min(width * 0.42f, Math.Max(innerW * 0.5f + 16f, 90f));
        Hairline(c, midX - ruleHalf, midX + ruleHalf, ruleY, Antique, 0.55f * alpha, false, 1.2f);

        if (hasSub)
            Text(c, new Vector2(midX, ruleY + 6f + actualSub), subtitle!, subColor, actualSub, false, HorizontalAlignment.Center, maxTextW, alpha, 3);

        return rect.End.Y;
    }

    public void FloatingTag(Node2D c, Vector2 center, string text, Color color, int size, float maxWidth, float alpha, bool useBold = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        var bounds = c.GetViewportRect().Size;
        float limit = maxWidth > 0f ? Math.Min(maxWidth, bounds.X - 12f) : bounds.X - 12f;
        float maxTextW = Math.Max(40f, limit - 28f);
        int actualSize = size;
        float tw = Measure(text, actualSize, useBold).X;
        while (actualSize > 11 && tw > maxTextW)
        {
            actualSize--;
            tw = Measure(text, actualSize, useBold).X;
        }
        float width = Math.Min(limit, tw + 34f);
        float height = actualSize + 10f;
        float left = Mathf.Clamp(center.X - width * 0.5f, 4f, Math.Max(4f, bounds.X - width - 4f));
        float top = Mathf.Clamp(center.Y - height * 0.5f, 4f, Math.Max(4f, bounds.Y - height - 4f));
        FadeStrip(c, new Rect2(left, top, width, height), InkWash, 0.62f * alpha, 0.20f);
        Text(c, new Vector2(left + width * 0.5f, top + actualSize + 2f), text, color, actualSize, useBold,
            HorizontalAlignment.Center, maxTextW, alpha, 3);
    }

    public void ProgressBar(Node2D c, Rect2 rect, float ratio, Color fill, float alpha)
    {
        if (rect.Size.X <= 1f || rect.Size.Y <= 1f) return;
        barBox.BgColor = new Color(Track, 0.85f * alpha);
        c.DrawStyleBox(barBox, rect);
        float clamped = Mathf.Clamp(ratio, 0f, 1f);
        if (clamped > 0.001f)
        {
            float w = Math.Max(rect.Size.Y, rect.Size.X * clamped);
            w = Math.Min(w, rect.Size.X);
            barBox.BgColor = new Color(fill, 0.92f * alpha);
            c.DrawStyleBox(barBox, new Rect2(rect.Position, new Vector2(w, rect.Size.Y)));
        }
    }

    public void Tickbox(Node2D c, Vector2 topLeft, float size, bool isChecked, bool selected, float alpha)
    {
        var rect = new Rect2(topLeft, new Vector2(size, size));
        c.DrawRect(rect, new Color(Track, 0.65f * alpha));
        c.DrawRect(rect, new Color(selected ? Gold : Antique, 0.9f * alpha), false, 1.5f);
        if (isChecked)
        {
            var mark = new Color(selected ? Gold : Cream, alpha);
            var p1 = topLeft + new Vector2(size * 0.22f, size * 0.54f);
            var p2 = topLeft + new Vector2(size * 0.43f, size * 0.76f);
            var p3 = topLeft + new Vector2(size * 0.80f, size * 0.26f);
            c.DrawLine(p1, p2, mark, 2.0f, true);
            c.DrawLine(p2, p3, mark, 2.0f, true);
        }
    }

    public void RowHighlight(Node2D c, Rect2 rect, float alpha)
    {
        highlightBox.BgColor = new Color(1f, 1f, 1f, 0.08f * alpha);
        c.DrawStyleBox(highlightBox, rect);
        c.DrawRect(new Rect2(rect.Position.X, rect.Position.Y + 3f, 2.5f, Math.Max(4f, rect.Size.Y - 6f)), new Color(Gold, 0.95f * alpha));
    }

    public void StepBubble(Node2D c, Vector2 center, int step, string? target, float alpha, int fontDelta)
    {
        float r = Math.Clamp(13f + fontDelta * 0.5f, 11f, 16f);
        c.DrawCircle(center, r, new Color(InkWash, 0.90f * alpha));
        c.DrawArc(center, r, 0f, Mathf.Tau, 32, new Color(Gold, 0.95f * alpha), 1.8f, true);
        int numSize = Math.Clamp(14 + fontDelta, 11, 18);
        Text(c, new Vector2(center.X, center.Y + numSize * 0.36f), step.ToString(), Gold, numSize, true,
            HorizontalAlignment.Center, 0f, alpha, 2);
        if (!string.IsNullOrEmpty(target))
            FloatingTag(c, center - new Vector2(0f, r + 13f), "→ " + target, Cream, Math.Clamp(12 + fontDelta, 11, 16), 170f, alpha, false);
    }
}
