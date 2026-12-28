using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Runia.Services.Core.Infrastructure.Network;
using Runia.Tests.Fakes;
using Xunit;

namespace Runia.Tests.Tests;

public class ImageDownloaderTests
{
    [Fact]
    public async Task Download_StreamsToCacheAndReusesCompletedFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-download-{Guid.NewGuid():N}");
        var bytes = new byte[512 * 1024];
        new Random(42).NextBytes(bytes);
        var stream = new TrackingStream(bytes);
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(stream)
        }));
        var downloader = new ImageDownloader(new ClientFactory(handler), NullLogger<ImageDownloader>.Instance, directory);
        try
        {
            var path = await downloader.GetLocalPathAsync("https://example.com/image.png", TestContext.Current.CancellationToken);
            Assert.NotNull(path);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
            Assert.True(stream.ReadCount > 1);
            Assert.Equal(path, await downloader.GetLocalPathAsync("https://example.com/image.png", TestContext.Current.CancellationToken));
            Assert.Single(handler.RequestedPaths);
            Assert.Single(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Download_RejectsOversizedContentLengthWithoutCreatingCacheFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-download-{Guid.NewGuid():N}");
        var handler = new StubHttpMessageHandler((_, _) =>
        {
            var content = new ByteArrayContent([1]);
            content.Headers.ContentLength = 20 * 1024 * 1024 + 1;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
        });
        var downloader = new ImageDownloader(new ClientFactory(handler), NullLogger<ImageDownloader>.Instance, directory);
        try
        {
            var path = await downloader.GetLocalPathAsync("https://example.com/oversized.png", TestContext.Current.CancellationToken);
            Assert.Null(path);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Download_StopsOversizedStreamEvenWithoutContentLength()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-download-{Guid.NewGuid():N}");
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new OversizedStream(20 * 1024 * 1024 + 1))
        }));
        var downloader = new ImageDownloader(new ClientFactory(handler), NullLogger<ImageDownloader>.Instance, directory);
        try
        {
            var path = await downloader.GetLocalPathAsync("https://example.com/stream.png", TestContext.Current.CancellationToken);
            Assert.Null(path);
            Assert.Empty(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    [Fact]
    public async Task Download_ConcurrentRequestsPublishOnlyCompleteFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-download-{Guid.NewGuid():N}");
        var bytes = new byte[128 * 1024];
        new Random(17).NextBytes(bytes);
        var bothStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var requests = 0;
        var handler = new StubHttpMessageHandler(async (_, ct) =>
        {
            if (Interlocked.Increment(ref requests) == 2)
                bothStarted.SetResult();
            await bothStarted.Task.WaitAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new MemoryStream(bytes)) };
        });
        var downloader = new ImageDownloader(new ClientFactory(handler), NullLogger<ImageDownloader>.Instance, directory);
        try
        {
            var first = downloader.GetLocalPathAsync("https://example.com/image.png", TestContext.Current.CancellationToken);
            var second = downloader.GetLocalPathAsync("https://example.com/image.png", TestContext.Current.CancellationToken);
            var paths = await Task.WhenAll(first, second);
            var path = Assert.IsType<string>(paths[0]);
            Assert.Equal(path, paths[1]);
            Assert.Equal(bytes, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
            Assert.Single(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }

    }

    [Fact]
    public async Task Download_CancellationRemovesPartialFileAndAllowsRetry()
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Runia-download-{Guid.NewGuid():N}");
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var fail = true;
        var handler = new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new TrackingStream(new byte[128 * 1024], fail ? cancellation : null))
        }));
        var downloader = new ImageDownloader(new ClientFactory(handler), NullLogger<ImageDownloader>.Instance, directory);
        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => downloader.GetLocalPathAsync("https://example.com/image.png", cancellation.Token));
            Assert.Empty(Directory.GetFiles(directory));
            fail = false;
            var path = await downloader.GetLocalPathAsync("https://example.com/image.png", TestContext.Current.CancellationToken);
            Assert.NotNull(path);
            Assert.Equal(128 * 1024, new FileInfo(path).Length);
            Assert.Equal(2, handler.RequestedPaths.Count);
            Assert.Single(Directory.GetFiles(directory));
        }
        finally
        {
            DeleteTestDirectory(directory);
        }
    }

    private static void DeleteTestDirectory(string directory)
    {
        if (!Directory.Exists(directory)) return;
        foreach (var file in Directory.GetFiles(directory))
            File.Delete(file);
        Directory.Delete(directory);
    }

    private sealed class ClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class TrackingStream(byte[] data, CancellationTokenSource? cancel = null) : MemoryStream(data)
    {
        public int ReadCount { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            ReadCount++;
            if (ReadCount == 2 && cancel is not null)
            {
                cancel.Cancel();
                cancellationToken.ThrowIfCancellationRequested();
            }
            return base.ReadAsync(buffer, cancellationToken);
        }
    }

    private sealed class OversizedStream(int length) : Stream
    {
        private int _remaining = length;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        {
            var read = Math.Min(buffer.Length, _remaining);
            buffer[..read].Fill(0x42);
            _remaining -= read;
            return read;
        }
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(Read(buffer.Span));
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            Task.FromResult(Read(buffer, offset, count));
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
