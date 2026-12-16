namespace TahoeShell.Core.Stage;

/// <summary>
/// Örtülen şeridin geçici açılması (macOS Sahne Yöneticisi gibi): fare ekranın sol kenarında <see cref="HoldMs"/>
/// bekleyince şerit pencerelerin üstünde açılır, fare şeritten ayrıldıktan <see cref="LeaveMs"/> sonra kapanır.
/// Kenardan hızla geçmek açmaz.
/// </summary>
public sealed class StripReveal
{
    public const int HoldMs = 150, LeaveMs = 300;

    private long _edgeSince = -1, _outSince = -1;

    public bool Peeking { get; private set; }

    /// <param name="atEdge">Fare monitörün sol kenarında (şeridin boyu içinde).</param>
    /// <param name="overStrip">Fare şeridin üstünde.</param>
    /// <returns>Şerit açık mı.</returns>
    public bool Update(long nowMs, bool atEdge, bool overStrip)
    {
        if (Peeking)
        {
            if (atEdge || overStrip) { _outSince = -1; return true; }
            if (_outSince < 0) _outSince = nowMs;
            if (nowMs - _outSince >= LeaveMs) Reset();
            return Peeking;
        }
        if (!atEdge) { _edgeSince = -1; return false; }
        if (_edgeSince < 0) _edgeSince = nowMs;
        if (nowMs - _edgeSince >= HoldMs) { Peeking = true; _edgeSince = -1; }
        return Peeking;
    }

    public void Reset()
    {
        Peeking = false;
        _edgeSince = _outSince = -1;
    }
}
