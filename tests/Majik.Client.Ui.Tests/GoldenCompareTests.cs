using System.Text.Json;
using Majik.Client.Ui.Imaging;

namespace Majik.Client.Ui.Tests;

/// <summary>The visual check's golden compare (<c>tools/VisualCheck golden</c> and the report made from it).</summary>
public sealed class GoldenCompareTests : IDisposable
{
    private readonly string _art = Directory.CreateTempSubdirectory("majik-golden-").FullName;

    private string Baseline => Path.Combine(_art, "baseline");

    public void Dispose() => Directory.Delete(_art, true);

    private void Image(string root, string size, string scene)
    {
        var image = new RgbaImage(4, 4);
        image.Fill(0, 0, 4, 4, (10, 20, 30, 255));
        Png.Save(image, Path.Combine(_art, root, size, scene + ".png"));
    }

    /// <summary>A scene with a baseline and a capture at one size.</summary>
    private void Matching(string size, string scene)
    {
        Image("baseline", size, scene);
        Image(Path.Combine("golden", "actual"), size, scene);
    }

    private int Compare(params string[] more) => VisualCheck.Program.Main(
        ["golden", "--baseline", Baseline, "--actual", Path.Combine(_art, "golden", "actual"), "--out", Path.Combine(_art, "golden"), .. more]);

    private List<string> Results(string status) =>
        JsonSerializer.Deserialize<List<VisualCheck.Program.GoldenResult>>(File.ReadAllText(Path.Combine(_art, "golden", "golden.json")))!
            .Where(r => r.Status == status).Select(r => $"{r.Size}/{r.Scene}").ToList();

    [Fact]
    public void A_baseline_of_a_captured_size_with_no_capture_fails_the_compare_and_the_report()
    {
        Matching("1280x720", "05-board");
        Image("baseline", "1280x720", "45k-gone");

        Compare().Should().Be(1);
        Results("missing").Should().Equal("1280x720/45k-gone");
        VisualCheck.Program.Main(["package", "--artifacts", _art]).Should().Be(1);
        File.ReadAllText(Path.Combine(_art, "report.json")).Should().Contain("1280x720/45k-gone");
    }

    [Fact]
    public void Baselines_of_a_size_the_run_did_not_capture_are_not_missing()
    {
        Matching("1280x720", "05-board");
        Image("baseline", "1440x900", "05-board");
        Image("baseline", "scenarios", "burn-mulligan");

        Compare().Should().Be(0);
        Results("missing").Should().BeEmpty();
    }

    [Fact]
    public void A_filtered_run_does_not_look_for_the_scenes_it_left_out()
    {
        Matching("1280x720", "05-board");
        Image("baseline", "1280x720", "45k-gone");

        Compare("--filtered").Should().Be(0);
    }
}
