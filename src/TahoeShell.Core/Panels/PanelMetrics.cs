namespace TahoeShell.Core.Panels;

/// <summary>
/// Panel ve denetim merkezi ölçüleri (DIP). Onaylı taslaklardan (1c-paneller-taslak.html, koyu-mod-taslak.html):
/// 1 cqw = 12,4 DIP (panel metni 13 DIP = taslağın 1,05 cqw'si).
/// Denetim merkezi ölçüleri Apple'ın macOS Tahoe görselinden, 310 genişliğe oranlanarak (2026-11-13): kutu ve
/// daire 68, aralık 13, simge dairesi 37, kapak 45; kaydırıcılar ince çizgi.
/// </summary>
public static class PanelMetrics
{
    public const float PopoverWidth = 310, PopoverRadius = 27, PopoverPad = 10;
    public const float CcWidth = 310, CcGap = 13, TileHeight = 68, TilePad = 15, TileRadius = 34, TileTextGap = 8;
    public const float TileIcon = 37, RowIcon = 28, Circle = 68, Art = 45, ArtRadius = 9;
    public const float SliderTileHeight = 68, ThinTrack = 8, ThinIconSmall = 11, ThinIconLarge = 14, OutputButton = 25;
    public const float RowHeight = 36, RowHeight2 = 42, RowRadius = 10, RowPadX = 9, RowGap = 10;
    public const float HeaderHeight = 30, SectionHeight = 22, SeparatorHeight = 9;
    public const float SwitchW = 42, SwitchH = 24, Knob = 19;
    public const float SliderH = 26, SliderIcon = 16, SliderIconInset = 7;
    public const float GlyphSmall = 15, Spinner = 16;
    public const float TopGap = 6, EdgeGap = 12;

    public const float TitleText = 14, RowText = 13, SubText = 12, SectionText = 11.5f;
    public const float TileTitleText = 13, TileSubText = 13;
    public const byte SubAlpha = 166, SectionAlpha = 153, TileSubAlpha = 166; // %65, %60, %65

    public const int AnimationMs = 220;
}
