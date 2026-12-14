namespace Revit.TransactionMemoryCache.Abstractions.Services;

/// <summary>
/// Provides in-memory memoization of values whose lifetime is tied to the currently open Revit document,
/// automatically invalidated on document changes or view activation.
/// </summary>
public interface IRevitTransactionMemoryCache
{
    /// <summary>
    /// Returns the cached value for <paramref name="key"/>, computing and caching it via <paramref name="factory"/>
    /// if it is not already present or has been invalidated.
    /// </summary>
    /// <typeparam name="TItem">The type of the cached value.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="factory">Produces the value to cache when it is missing.</param>
    /// <exception cref="System.ArgumentNullException"><paramref name="key"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ObjectDisposedException">The cache has been disposed.</exception>
    TItem? GetOrCreate<TItem>(object key, Func<TItem> factory);

    /// <summary>
    /// Returns the cached value for <paramref name="key"/>, computing and caching it via <paramref name="factory"/>
    /// with <paramref name="state"/> if it is not already present or has been invalidated.
    /// </summary>
    /// <typeparam name="TItem">The type of the cached value.</typeparam>
    /// <typeparam name="TState">The type of the state passed to the factory.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="state">The call-site state passed to <paramref name="factory"/>.</param>
    /// <param name="factory">Produces the value to cache when it is missing.</param>
    /// <returns>The cached or newly created value.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="key"/> or <paramref name="factory"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ObjectDisposedException">The cache has been disposed.</exception>
    /// <remarks>
    /// Use this overload when the factory needs call-site data: the factory can then be a static lambda
    /// passed with its state, so a cache hit allocates neither a closure nor a delegate. The state is
    /// only passed to the factory on a miss and is not stored in the cache or compared as part of
    /// <paramref name="key"/>; every input that affects the result must still identify the key. A tuple
    /// or a readonly record struct carries several values as one state without an extra overload.
    /// </remarks>
    TItem? GetOrCreate<TItem, TState>(object key, TState state, Func<TState, TItem> factory);

    /// <summary>
    /// Attempts to retrieve the cached value for <paramref name="key"/> without invoking a factory.
    /// </summary>
    /// <typeparam name="TItem">The type of the cached value.</typeparam>
    /// <param name="key">The cache key.</param>
    /// <param name="value">The cached value when found; otherwise <see langword="default"/>.</param>
    /// <returns><see langword="true"/> when a live cached value exists; otherwise <see langword="false"/>.</returns>
    /// <exception cref="System.ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
    /// <exception cref="System.ObjectDisposedException">The cache has been disposed.</exception>
    /// <remarks>
    /// A lookup never invokes a factory or creates a delegate for one. Values invalidated by a document
    /// change or view activation are not returned.
    /// </remarks>
    bool TryGetValue<TItem>(object key, out TItem? value);
}
