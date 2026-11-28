namespace Majik.Client.Presentation.Tests;

// Placeholder so the project has one test while Task 4 (presentation layer) is pending.
// Delete when the first real presentation test lands.
public class ScaffoldTests
{
    [Fact]
    public void PresentationAssembly_Loads()
    {
        typeof(Majik.Client.Presentation.AssemblyMarker).Assembly.GetName().Name
            .Should().Be("Majik.Client.Presentation");
    }
}
