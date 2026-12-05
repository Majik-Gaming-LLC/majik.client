namespace Majik.Client.Online.Eos.Tests;

/// <summary>Forgetting the device id (Settings > Forget my online id): the next sign-in is a new
/// Epic user. Ids are compared here and never printed. Burns one Epic user per run.</summary>
[Trait("Category", "Eos")]
[Collection(EosCollection.Name)]
public sealed class ForgetDeviceIdTests
{
    [EosFact]
    public async Task The_next_sign_in_after_forgetting_is_a_different_user()
    {
        var options = EosPair.Options("Forget", hideIp: false, freshDevice: false);
        string before;
        await using (var first = await EosRuntime.StartAsync(options, default)) before = first.LocalUserId;
        await using (var same = await EosRuntime.StartAsync(options, default))
            Assert.True(before == same.LocalUserId, "the device id keeps the same user until it is forgotten");

        await EosRuntime.ForgetDeviceIdAsync(options.CacheDirectory, default);

        await using var after = await EosRuntime.StartAsync(options, default);
        Assert.True(before != after.LocalUserId, "forgetting the device id makes the next sign-in a new user");
    }
}
