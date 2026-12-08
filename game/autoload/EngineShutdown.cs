using Godot;

namespace Majik.Client.Game.Autoload;

/// <summary>
/// How the client lets go of Godot objects at quit (#200). Every C# wrapper of a ref-counted Godot
/// object (a texture, an image, a style box, a shader) holds a native reference until it is
/// disposed or finalized. When the engine shuts down it disposes the wrappers still reachable (the
/// texture caches need nothing here) but cannot see one that is already garbage: that finalizer
/// then runs against a torn-down engine, prints "Leaked unsafe reference" and can crash the
/// process. So at quit every node is freed while the engine is up and every pending finalizer runs
/// before it goes down. <see cref="SessionHost.Quit"/> is the only caller.
/// </summary>
internal static class EngineShutdown
{
    /// <summary>Free every node but <paramref name="host"/> and the root: the screen, the pip
    /// viewports and the host's own children. Call with none of their code on the stack.</summary>
    public static void FreeNodes(Window root, Node host)
    {
        foreach (var node in root.GetChildren())
            if (node != host) node.Free();
        foreach (var node in host.GetChildren()) node.Free();
    }

    /// <summary>Finalize everything that is garbage now, while the engine can still take the release.</summary>
    public static void RunFinalizers()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    // The check (scripted runs). Left to chance, a leftover wrapper is usually finalized in time and
    // only now and then crashes. So the finalizer thread is held from here until the process is
    // gone, and the host collects everything once more as it leaves the tree: a wrapper still
    // waiting for a finalizer then is certain to outlive the engine, which names it ("Leaked unsafe
    // reference"). tools/visual-check.ps1 and ShutdownScenarios fail on that line. Only the young
    // generation is collected to start the hold, so garbage older than that is still caught if
    // RunFinalizers ever misses it.
    public static void HoldFinalizers()
    {
        var held = new ManualResetEventSlim(); // not disposed: the held finalizer still has it
        Hold.Drop(held);
        GC.Collect(0);
        if (held.Wait(TimeSpan.FromSeconds(5))) GD.Print("[shutdown] checking for resources left to a finalizer");
        else GD.PushWarning("[shutdown] the finalizer thread was not held; leftovers may go unreported");
    }

    private sealed class Hold
    {
        private readonly ManualResetEventSlim _held;

        private Hold(ManualResetEventSlim held) => _held = held;

        // Not inlined, so nothing keeps the object alive past this call.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public static void Drop(ManualResetEventSlim held) => _ = new Hold(held);

        ~Hold()
        {
            _held.Set();
            Thread.Sleep(TimeSpan.FromSeconds(30)); // longer than any shutdown; process exit does not wait for it
        }
    }
}
