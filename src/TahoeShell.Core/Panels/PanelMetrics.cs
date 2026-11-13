namespace TahoeShell.Core.Panels;

/// <summary>
/// Panel ve denetim merkezi ölçüleri (DIP). Onaylı taslaklardan (1c-paneller-taslak.html, koyu-mod-taslak.html):
/// 1 cqw = 12,4 DIP (panel metni 13 DIP = taslağın 1,05 cqw'si).
/// Denetim merkezi ölçüleri macOS Tahoe ekran görüntüsünden ölçüldü (2026-11-13): kutu başlığı 13 DIP iken kutu
/// 57 yüksekliğinde, sütun 125, aralık 11; kaydırıcılar ince çizgi.
/// </summary>
public static class PanelMetrics
{
    public const float PopoverWidth = 310, PopoverRadius = 27, PopoverPad = 10;
    public const float CcWidth = 261, CcGap = 11, TileHeight = 57, TilePad = 12, TileRadius = 28.5f, TileTextGap = 6;
    public const float TileIcon = 34, RowIcon = 28, Circle = 55, Art = 33, ArtRadius = 6;
    public const float SliderTileHeight = 60, ThinTrack = 6, ThinIconSmall = 12, ThinIconLarge = 15, OutputButton = 22;
    public const float RowHeight = 36, RowHeight2 = 42, RowRadius = 10, RowPadX = 9, RowGap = 10;
    public const float HeaderHeight = 30, SectionHeight = 22, SeparatorHeight = 9;
    public const float SwitchW = 42, SwitchH = 24, Knob = 19;
    public const float SliderH = 26, SliderIcon = 16, SliderIconInset = 7;
    public const float GlyphSmall = 15, Spinner = 16;
    public const float TopGap = 6, EdgeGap = 12;

    public const float TitleText = 14, RowText = 13, SubText = 12, SectionText = 11.5f;
    public const float TileTitleText = 13, TileSubText = 13;
    public const byte SubAlpha = 166, SectionAlpha = 153, TileSubAlpha = 204; // %65, %60, %80

    public const int AnimationMs = 220;
}
