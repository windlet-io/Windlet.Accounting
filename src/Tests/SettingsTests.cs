using System.Text.Json;
using Adapter;
using NUnit.Framework;

namespace Tests;

// The event store is shared with DotQuant and Sudio: an account's stream is WindletAccounting-*, the prefix the Windlet
// projector reads (Windlet*), never DotQuant's own Accounting-* category.
[TestFixture]
public class SettingsTests
{
    private const string Category = "WindletAccounting";

    [Test]
    public void The_Default_Category_Is_Windlets_Own() =>
        Assert.That(new Settings().EventCategory, Is.EqualTo(Category));

    [Test]
    public void The_Shipped_Settings_Name_The_Same_Category()
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Host", "appsettings.json"))) dir = dir.Parent;
        Assert.That(dir, Is.Not.Null, "src/Host/appsettings.json was not found above the test directory");

        using var shipped = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "Host", "appsettings.json")));
        Assert.That(shipped.RootElement.GetProperty("EVENT_CATEGORY").GetString(), Is.EqualTo(Category));
    }
}
