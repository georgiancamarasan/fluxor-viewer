using Bunit;
using FluxorViewer.Protocol;
using FluxorViewer.Server.Components.Pages;
using FluxorViewer.Server.Sessions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using static FluxorViewer.Server.Tests.Messages;
using static FluxorViewer.Server.Tests.SessionIds;
using static FluxorViewer.Server.Tests.SessionToolbar;

namespace FluxorViewer.Server.Tests;

// UI-16: the Session label ends with the Session start, as the Host app sent it, in the Viewer's local time (UTC+2 here).
public class SessionStartPageTests : BunitContext
{
    private readonly SessionRegistry registry = new(NullLogger<SessionRegistry>.Instance, TimeProvider.System, SessionLimits.Default);

    public SessionStartPageTests()
    {
        Services.AddSingleton(registry);
        Services.AddSingleton<TimeProvider>(new FixedZoneTime());
        JSInterop.SetupPageModules();
    }

    private static Snapshot SnapshotStartedAt(Guid sessionId, DateTimeOffset sessionStart) => NewSnapshot(sessionId) with { StartedAt = sessionStart };

    private static DateTimeOffset At(int hour, int minute, int second = 0) => new(2026, 12, 11, hour, minute, second, TimeSpan.Zero);

    private static string SessionStart(IRenderedComponent<Home> page) => page.Find("[data-test=session-start]").TextContent.Trim();

    [Fact]
    public void The_Session_label_ends_with_the_Session_start_in_local_time()
    {
        registry.SnapshotReceived("c1", SnapshotStartedAt(Id("a1b2"), At(12, 32, 5)));

        var page = Render<Home>();

        Assert.Equal("TestApp · Server · a1b2 · started 14:32", SessionLabel(page));
    }

    [Fact]
    public void Hovering_the_Session_start_shows_it_in_full()
    {
        registry.SnapshotReceived("c1", SnapshotStartedAt(Id("a1b2"), At(12, 32, 5)));

        var page = Render<Home>();

        var start = page.Find("[data-test=session-start]");
        Assert.Equal("14:32", start.TextContent.Trim());
        Assert.Equal("2026-12-11 14:32:05 +02:00", start.GetAttribute("title"));
    }

    [Fact]
    public void A_new_Session_replacing_the_one_held_shows_its_own_start()
    {
        registry.SnapshotReceived("c1", SnapshotStartedAt(Id("aaaa"), At(12, 32)));
        var page = Render<Home>();

        registry.SnapshotReceived("c2", SnapshotStartedAt(Id("bbbb"), At(13, 5)));

        page.WaitForAssertion(() => Assert.Equal("TestApp · Server · bbbb · started 15:05", SessionLabel(page)));
    }

    [Fact]
    public void Reconnecting_keeps_the_Session_start_first_received()
    {
        registry.SnapshotReceived("c1", SnapshotStartedAt(Id("aaaa"), At(12, 32)));
        registry.ConnectionClosed("c1");
        var page = Render<Home>();

        registry.SnapshotReceived("c2", SnapshotStartedAt(Id("aaaa"), At(12, 50)));

        page.WaitForAssertion(() => Assert.Equal("connected", page.Find("[data-test=status-dot]").GetAttribute("data-status")));
        Assert.Equal("14:32", SessionStart(page));
    }

    [Fact]
    public void Clearing_a_connected_Session_keeps_its_start()
    {
        registry.SnapshotReceived("c1", SnapshotStartedAt(Id("aaaa"), At(12, 32)));
        registry.ActionsReceived("c1", [new ActionRecorded(Id("aaaa"), 1, At(12, 40), "App.Increment", "{}", [])]);
        var page = Render<Home>();

        registry.Clear(Id("aaaa"));

        page.WaitForAssertion(() => Assert.NotNull(page.Find("[data-test=no-actions]")));
        Assert.Equal("14:32", SessionStart(page));
    }
}
