namespace TahoeShell.Core.Devices;

/// <summary>
/// Yavaş bir yazmayı (DDC/CI parlaklık) arka plan iş parçacığında yapar. Uygulanırken gelen değerlerden yalnızca
/// sonuncusu uygulanır; böylece hızlı kaydırmada UI beklemez ve yazmalar cihazın hızına kendiliğinden kısılır.
/// </summary>
public sealed class CoalescingWorker<T> : IDisposable
{
    private readonly Action<T> _apply;
    private readonly Action<Exception> _onError;
    private readonly object _lock = new();
    private readonly Thread _thread;
    private bool _hasValue, _disposed;
    private T _value = default!;

    public CoalescingWorker(Action<T> apply, Action<Exception> onError)
    {
        _apply = apply;
        _onError = onError;
        _thread = new Thread(Loop) { IsBackground = true, Name = "CoalescingWorker" };
        _thread.Start();
    }

    public void Push(T value)
    {
        lock (_lock)
        {
            _value = value;
            _hasValue = true;
            Monitor.Pulse(_lock);
        }
    }

    private void Loop()
    {
        while (true)
        {
            T value;
            lock (_lock)
            {
                while (!_hasValue && !_disposed) Monitor.Wait(_lock);
                if (_disposed) return;
                value = _value;
                _hasValue = false;
            }
            try { _apply(value); }
            catch (Exception e) { _onError(e); }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            Monitor.Pulse(_lock);
        }
    }
}
