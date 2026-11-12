using System.Numerics;
using TahoeShell.Core.Panels;
using TahoeShell.Hosting;
using TahoeShell.Text;

namespace TahoeShell.Panels.Elements;

/// <summary>Dikey yığın: çocukları alt alta dizer, fare isabetini ilgili çocuğa yollar.</summary>
internal sealed class PanelStack(ShellHost host) : PanelElement(host)
{
    private readonly List<PanelElement> _children = [];

    public IReadOnlyList<PanelElement> Children => _children;

    public void Add(PanelElement e)
    {
        _children.Add(e);
        Visual.Children.InsertAtTop(e.Visual);
    }

    public void Replace(int index, PanelElement e)
    {
        var old = _children[index];
        Visual.Children.InsertAbove(e.Visual, old.Visual);
        Visual.Children.Remove(old.Visual);
        old.Dispose();
        _children[index] = e;
    }

    public void Clear()
    {
        foreach (var c in _children)
        {
            Visual.Children.Remove(c.Visual);
            c.Dispose();
        }
        _children.Clear();
    }

    protected override void OnLayout()
    {
        float y = 0;
        foreach (var c in _children)
        {
            c.OriginDip = OriginDip + new Vector2(0, y);
            c.Layout(WidthDip, Scale);
            c.Visual.Offset = PxOffset(0, y);
            y += c.HeightDip;
        }
        HeightDip = y;
    }

    public override void Recolor()
    {
        foreach (var c in _children) c.Recolor();
    }

    public override PanelElement? HitTest(Vector2 local)
    {
        float y = 0;
        foreach (var c in _children)
        {
            if (local.Y >= y && local.Y < y + c.HeightDip) return c.HitTest(local - new Vector2(0, y));
            y += c.HeightDip;
        }
        return null;
    }

    public override void Dispose()
    {
        foreach (var c in _children) c.Dispose();
        base.Dispose();
    }
}

/// <summary>Bölüm başlığı (taslak .sec): küçük, yarı saydam, kalın.</summary>
internal sealed class SectionLabel : PanelElement
{
    private readonly TextVisual _text;

    public SectionLabel(ShellHost host, string text) : base(host)
    {
        _text = new TextVisual(host, text, PanelMetrics.SectionText, FontWeight.Semibold, default);
        Visual.Children.InsertAtTop(_text.Visual);
        Recolor();
    }

    protected override void OnLayout()
    {
        HeightDip = PanelMetrics.SectionHeight;
        _text.Scale = Scale;
        _text.MaxWidthDip = WidthDip - 2 * PanelMetrics.RowPadX;
        _text.Visual.Offset = PxOffset(PanelMetrics.RowPadX, HeightDip - _text.SizeDip.Y);
    }

    public override void Recolor() => _text.Color = WithAlpha(Style.Text, PanelMetrics.SectionAlpha);

    public override void Dispose()
    {
        _text.Dispose();
        base.Dispose();
    }
}

/// <summary>İnce ayırıcı çizgi (taslak hr).</summary>
internal sealed class SeparatorLine : PanelElement
{
    private readonly RoundRect _line;

    public SeparatorLine(ShellHost host) : base(host)
    {
        _line = new RoundRect(C);
        Visual.Children.InsertAtTop(_line.Visual);
        Recolor();
    }

    protected override void OnLayout()
    {
        HeightDip = PanelMetrics.SeparatorHeight;
        float x = PanelMetrics.RowPadX;
        _line.Set(new Vector2(Px(x), Px(HeightDip / 2)), new Vector2(Px(WidthDip - 2 * x), MathF.Max(1, MathF.Round(Scale))), 0);
    }

    public override void Recolor() => _line.Color = Colors.Separator;

    public override void Dispose()
    {
        _line.Dispose();
        base.Dispose();
    }
}

/// <summary>Boş dikey boşluk.</summary>
internal sealed class Spacer(ShellHost host, float heightDip) : PanelElement(host)
{
    protected override void OnLayout() => HeightDip = heightDip;
}
