using System.Reflection;
using System.Security.Cryptography;
using System.Text;

namespace Majik.Client.Session.Online;

/// <summary>
/// What two clients must share to play: the client build and the exact engine, rules and card
/// pool. Builds are deterministic, so an assembly's module version id changes exactly when its
/// code or embedded resources (the card pool, the card definitions) change.
/// </summary>
public static class BuildIdentity
{
    /// <summary>The client's informational version (the SDK appends "+commit").</summary>
    public static string BuildId { get; } =
        typeof(BuildIdentity).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? typeof(BuildIdentity).Assembly.GetName().Version?.ToString() ?? "unknown";

    /// <summary>A fingerprint of the engine, its API, the bot and this session layer (first 16
    /// hex characters of a SHA-256 over their module version ids).</summary>
    public static string CardPool { get; } = Fingerprint(
        typeof(Majik.Core.Api.Dtos.GameStateDto).Assembly,
        typeof(Majik.Core.CardData.EmbeddedCardRepository).Assembly,
        typeof(Majik.Bot.BotPlayerAgent).Assembly,
        typeof(BuildIdentity).Assembly);

    /// <summary>"0.1.0+9bb879a" from "0.1.0+9bb879afd6f7...": for messages.</summary>
    public static string Short(string buildId)
    {
        var plus = buildId.IndexOf('+');
        return plus < 0 || buildId.Length <= plus + 8 ? buildId : buildId[..(plus + 8)];
    }

    private static string Fingerprint(params Assembly[] assemblies)
    {
        var ids = string.Join("|", assemblies.Distinct().Select(a => a.ManifestModule.ModuleVersionId.ToString("N")));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ids)))[..16].ToLowerInvariant();
    }
}
