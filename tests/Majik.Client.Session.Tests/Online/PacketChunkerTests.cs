using System.Security.Cryptography;
using Majik.Client.Session.Online.Lobbies;

namespace Majik.Client.Session.Tests.Online;

/// <summary>The pure half of the peer-to-peer stream: splitting writes into packets of at most
/// 1170 bytes and reassembling received packets into a byte stream.</summary>
public sealed class PacketChunkerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    [Fact]
    public void ChunkerSplitsAtMaxPacketSize()
    {
        PacketChunker.MaxPacketSize.Should().Be(1170);
        var data = new byte[1170 * 2 + 5];
        var chunks = PacketChunker.Split(data).ToList();
        chunks.Select(c => c.Length).Should().Equal(1170, 1170, 5);

        PacketChunker.Split(new byte[1170]).Select(c => c.Length).Should().Equal(1170);
        PacketChunker.Split(ReadOnlyMemory<byte>.Empty).Should().BeEmpty();
        PacketChunker.Split(new byte[10], max: 4).Select(c => c.Length).Should().Equal(4, 4, 2);
        var act = () => PacketChunker.Split(new byte[10], max: 0).ToList();
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task ChunkerRoundTripsEightMegabytes()
    {
        var data = RandomNumberGenerator.GetBytes(8 * 1024 * 1024);
        var buffer = new ReassemblyBuffer();
        var reader = Task.Run(async () =>
        {
            var got = new MemoryStream();
            var block = new byte[7000];
            while (got.Length < data.Length)
            {
                var n = await buffer.ReadAsync(block, default);
                if (n == 0) break;
                got.Write(block, 0, n);
            }
            return got.ToArray();
        });

        foreach (var chunk in PacketChunker.Split(data))
        {
            chunk.Length.Should().BeLessThanOrEqualTo(PacketChunker.MaxPacketSize);
            buffer.Append(chunk.Span);
        }

        var received = await reader.WaitAsync(Wait);
        received.Length.Should().Be(data.Length);
        received.AsSpan().SequenceEqual(data).Should().BeTrue("delivery is byte-exact");
    }

    [Fact]
    public async Task ReassemblyReadsPartialChunks()
    {
        var buffer = new ReassemblyBuffer();
        buffer.Append([1, 2, 3, 4, 5]);
        buffer.Append([6, 7]);

        var small = new byte[3];
        (await buffer.ReadAsync(small, default)).Should().Be(3);
        small.Should().Equal(1, 2, 3);
        var rest = new byte[10];
        var n = await buffer.ReadAsync(rest, default);
        rest.AsSpan(0, n).ToArray().Should().Equal(4, 5, 6, 7).And.HaveCount(n);

        var pending = buffer.ReadAsync(rest, default).AsTask();
        await Task.Delay(30);
        pending.IsCompleted.Should().BeFalse("a read waits for the next packet");
        buffer.Append([9]);
        (await pending.WaitAsync(Wait)).Should().Be(1);
        rest[0].Should().Be(9);

        (await buffer.ReadAsync(Memory<byte>.Empty, default)).Should().Be(0);
    }

    [Fact]
    public async Task CompleteWithErrorFailsPendingRead()
    {
        var buffer = new ReassemblyBuffer();
        var pending = buffer.ReadAsync(new byte[4], default).AsTask();
        buffer.Complete(new IOException("The link was interrupted."));

        var act = async () => await pending.WaitAsync(Wait);
        (await act.Should().ThrowAsync<IOException>()).Which.Message.Should().Be("The link was interrupted.");
        var again = async () => await buffer.ReadAsync(new byte[4], default);
        await again.Should().ThrowAsync<IOException>();
    }

    [Fact]
    public async Task CompleteWithoutErrorDrainsThenEnds()
    {
        var buffer = new ReassemblyBuffer();
        buffer.Append([1, 2]);
        buffer.Complete(null);
        buffer.Append([3]); // after completion: ignored

        var block = new byte[8];
        (await buffer.ReadAsync(block, default)).Should().Be(2, "bytes received before the close are still read");
        (await buffer.ReadAsync(block, default)).Should().Be(0, "then end of stream");
    }

    [Fact]
    public async Task CancelledReadThrowsAndLosesNothing()
    {
        var buffer = new ReassemblyBuffer();
        using var cts = new CancellationTokenSource();
        var pending = buffer.ReadAsync(new byte[4], cts.Token).AsTask();
        cts.Cancel();
        var act = async () => await pending.WaitAsync(Wait);
        await act.Should().ThrowAsync<OperationCanceledException>();

        buffer.Append([7, 8]);
        var block = new byte[4];
        (await buffer.ReadAsync(block, default)).Should().Be(2);
        block[..2].Should().Equal(7, 8);
    }
}
