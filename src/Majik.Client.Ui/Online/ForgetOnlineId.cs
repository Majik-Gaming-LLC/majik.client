namespace Majik.Client.Ui.Online;

/// <summary>
/// Settings > Forget my online id: stop using the online service, have Epic delete this
/// computer's device id (the id lives in Epic's per-user store, not in the cache folder), then
/// delete the cache folder. Returns the one plain line to show. When Epic's deletion fails
/// nothing else is touched (the id still exists), and no exception escapes.
/// </summary>
public static class ForgetOnlineId
{
    public static async Task<string> RunAsync(Func<Task> release, Func<CancellationToken, Task> deleteDeviceId,
        string cacheDirectory, CancellationToken ct)
    {
        try
        {
            await release().ConfigureAwait(false);
            await deleteDeviceId(ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            // The message could name an id or a path; the line below is all the player needs.
            return OnlineCopy.OnlineIdNotForgotten;
        }
        try
        {
            if (Directory.Exists(cacheDirectory)) Directory.Delete(cacheDirectory, recursive: true);
        }
        catch (Exception)
        {
            return OnlineCopy.OnlineIdCacheLeft;
        }
        return OnlineCopy.OnlineIdForgotten;
    }
}
