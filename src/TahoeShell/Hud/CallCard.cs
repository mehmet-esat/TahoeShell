using System.Numerics;
using TahoeShell.ControlCenter.Tiles;
using TahoeShell.Core.Notifications;
using TahoeShell.Core.Phone;
using TahoeShell.Core.Theming;
using TahoeShell.Glass;
using TahoeShell.Hosting;
using TahoeShell.MenuBar;
using TahoeShell.Panels;
using TahoeShell.Panels.Elements;
using TahoeShell.Text;

namespace TahoeShell.Hud;

/// <summary>
/// Telefonda çalan arama: solda arayanın baş harfleri, ortada adı ve numarası, sağda reddet ve yanıtla. Konuşma telefonda
/// sürer. Telefonun izin vermediği düğme gösterilmez; kart, telefon çalmayı bırakınca gider.
/// </summary>
internal sealed class CallCard : GlassTile
{
    private const float Pad = CardMetrics.Pad, Avatar = CardMetrics.Icon, Button = 34, ButtonRight = 15, ButtonGap = 10, Symbol = 22;
    private static readonly Rgba White = new(255, 255, 255, 255), Green = new(0x34, 0xC7, 0x59, 255), Red = new(0xFF, 0x3B, 0x30, 255),
        AvatarColor = new(0x8E, 0x95, 0xA5, 255);

    private sealed record CallButton(RoundRect Disc, IconVisual Symbol, bool Answer)
    {
        public float X { get; set; }
    }

    private readonly RoundRect _avatar;
    private readonly TextVisual? _initials;
    private readonly IconVisual? _person;
    private readonly PhoneBadge _badge;
    private readonly TextVisual _name, _text;
    private readonly List<CallButton> _buttons = []; // sağdan sola
    private readonly Action<bool> _act;
    private CallButton? _pressed;
    private bool _waiting;

    public CallCard(ShellHost host, PhoneCall call, Action<bool> act) : base(host, new GlassShape.RoundedRect(CardMetrics.Radius))
    {
        _act = act;
        _avatar = new RoundRect(C) { Color = AvatarColor };
        Content.Children.InsertAtTop(_avatar.Visual);
        if (CallerRules.Initials(call.Name) is { } initials)
        {
            _initials = new TextVisual(host, initials, 13, FontWeight.Semibold, White);
            Content.Children.InsertAtTop(_initials.Visual);
        }
        else
        {
            _person = new IconVisual(host, Glyphs.Person, White, new Vector2(22));
            Content.Children.InsertAtTop(_person.Visual);
        }
        _badge = new PhoneBadge(host);
        Content.Children.InsertAtTop(_badge.Visual);
        _name = new TextVisual(host, call.Name, 13, FontWeight.Semibold, Style.Text);
        _text = new TextVisual(host, call.Text.Length > 0 && call.Text != call.Name ? call.Text : "Gelen arama", 13, FontWeight.Regular, Style.Text);
        Content.Children.InsertAtTop(_name.Visual);
        Content.Children.InsertAtTop(_text.Visual);
        if (call.Answer) Add(Green, Glyphs.PickUp, answer: true);
        if (call.Decline) Add(Red, Glyphs.HangUp, answer: false);

        void Add(Rgba color, Glyphs.Glyph glyph, bool answer)
        {
            var b = new CallButton(new RoundRect(C) { Color = color }, new IconVisual(host, glyph, White, new Vector2(Symbol)), answer);
            _buttons.Add(b);
            Content.Children.InsertAtTop(b.Disc.Visual);
            Content.Children.InsertAtTop(b.Symbol.Visual);
        }
    }

    protected override float MeasureHeight() => Pad * 2 + Avatar;

    protected override void LayoutContent()
    {
        float size = Px(Avatar);
        _avatar.Set(new Vector2(Px(Pad)), new Vector2(size), size / 2);
        if (_initials != null)
        {
            _initials.Scale = Scale;
            _initials.Visual.Offset = PxOffset(Pad + (Avatar - _initials.SizeDip.X) / 2, Pad + (Avatar - _initials.SizeDip.Y) / 2);
        }
        if (_person != null)
        {
            _person.Scale = Scale;
            _person.Visual.Offset = PxOffset(Pad + (Avatar - 22) / 2, Pad + (Avatar - 22) / 2);
        }
        _badge.Place(Pad, Pad, Scale);

        float x = WidthDip - ButtonRight;
        foreach (var b in _buttons)
        {
            x -= Button;
            b.X = x;
            float y = (HeightDip - Button) / 2, d = Px(Button);
            b.Disc.Set(new Vector2(Px(x), Px(y)), new Vector2(d), d / 2);
            b.Symbol.Scale = Scale;
            b.Symbol.Visual.Offset = PxOffset(x + (Button - Symbol) / 2, y + (Button - Symbol) / 2);
            x -= ButtonGap;
        }

        foreach (var t in new[] { _name, _text })
        {
            t.Scale = Scale;
            t.MaxWidthDip = x - CardMetrics.TextX;
        }
        float top = HeightDip / 2 - CardMetrics.Line;
        _name.Visual.Offset = PxOffset(CardMetrics.TextX, top);
        _text.Visual.Offset = PxOffset(CardMetrics.TextX, top + CardMetrics.Line);
    }

    private CallButton? At(Vector2 p) =>
        _buttons.Find(b => Vector2.Distance(p, new Vector2(b.X + Button / 2, HeightDip / 2)) <= Button / 2);

    private static void Dim(CallButton b, float opacity) => b.Disc.Visual.Opacity = b.Symbol.Visual.Opacity = opacity;

    public override void OnPress(Vector2 local)
    {
        if (_waiting) return;
        _pressed = At(local);
        if (_pressed != null) Dim(_pressed, 0.7f);
    }

    public override void OnRelease(Vector2 local, bool inside)
    {
        if (_pressed is not { } b) return;
        _pressed = null;
        if (!inside || At(local) != b)
        {
            Dim(b, 1);
            return;
        }
        // Kart, telefon yanıtlayınca kendisi gider. Gitmezse düğmeler yeniden kullanılabilir.
        _waiting = true;
        foreach (var each in _buttons) Dim(each, 0.4f);
        _act(b.Answer);
        Host.After(TimeSpan.FromSeconds(4), () =>
        {
            if (IsDisposed) return;
            _waiting = false;
            foreach (var each in _buttons) Dim(each, 1);
        });
    }

    public override void Dispose()
    {
        _avatar.Dispose();
        _initials?.Dispose();
        _person?.Dispose();
        _badge.Dispose();
        _name.Dispose();
        _text.Dispose();
        foreach (var b in _buttons)
        {
            b.Disc.Dispose();
            b.Symbol.Dispose();
        }
        base.Dispose();
    }
}
