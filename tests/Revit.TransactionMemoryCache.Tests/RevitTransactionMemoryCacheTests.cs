using Microsoft.Extensions.DependencyInjection;
using Revit.Context.DI;
using Revit.TransactionMemoryCache.Abstractions.Services;
using Revit.TransactionMemoryCache.DI;
using System.Diagnostics.CodeAnalysis;
using Xunit;

namespace Revit.TransactionMemoryCache.Tests;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
    Justification = "xUnit test naming convention: MethodName_Scenario_ExpectedResult.")]
public class RevitTransactionMemoryCacheTests
{
    [Fact]
    public void GetOrCreate_ReturnsFactoryResult_AndCachesSubsequentCalls()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        var callCount = 0;

        var first = cache.GetOrCreate("key", () => { callCount++; return 42; });
        var second = cache.GetOrCreate("key", () => { callCount++; return 99; });

        Assert.Equal(42, first);
        Assert.Equal(42, second);
        Assert.Equal(1, callCount);
    }

    [Fact]
    public void GetOrCreate_WithState_PassesStateToFactory_AndCachesSubsequentCalls()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        var callCount = 0;

        var first = cache.GetOrCreate<int, int>("key", 21, state => { callCount++; return state * 2; });
        var second = cache.GetOrCreate<int, int>("key", 99, state => { callCount++; return state * 3; });

        Assert.Equal(42, first);
        Assert.Equal(42, second);
        Assert.Equal(1, callCount);
    }

    [Fact]
    public void TryGetValue_ReturnsFalse_WhenMissing()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        var found = cache.TryGetValue<string>("missing", out var value);

        Assert.False(found);
        Assert.Null(value);
    }

    [Fact]
    public void TryGetValue_ReturnsCachedValue()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        cache.GetOrCreate("key", () => "value");

        var found = cache.TryGetValue("key", out string? value);

        Assert.True(found);
        Assert.Equal("value", value);
    }

    [Fact]
    public void TryGetValue_ThrowsArgumentNullException_WhenKeyIsNull()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        Assert.Throws<System.ArgumentNullException>(() => cache.TryGetValue<string>(null!, out _));
    }

    [Fact]
    public void TryGetValue_ThrowsObjectDisposedException_AfterProviderDisposed()
    {
        var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        provider.Dispose();

        Assert.Throws<ObjectDisposedException>(() => cache.TryGetValue<string>("key", out _));
    }

    [Fact]
    public void GetOrCreate_WithState_ThrowsArgumentNullException_WhenKeyIsNull()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        Assert.Throws<System.ArgumentNullException>(
            () => cache.GetOrCreate<int, int>(null!, 0, static state => state));
    }

    [Fact]
    public void GetOrCreate_WithState_ThrowsArgumentNullException_WhenFactoryIsNull()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        Assert.Throws<System.ArgumentNullException>(
            () => cache.GetOrCreate<int, int>("key", 0, null!));
    }

    [Fact]
    public void GetOrCreate_WithState_ThrowsObjectDisposedException_AfterProviderDisposed()
    {
        var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        provider.Dispose();

        Assert.Throws<ObjectDisposedException>(
            () => cache.GetOrCreate<int, int>("key", 0, static state => state));
    }

    [Fact]
    public void GetOrCreate_ThrowsArgumentNullException_WhenKeyIsNull()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        Assert.Throws<System.ArgumentNullException>(() => cache.GetOrCreate(null!, () => 1));
    }

    [Fact]
    public void GetOrCreate_ThrowsArgumentNullException_WhenFactoryIsNull()
    {
        using var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();

        Assert.Throws<System.ArgumentNullException>(() => cache.GetOrCreate<int>("key", null!));
    }

    [Fact]
    public void GetOrCreate_ThrowsObjectDisposedException_AfterProviderDisposed()
    {
        var provider = CreateProvider();
        var cache = provider.GetRequiredService<IRevitTransactionMemoryCache>();
        provider.Dispose();

        Assert.Throws<ObjectDisposedException>(() => cache.GetOrCreate("key", () => 1));
    }

    [Fact(Skip = "Requires Revit to be installed: subscribing to ControlledApplication/UIControlledApplication events " +
                 "forces the CLR to load RevitAPI/RevitAPIUI, which cannot run outside a Revit process/installation.")]
    public void Initialize_SubscribesToRevitEvents()
    {
    }

    private static ServiceProvider CreateProvider()
    {
        var services = new ServiceCollection();
        services.AddRevitContext();
        services.AddTransactionMemoryCache();
        return services.BuildServiceProvider();
    }
}
