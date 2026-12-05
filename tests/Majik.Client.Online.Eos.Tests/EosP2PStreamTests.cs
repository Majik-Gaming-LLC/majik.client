using System.Security.Cryptography;
using Epic.OnlineServices;
using Majik.Client.Session.Online.Lobbies;

namespace Majik.Client.Online.Eos.Tests;

/// <summary>The stream's send queue and receive side against a fake P2P sink (no Epic calls,
/// no credentials needed).</summary>
public sealed class EosP2PStreamTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private static EosP2PStream NewStream(Action? wake = null) => new("remote-user", "socket", wake ?? (() => { }));

    [Fact]
    public async Task LimitExceededRetriesWithoutLossAgainstAFakeSink()
    {
        var data = RandomNumberGenerator.GetBytes(8 * 1024 * 1024);
        var wakes = 0;
        var stream = NewStream(() => Interlocked.Increment(ref wakes));
        await stream.WriteAsync(data);
        wakes.Should().BeGreaterThan(0, "a queued write wakes the network thread");

        var sent = new MemoryStream();
        var calls = 0;
        var refused = 0;
        Result Sink(ReadOnlyMemory<byte> packet)
        {
            packet.Length.Should().BeInRange(1, PacketChunker.MaxPacketSize);
            if (++calls % 50 == 0) { refused++; return Result.LimitExceeded; } // the outgoing queue is full
            sent.Write(packet.Span);
            return Result.Success;
        }

        var ticks = 0;
        while (stream.SendPending(Sink) == SendOutcome.Blocked) ticks++;

        refused.Should().BeGreaterThan(0);
        ticks.Should().Be(refused, "each LimitExceeded waits for the next tick");
        sent.ToArray().AsSpan().SequenceEqual(data).Should().BeTrue("nothing is lost or repeated");
        stream.SendPending(Sink).Should().Be(SendOutcome.Drained);
    }

    [Fact]
    public async Task ReceivedPacketsAreReadInOrder()
    {
        var stream = NewStream();
        stream.Deliver([1, 2, 3]);
        stream.Deliver([4]);
        var block = new byte[8];
        var n = await stream.ReadAsync(block).AsTask().WaitAsync(Wait);
        block[..n].Should().Equal(1, 2, 3, 4);
    }

    [Fact]
    public async Task RemoteCloseEndsTheStreamAndFailsWrites()
    {
        var stream = NewStream();
        stream.Deliver([9]);
        stream.RemoteClosed(null);

        var block = new byte[4];
        (await stream.ReadAsync(block).AsTask().WaitAsync(Wait)).Should().Be(1);
        (await stream.ReadAsync(block).AsTask().WaitAsync(Wait)).Should().Be(0, "a closed link reads end of stream");
        var write = async () => await stream.WriteAsync(new byte[1]);
        await write.Should().ThrowAsync<IOException>();
    }

    [Fact]
    public async Task SendErrorFailsTheStream()
    {
        var stream = NewStream();
        await stream.WriteAsync(new byte[10]);
        stream.SendPending(_ => Result.NoConnection).Should().Be(SendOutcome.Failed);

        var read = async () => await stream.ReadAsync(new byte[4]).AsTask().WaitAsync(Wait);
        await read.Should().ThrowAsync<IOException>();
    }

    [Fact]
    public async Task DisposeAsksToCloseOnceTheQueueIsSent()
    {
        var stream = NewStream();
        await stream.WriteAsync(new byte[3000]);
        await stream.DisposeAsync();
        stream.CloseRequested.Should().BeTrue();

        var packets = 0;
        stream.SendPending(_ => { packets++; return Result.Success; }).Should().Be(SendOutcome.Drained);
        packets.Should().Be(3, "bytes written before the dispose still go out");
        var write = async () => await stream.WriteAsync(new byte[1]);
        await write.Should().ThrowAsync<ObjectDisposedException>();
    }
}
