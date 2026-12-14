namespace Dnet.Image.Typography;

/// <summary>Base reading direction for each hard-break-delimited paragraph.</summary>
public enum TextDirection
{
    /// <summary>Follow the first strong letter, defaulting to left-to-right.</summary>
    Auto,
    /// <summary>Left-to-right paragraph with embedded right-to-left runs.</summary>
    LeftToRight,
    /// <summary>Right-to-left paragraph with embedded left-to-right runs.</summary>
    RightToLeft
}

/// <summary>Automatic line breaking for a paragraph. Explicit newlines are always preserved.</summary>
public enum TextWrap
{
    /// <summary>Clip long lines at the image edges.</summary>
    None,
    /// <summary>Prefer spaces and hyphens, breaking long words at text element boundaries.</summary>
    Word,
    /// <summary>Allow a break between any two text elements.</summary>
    Character
}

/// <summary>Style of one span of text. Dimensions are in pixels.</summary>
public sealed record TextStyle(float FontSize, Rgba Colour)
{
    /// <summary>Optional full-precision ink used by RGBA16 renderers instead of Colour.</summary>
    public Rgba64? Colour16 { get; init; }
    /// <summary>Use supported OpenType GPOS pair positioning in preference to the legacy kern table.</summary>
    public bool OpenTypeKerning { get; init; }
    /// <summary>Request small capitals through the font's smcp single substitutions.</summary>
    public bool SmallCaps { get; init; }
    /// <summary>Request tabular figures through the font's tnum single substitutions.</summary>
    public bool TabularFigures { get; init; }
    /// <summary>Enable standard OpenType ligatures in supplied fonts. Required Arabic ligatures remain active.</summary>
    public bool StandardLigatures { get; init; } = true;
    /// <summary>Primary typeface. Defaults to the embedded Roboto.</summary>
    public FontFace Font { get; init; } = FontFace.Default;
    /// <summary>Optional secondary face for missing characters.</summary>
    public FontFace? Fallback { get; init; }
    /// <summary>Extra space between text elements, excluding line ends.</summary>
    public float LetterSpacing { get; init; }
    /// <summary>Extra advance for each regular space.</summary>
    public float WordSpacing { get; init; }
    /// <summary>Positive values raise the span relative to the common baseline.</summary>
    public float BaselineShift { get; init; }
    /// <summary>Apply horizontal pairs from the font's legacy kern table.</summary>
    public bool Kerning { get; init; } = true;
    /// <summary>Draw a rule below the baseline.</summary>
    public bool Underline { get; init; }
    /// <summary>Draw a rule through the text.</summary>
    public bool Strikethrough { get; init; }

    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Font);
        if (!(FontSize > 0 && FontSize <= 4096)) throw new ArgumentOutOfRangeException(nameof(FontSize));
        if (!(Math.Abs(LetterSpacing) <= 4096)) throw new ArgumentOutOfRangeException(nameof(LetterSpacing));
        if (!(Math.Abs(WordSpacing) <= 4096)) throw new ArgumentOutOfRangeException(nameof(WordSpacing));
        if (!(Math.Abs(BaselineShift) <= 4096)) throw new ArgumentOutOfRangeException(nameof(BaselineShift));
    }
}

/// <summary>A span of text with one style. Adjacent spans share line breaks and baselines.</summary>
public readonly record struct TextRun(string Text, TextStyle Style);

/// <summary>Paragraph layout settings. Defaults to word wrapping with no line limit.</summary>
public sealed record ParagraphOptions
{
    /// <summary>Base paragraph direction. The default uses the first strong character.</summary>
    public TextDirection Direction { get; init; }
    /// <summary>Alignment of each line's typographic advance.</summary>
    public TextAlignment Alignment { get; init; }
    /// <summary>Automatic wrapping strategy.</summary>
    public TextWrap Wrap { get; init; } = TextWrap.Word;
    /// <summary>Extra vertical pixels between lines.</summary>
    public int LineGap { get; init; }
    /// <summary>Maximum visible lines, or zero for unlimited lines.</summary>
    public int MaxLines { get; init; }
    /// <summary>End a truncated line with an ellipsis if the marker fits.</summary>
    public bool Ellipsis { get; init; }

    internal void Validate()
    {
        if (Direction is < TextDirection.Auto or > TextDirection.RightToLeft)
            throw new ArgumentOutOfRangeException(nameof(Direction));
        if (Alignment is < TextAlignment.Left or > TextAlignment.End)
            throw new ArgumentOutOfRangeException(nameof(Alignment));
        if (Wrap is < TextWrap.None or > TextWrap.Character) throw new ArgumentOutOfRangeException(nameof(Wrap));
        ArgumentOutOfRangeException.ThrowIfNegative(LineGap);
        ArgumentOutOfRangeException.ThrowIfNegative(MaxLines);
    }
}

/// <summary>Text and measured line box in image coordinates, including the absolute baseline.</summary>
public readonly record struct TextLine(string Text, float Left, int Top, float Width, int Height, int Baseline)
{
    /// <summary>Resolved paragraph direction shared by its wrapped lines.</summary>
    public TextDirection Direction { get; init; }
}
