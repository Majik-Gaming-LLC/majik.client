namespace Majik.Client.Online.Eos.Tests;

/// <summary>The opt-in rule (#124), checked without touching Epic.</summary>
public sealed class EosOptInTests
{
    [Fact]
    public void NotRequested_Skips_SayingHowToOptIn()
    {
        var reason = EosOptIn.SkipReason(requested: false, credentialsAvailable: true);
        reason.Should().Contain("MAJIK_EOS_TESTS=1").And.Contain("EOS_SDK_DIR");
    }

    [Fact]
    public void RequestedWithoutCredentials_Skips() =>
        EosOptIn.SkipReason(requested: true, credentialsAvailable: false).Should().Contain("credentials");

    [Fact]
    public void RequestedWithCredentials_Runs() =>
        EosOptIn.SkipReason(requested: true, credentialsAvailable: true).Should().BeNull();
}
