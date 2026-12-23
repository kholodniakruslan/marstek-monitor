using System.Reflection;

namespace Marstek.Monitor.Tests;

public class ArchitectureTests
{
    [Fact] // T24
    public void Core_references_no_ui_or_database_assembly()
    {
        var core = typeof(Marstek.Monitor.Core.Model.StationSnapshot).Assembly;
        var names = core.GetReferencedAssemblies().Select(a => a.Name ?? "").ToList();
        Assert.DoesNotContain(names, n => n.StartsWith("Avalonia") || n.Contains("Sqlite") || n.StartsWith("ScottPlot"));
    }

    [Fact]
    public void Storage_does_not_reference_the_ui()
    {
        var storage = typeof(Marstek.Monitor.Storage.SampleStore).Assembly;
        Assert.DoesNotContain(storage.GetReferencedAssemblies(), a => (a.Name ?? "").StartsWith("Avalonia"));
    }
}
