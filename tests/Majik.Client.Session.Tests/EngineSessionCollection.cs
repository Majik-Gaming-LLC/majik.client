namespace Majik.Client.Session.Tests;

/// <summary>
/// Session tests start real engine games. They share one collection so they run one at a time:
/// the engine keeps some process-wide state (<c>GameFacade.OnEventHandlerError</c>, registry
/// fallbacks), and the fault test watches process-wide unobserved-task exceptions.
/// </summary>
[CollectionDefinition(Name)]
public sealed class EngineSessionCollection
{
    public const string Name = "EngineSession";
}
