using System.Runtime.CompilerServices;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI.Events;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Primitives;
using Revit.Context.Abstractions.Services;
using Revit.TransactionMemoryCache.Abstractions.Services;

namespace Revit.TransactionMemoryCache.Services;

/// <summary>
/// Default implementation of <see cref="IRevitTransactionMemoryCache"/> and <see cref="IRevitTransactionMemoryCacheInitializer"/>.
/// Wraps an <see cref="IMemoryCache"/> and invalidates every cached entry by cancelling a shared
/// <see cref="CancellationTokenSource"/> whenever the active Revit document changes or the active view is switched.
/// </summary>
internal sealed class RevitTransactionMemoryCache(IRevitContext revitContext, IMemoryCache memoryCache)
    : IRevitTransactionMemoryCache, IRevitTransactionMemoryCacheInitializer, IDisposable
{
    private readonly object _lifecycleLock = new();
    private CancellationTokenSource? _refreshCancellationTokenSource = new();
    private bool _isInitialized;
    private bool _isDisposed;

    /// <inheritdoc />
    public bool IsInitialized {
        get {
            lock (_lifecycleLock) {
                return _isInitialized;
            }
        }
    }

    /// <inheritdoc />
    public TItem? GetOrCreate<TItem>(object key, Func<TItem> factory) {
#if NET8_0_OR_GREATER
        ThrowHelper.ThrowIfNull(key);
        ThrowHelper.ThrowIfNull(factory);
#else
        if (key is null) throw new System.ArgumentNullException(nameof(key));
        if (factory is null) throw new System.ArgumentNullException(nameof(factory));
#endif

        CancellationToken refreshToken = GetRefreshToken();
        if (memoryCache.TryGetValue(key, out object? cached))
            return (TItem?)cached;

        return CreateEntry(key, factory, refreshToken);
    }

    /// <inheritdoc />
    public TItem? GetOrCreate<TItem, TState>(object key, TState state, Func<TState, TItem> factory) {
#if NET8_0_OR_GREATER
        ThrowHelper.ThrowIfNull(key);
        ThrowHelper.ThrowIfNull(factory);
#else
        if (key is null) throw new System.ArgumentNullException(nameof(key));
        if (factory is null) throw new System.ArgumentNullException(nameof(factory));
#endif

        CancellationToken refreshToken = GetRefreshToken();
        if (memoryCache.TryGetValue(key, out object? cached))
            return (TItem?)cached;

        return CreateEntry(key, state, factory, refreshToken);
    }

    /// <inheritdoc />
    public bool TryGetValue<TItem>(object key, out TItem? value) {
#if NET8_0_OR_GREATER
        ThrowHelper.ThrowIfNull(key);
#else
        if (key is null) throw new System.ArgumentNullException(nameof(key));
#endif

        lock (_lifecycleLock) {
            ThrowIfDisposed();
        }

        if (memoryCache.TryGetValue(key, out object? cached)) {
            value = (TItem?)cached;
            return true;
        }

        value = default;
        return false;
    }

    private CancellationToken GetRefreshToken() {
        lock (_lifecycleLock) {
            ThrowIfDisposed();
            return _refreshCancellationTokenSource!.Token;
        }
    }

    /// <summary>
    /// Creates and caches a missing entry. Kept separate from <see cref="GetOrCreate{TItem}"/> so the closure
    /// that captures the refresh token and factory is only allocated on a cache miss, not before the hit check.
    /// </summary>
    private TItem? CreateEntry<TItem>(object key, Func<TItem> factory, CancellationToken refreshToken) {
        using ICacheEntry entry = memoryCache.CreateEntry(key);
        ConfigureEntry(entry, refreshToken);
        TItem? value = factory();
        entry.SetValue(value);
        return value;
    }

    /// <summary>State-carrying counterpart of <see cref="CreateEntry{TItem}"/>; see that method for why it is separate.</summary>
    private TItem? CreateEntry<TItem, TState>(object key, TState state, Func<TState, TItem> factory, CancellationToken refreshToken) {
        using ICacheEntry entry = memoryCache.CreateEntry(key);
        ConfigureEntry(entry, refreshToken);
        TItem? value = factory(state);
        entry.SetValue(value);
        return value;
    }

    private static void ConfigureEntry(ICacheEntry entry, CancellationToken refreshToken) {
        entry.AddExpirationToken(new CancellationChangeToken(refreshToken));
        entry.SlidingExpiration = TimeSpan.FromMinutes(10);
    }

    /// <inheritdoc />
    public void Initialize() {
        lock (_lifecycleLock) {
            ThrowIfDisposed();
            if (_isInitialized) return;

            SubscribeToRevitEvents();
            _isInitialized = true;
        }
    }

    /// <inheritdoc />
    public void Deinitialize() {
        lock (_lifecycleLock) {
            DeinitializeCore();
        }
    }

    /// <summary>
    /// Unsubscribes from Revit events (if initialized) and cancels/disposes the shared refresh token source.
    /// </summary>
    public void Dispose() {
        CancellationTokenSource? cancellationTokenSource;

        lock (_lifecycleLock) {
            if (_isDisposed) return;

            DeinitializeCore();
            _isDisposed = true;
            cancellationTokenSource = _refreshCancellationTokenSource;
            _refreshCancellationTokenSource = null;
        }

        if (cancellationTokenSource is not null) {
            cancellationTokenSource.Cancel();
            cancellationTokenSource.Dispose();
        }
    }

    /// <summary>Handles the <c>DocumentChanged</c> event by invalidating all cached entries.</summary>
    private void OnDocumentChanged(object? sender, DocumentChangedEventArgs e) => Refresh();

    /// <summary>Handles the <c>ViewActivated</c> event by invalidating all cached entries.</summary>
    private void OnViewActivated(object? sender, ViewActivatedEventArgs e) => Refresh();

    /// <summary>Unsubscribes from Revit events, if currently subscribed. Must be called under <see cref="_lifecycleLock"/>.</summary>
    private void DeinitializeCore() {
        if (!_isInitialized) return;

        UnsubscribeFromRevitEvents();
        _isInitialized = false;
    }

    /// <summary>
    /// Touches Revit-typed members (<c>ControlledApplication</c>/<c>UIControlledApplication</c>), which forces the CLR
    /// to resolve RevitAPI/RevitAPIUI on first invocation. Kept in its own <see cref="MethodImplOptions.NoInlining"/>
    /// method (and only ever called from behind the <c>_isInitialized</c> guard) so that <see cref="Initialize"/> and
    /// <see cref="DeinitializeCore"/> themselves stay free of Revit type references and remain JIT-compilable — and
    /// therefore callable/disposable — outside a real Revit process (e.g. in unit tests that never call <see cref="Initialize"/>).
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void SubscribeToRevitEvents() {
        revitContext.ControlledApplication!.DocumentChanged += OnDocumentChanged;
        revitContext.UIControlledApplication!.ViewActivated += OnViewActivated;
    }

    /// <summary>See <see cref="SubscribeToRevitEvents"/> — same rationale applies to unsubscription.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnsubscribeFromRevitEvents() {
        revitContext.ControlledApplication!.DocumentChanged -= OnDocumentChanged;
        revitContext.UIControlledApplication!.ViewActivated -= OnViewActivated;
    }

    /// <summary>Throws <see cref="System.ObjectDisposedException"/> if the cache has already been disposed.</summary>
    private void ThrowIfDisposed() {
#if NET8_0_OR_GREATER
        ObjectDisposedException.ThrowIf(_isDisposed, this);
#else
        if (_isDisposed) throw new ObjectDisposedException(nameof(RevitTransactionMemoryCache));
#endif
    }

    /// <summary>
    /// Invalidates every entry currently cached via <see cref="GetOrCreate{TItem}"/> by cancelling and
    /// replacing the shared <see cref="CancellationTokenSource"/> that all cache entries are linked to.
    /// </summary>
    private void Refresh() {
        CancellationTokenSource cancellationTokenSource;

        lock (_lifecycleLock) {
            if (_isDisposed) return;
            cancellationTokenSource = _refreshCancellationTokenSource!;
            _refreshCancellationTokenSource = new CancellationTokenSource();
        }

        cancellationTokenSource.Cancel();
        cancellationTokenSource.Dispose();
    }
}
