namespace Cyph3rfall.Services;

/// <summary>
/// Prevents more than one running copy of the app using a named system Mutex.
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    private readonly string _mutexName;
    private Mutex? _mutex;

    public SingleInstanceService(string mutexName)
    {
        _mutexName = mutexName;
    }

    /// <summary>
    /// Returns true if this call acquired the mutex (first instance).
    /// Returns false if another instance already owns it.
    /// </summary>
    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, name: _mutexName, out bool createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
        }
        return createdNew;
    }

    public void Dispose()
    {
        if (_mutex is not null)
        {
            try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* already released */ }
            _mutex.Dispose();
            _mutex = null;
        }
    }
}
