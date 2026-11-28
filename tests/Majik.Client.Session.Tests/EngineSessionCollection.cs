namespace Majik.Client.Session.Tests;

/// <summary>
/// Focused session tests. They share one collection that never runs alongside other tests:
/// the fault test watches process-wide unobserved-task exceptions, and the timing test should
/// not compete with the parallel full-game shards for CPU.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class EngineSessionCollection
{
    public const string Name = "EngineSession";
}
