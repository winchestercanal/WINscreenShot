using System.Collections.Immutable;

namespace WINscreenShot.Core.Annotations;

public enum TextFlow { Left, Center }

/// <param name="Halo">Cor do contorno que mantém o texto legível sobre fotos.</param>
public sealed record TextLook(int Weight, bool Condensed, int? Halo)
{
    public static readonly TextLook Plain = new(400, false, null);
}

/// <summary>Cor das letras do original e quanto apagar em volta delas.</summary>
public sealed record LetterInk(int Color, int Tolerance, int Grow);

/// <summary>Parágrafo traduzido sobre a imagem: o original é apagado e o texto novo se ajusta à caixa.</summary>
/// <param name="Cover">Linhas do original que somem; não acompanham a caixa quando ela é movida.</param>
/// <param name="MaxFontSize">Tamanho da letra original, em pixels. O texto só diminui a partir daqui.</param>
/// <param name="Lines">Linhas do original; com uma só, o texto fica centralizado na altura.</param>
public sealed record TranslationAnnotation(Guid Id, ToolStyle Style, double Scale, RectD Box, ImmutableList<RectD> Cover, string Text, double MaxFontSize, TextFlow Flow, int Lines)
    : Annotation(Id, ToolKind.Translation, Style, Scale)
{
    public TextLook Look { get; init; } = TextLook.Plain;
    /// <summary>Apaga só as letras dentro de <see cref="Cover"/>, para manter a foto entre elas. Nulo apaga tudo.</summary>
    public LetterInk? Letters { get; init; }

    public override RectD Bounds => Box;
    public override bool IsMeaningful => Box.Width >= 1 && Box.Height >= 1;
    public override bool HitTest(PointD p, double tolerance) => Box.Inflate(tolerance).Contains(p);

    public override Annotation Move(double dx, double dy) =>
        this with { Box = new(Box.Left + dx, Box.Top + dy, Box.Right + dx, Box.Bottom + dy) };

    public override Annotation Resize(int handle, PointD p, bool constrain)
    {
        var r = DragBox(Box, handle, p, constrain);
        return this with { Box = RectD.FromPoints(new(r.Left, r.Top), new(r.Right, r.Bottom)) };
    }

    /// <summary>Área do original que é apagada.</summary>
    public RectD CoverBounds => new(Cover.Min(c => c.Left), Cover.Min(c => c.Top), Cover.Max(c => c.Right), Cover.Max(c => c.Bottom));
}
