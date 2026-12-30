using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using PhoneBox.Agent;
using Xunit;

public sealed class PhonePageRuleTests : IDisposable
{
    private const long Now = 1_800_000_000_000;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"phonebox-phone-page-{Guid.NewGuid():N}");
    private long _ticks = 1_000_000;
    private PhonePageReport[] _pages = [];

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    private static PageConfig[] SamplePages =>
    [
        new() { Id = "home", Title = "Home", Enabled = true },
        new() { Id = "music", Title = "Music Visualizer", Enabled = true, KeepAwake = true },
        new() { Id = "focus", Title = "Focus", Enabled = true },
    ];

    [Fact]
    public void TriggerIsRegisteredAndDoesNotWait()
    {
        Assert.Contains("phone-page", RuleConfig.Triggers);
        Assert.Equal(0, RuleEngine.SustainSec(new RuleConfig { When = "phone-page" }));
    }

    [Theory]
    [InlineData("music", "", true)]
    [InlineData("music", "music", true)]
    [InlineData("music", "MUSIC", true)]
    [InlineData("music", "Visualizer", true)]
    [InlineData("music", "focus|music", true)]
    [InlineData("home", "music|focus", false)]
    public void PhonePageMatchesIdTitleOrPipeList(string reportedId, string match, bool expected)
    {
        var names = match.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var reports = new[] { new PhonePageReport("dev1", reportedId, null, Now) };
        var (holds, detail) = RuleEngine.PhonePage(reports, names, SamplePages, Now);
        Assert.Equal(expected, holds);
        if (expected) Assert.StartsWith("page ", detail);
        else Assert.Equal("", detail);
    }

    [Fact]
    public void StaleOrMissingPageReportNeverHolds()
    {
        var fresh = new[] { new PhonePageReport("dev1", "music", "Music", Now - (RuleEngine.PhoneReportFreshMs - 1)) };
        var stale = new[] { new PhonePageReport("dev1", "music", "Music", Now - RuleEngine.PhoneReportFreshMs) };
        Assert.True(RuleEngine.PhonePage(fresh, ["music"], SamplePages, Now).Holds);
        Assert.False(RuleEngine.PhonePage(stale, ["music"], SamplePages, Now).Holds);
        Assert.False(RuleEngine.PhonePage([], ["music"], SamplePages, Now).Holds);
    }

    [Fact]
    public void PhonePageEndpointIsAllowedOverLanAndBlockedInBrowserPanel()
    {
        Assert.True(Lan.AllowedOverLan(new PathString("/api/phone/page")));
        Assert.False(BrowserPanel.AllowedForBrowser(new PathString("/api/phone/page")));
    }

    [Fact]
    public void KeepAwakeNormalizesAndProjectsToForPanel()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, $"config-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "pages": [
                { "id": "home", "title": "Home", "keepAwake": false, "widgets": [] },
                { "id": "music", "title": "Music", "keepAwake": true, "widgets": [] }
              ]
            }
            """);
        var store = new ConfigStore(path);
        var cfg = store.Get();
        Assert.Null(cfg.Pages[0].KeepAwake);
        Assert.True(cfg.Pages[1].KeepAwake);

        var json = JsonSerializer.Serialize(cfg.ToPublic(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        var pages = doc.RootElement.GetProperty("pages");
        Assert.Equal(JsonValueKind.Null, pages[0].GetProperty("keepAwake").ValueKind);
        Assert.True(pages[1].GetProperty("keepAwake").GetBoolean());
    }

    [Fact]
    public void NegatedPhonePageBlocksNightRuleOnExcludedPage()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, $"config-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {
              "pages": [
                { "id": "home", "title": "Home", "widgets": [] },
                { "id": "music", "title": "Music", "widgets": [] }
              ],
              "rules": [
                {
                  "id": "afk",
                  "when": "all",
                  "then": "night",
                  "conditions": [
                    { "when": "always" },
                    { "when": "phone-page", "match": "music", "not": true }
                  ]
                }
              ]
            }
            """);
        var cfg = new ConfigStore(path);
        using var push = new PushStore(NullLogger<PushStore>.Instance, Path.Combine(_dir, $"push-{Guid.NewGuid():N}.json"));
        var engine = new RuleEngine(cfg, push,
            new SessionMonitor(NullLogger<SessionMonitor>.Instance), new MediaMonitor(NullLogger<MediaMonitor>.Instance),
            new SystemMonitor(NullLogger<SystemMonitor>.Instance), new PrivacyMonitor(NullLogger<PrivacyMonitor>.Instance),
            new CalendarMonitor(cfg, NullLogger<CalendarMonitor>.Instance), new ObsMonitor(cfg, NullLogger<ObsMonitor>.Instance),
            new QuotaMonitor(NullLogger<QuotaMonitor>.Instance), new GitHubMonitor(NullLogger<GitHubMonitor>.Instance),
            new BatteryMonitor(NullLogger<BatteryMonitor>.Instance), new PingMonitor(), new AudioControl(),
            NullLogger<RuleEngine>.Instance);
        engine.Ticks = () => _ticks;
        engine.PhonePages = () => _pages;

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        _pages = [new PhonePageReport("dev1", "music", "Music", now)];
        engine.Evaluate();
        Assert.DoesNotContain("afk", engine.Active());

        _pages = [new PhonePageReport("dev1", "home", "Home", now)];
        engine.Evaluate();
        Assert.Contains("afk", engine.Active());

        // Switching back to music ends the rule after ReleaseSec.
        _pages = [new PhonePageReport("dev1", "music", "Music", now)];
        engine.Evaluate();
        _ticks += RuleEngine.ReleaseSec * 1000L;
        engine.Evaluate();
        Assert.DoesNotContain("afk", engine.Active());
    }
}
