using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Microsoft.Extensions.Logging.Abstractions;
using Runia.Domain.Models;
using Runia.Services.Core.Navigation;
using Runia.Tests.Fakes;
using Runia.ViewModels.Main;
using Xunit;

namespace Runia.Tests.Tests;

public class MemoryOwnershipTests
{
    [Fact]
    public void ServerDetails_ReceivesImageChangesOnlyFromSelectedServer()
    {
        var first = new ServerPack();
        var second = new ServerPack();
        var details = CreateDetails();

        details.SetSelectedServer(first);
        first.LocalImagePath = "first.png";
        Assert.Equal("first.png", details.ImageUrl);
        details.SetSelectedServer(second);
        first.LocalImagePath = "stale.png";
        Assert.NotEqual("stale.png", details.ImageUrl);
        second.LocalImagePath = "second.png";
        Assert.Equal("second.png", details.ImageUrl);
    }

    [Fact]
    public void ServerDetails_DoesNotRemainAliveThroughServerSubscription()
    {
        var server = new ServerPack();
        var references = Enumerable.Range(0, 30).Select(_ => CreateUnreferencedDetails(server)).ToArray();

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        Assert.All(references, reference => Assert.False(reference.IsAlive));
        GC.KeepAlive(server);
    }

    [Fact]
    public void ChangingNavigationHost_ClearsCachedPageDataContexts()
    {
        var navigation = new NavigationService();
        var oldHost = new ContentControl();
        var page = new ContentControl { DataContext = new object() };
        var cache = (Dictionary<Type, Control>)typeof(NavigationService)
            .GetField("_viewCache", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(navigation)!;
        navigation.SetHost(oldHost);
        cache.Add(typeof(MemoryOwnershipTests), page);
        oldHost.Content = page;

        navigation.SetHost(new ContentControl());

        Assert.Null(oldHost.Content);
        Assert.Null(page.DataContext);
        Assert.Empty(cache);
        Assert.Null(navigation.CurrentViewModel);
    }

    private static ServerDetailsViewModel CreateDetails() =>
        new(null!, new RecordingDialogService(), new RecordingNavigationService(), NullLogger<ServerDetailsViewModel>.Instance);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateUnreferencedDetails(ServerPack server)
    {
        var details = CreateDetails();
        details.SetSelectedServer(server);
        return new WeakReference(details);
    }
}
