using Majik.Client.Ui.Online;

namespace Majik.Client.Ui.Tests;

public sealed class ForgetOnlineIdTests
{
    private static string NewCache()
    {
        var dir = Path.Combine(Path.GetTempPath(), "majik-forget-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "cache.bin"), "x");
        return dir;
    }

    [Fact]
    public async Task Forgets_the_id_with_Epic_then_deletes_the_cache_and_says_so()
    {
        var cache = NewCache();
        var steps = new List<string>();
        var line = await ForgetOnlineId.RunAsync(
            () => { steps.Add("release"); return Task.CompletedTask; },
            _ => { steps.Add("delete-id:" + Directory.Exists(cache)); return Task.CompletedTask; },
            cache, CancellationToken.None);
        Assert.Equal(["release", "delete-id:True"], steps);
        Assert.False(Directory.Exists(cache));
        Assert.Equal(OnlineCopy.OnlineIdForgotten, line);
    }

    [Fact]
    public async Task Keeps_the_cache_and_says_it_failed_when_Epic_refuses()
    {
        var cache = NewCache();
        try
        {
            var line = await ForgetOnlineId.RunAsync(() => Task.CompletedTask,
                _ => throw new InvalidOperationException("refused"), cache, CancellationToken.None);
            Assert.True(Directory.Exists(cache));
            Assert.Equal(OnlineCopy.OnlineIdNotForgotten, line);
        }
        finally { Directory.Delete(cache, true); }
    }

    [Fact]
    public async Task A_cache_folder_that_is_not_there_is_fine()
    {
        var cache = Path.Combine(Path.GetTempPath(), "majik-forget-none-" + Guid.NewGuid().ToString("N"));
        var line = await ForgetOnlineId.RunAsync(() => Task.CompletedTask, _ => Task.CompletedTask, cache, CancellationToken.None);
        Assert.Equal(OnlineCopy.OnlineIdForgotten, line);
    }

    [Fact]
    public async Task Cancelling_is_a_failure_line_not_an_exception()
    {
        var cache = NewCache();
        try
        {
            using var cts = new CancellationTokenSource();
            var line = await ForgetOnlineId.RunAsync(() => Task.CompletedTask,
                ct => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; }, cache, cts.Token);
            Assert.Equal(OnlineCopy.OnlineIdNotForgotten, line);
            Assert.True(Directory.Exists(cache));
        }
        finally { Directory.Delete(cache, true); }
    }
}
