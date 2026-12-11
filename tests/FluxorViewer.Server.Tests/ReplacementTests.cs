using FluxorViewer.Server.Sessions;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using static FluxorViewer.Server.Tests.Messages;

namespace FluxorViewer.Server.Tests;

// UI-15: the Viewer holds only the newest Session; a Snapshot from a Session it hasn't seen Replaces it, and a replaced
// Session is ignored until the Viewer restarts (ADR 0006).
public class ReplacementTests
{
    private readonly SessionRegistry registry = new(NullLogger<SessionRegistry>.Instance, TimeProvider.System, SessionLimits.Default);
    private readonly List<SessionChange> changes = [];

    private Guid Start(string connectionId, string appName = "TestApp")
    {
        var sessionId = Guid.NewGuid();
        registry.SnapshotReceived(connectionId, NewSnapshot(sessionId) with { AppName = appName });
        return sessionId;
    }

    private Guid? Held => registry.GetSession()?.SessionId;

    [Fact]
    public void A_Snapshot_from_a_new_Session_replaces_the_connected_Session_the_Viewer_holds()
    {
        var old = Start("old");

        var newest = Start("new");

        Assert.Equal(newest, Held);
        Assert.Null(registry.Find(old));
    }

    [Fact]
    public void A_Snapshot_from_a_new_Session_replaces_a_disconnected_Session_of_another_Host_app()
    {
        var old = Start("old", appName: "Shop");
        registry.ConnectionClosed("old");

        var newest = Start("new", appName: "Admin");

        Assert.Equal(newest, Held);
        Assert.Equal("Admin", registry.GetSession()!.AppName);
        Assert.Null(registry.Find(old));
    }

    [Fact]
    public void The_newest_Session_stays_after_it_disconnects_shown_as_disconnected()
    {
        var sessionId = Start("c1");
        registry.ActionsReceived("c1", Increments(sessionId, 1, 2));

        registry.ConnectionClosed("c1");

        var session = registry.GetSession()!;
        Assert.Equal(sessionId, session.SessionId);
        Assert.Equal(SessionStatus.Disconnected, session.Status);
        Assert.Equal([1L, 2L], session.Actions.Select(a => a.Sequence));
    }

    [Fact]
    public void The_newest_Session_reconnecting_is_not_a_Replace()
    {
        var sessionId = Start("first");
        registry.ConnectionClosed("first");

        registry.SnapshotReceived("second", NewSnapshot(sessionId));

        Assert.Equal(SessionStatus.Connected, registry.GetSession()!.Status);
        Assert.Equal(sessionId, Held);
    }

    [Fact]
    public void A_replaced_Session_reconnecting_with_a_Snapshot_is_discarded_and_the_Viewer_does_not_switch_back()
    {
        var old = Start("old");
        var newest = Start("new");
        registry.ConnectionClosed("old");

        registry.SnapshotReceived("old-again", SnapshotAfter(old, 3));

        Assert.Equal(newest, Held);
        Assert.Null(registry.Find(old));
    }

    [Fact]
    public void A_replaced_Session_still_connected_has_its_Snapshots_and_Actions_discarded()
    {
        var old = Start("old");
        var newest = Start("new");

        registry.SnapshotReceived("old", SnapshotAfter(old, 1));
        registry.ActionsReceived("old", Increments(old, 2, 3));

        Assert.Equal(newest, Held);
        Assert.Empty(registry.GetSession()!.History);
    }

    [Fact]
    public void A_replaced_Session_closing_its_connection_leaves_the_newest_connected()
    {
        Start("old");
        Start("new");

        registry.ConnectionClosed("old");

        Assert.Equal(SessionStatus.Connected, registry.GetSession()!.Status);
    }

    [Fact]
    public void A_Replace_raises_SessionReplaced_for_the_old_Session_then_SessionAdded_for_the_new()
    {
        var old = Start("old");
        registry.Changed += changes.Add;
        var newest = Guid.NewGuid();

        registry.SnapshotReceived("new", NewSnapshot(newest));

        Assert.Equal([new SessionReplaced(old), new SessionAdded(newest)], changes);
    }

    [Fact]
    public void Messages_from_a_replaced_Session_raise_nothing()
    {
        var old = Start("old");
        Start("new");
        registry.Changed += changes.Add;

        registry.ActionsReceived("old", Increments(old, 1, 2));
        registry.SnapshotReceived("old-again", SnapshotAfter(old, 2));
        registry.ActionsReceived("old-again", Increments(old, 3, 3));
        registry.ConnectionClosed("old");
        registry.ConnectionClosed("old-again");

        Assert.Empty(changes);
    }

    [Fact]
    public void Clearing_the_disconnected_newest_Session_leaves_the_Viewer_holding_none()
    {
        var sessionId = Start("c1");
        registry.ConnectionClosed("c1");

        registry.Clear(sessionId);

        Assert.Null(registry.GetSession());
    }

    [Fact]
    public void Clearing_a_replaced_Session_leaves_the_newest_alone()
    {
        var old = Start("old");
        var newest = Start("new");
        registry.ActionsReceived("new", Increments(newest, 1, 1));

        registry.Clear(old);

        Assert.Single(registry.GetSession()!.Actions);
    }
}

// UI-15 through the real hub: a replaced Session's messages are accepted and discarded, never rejected, so the Host
// app's middleware logs nothing and keeps reporting.
public class HubReplacementTests(Viewer viewer) : IClassFixture<Viewer>
{
    [Fact]
    public async Task A_replaced_Session_is_accepted_and_ignored_on_its_old_and_a_new_connection()
    {
        var old = Guid.NewGuid();
        var newest = Guid.NewGuid();
        await using var oldConnection = await viewer.ConnectAsync();
        await oldConnection.InvokeAsync("Snapshot", NewSnapshot(old), Wait.CancellationToken);
        await using var newConnection = await viewer.ConnectAsync();
        await newConnection.InvokeAsync("Snapshot", NewSnapshot(newest), Wait.CancellationToken);
        await using var reconnected = await viewer.ConnectAsync();

        await oldConnection.InvokeAsync("Actions", Increments(old, 1, 2), Wait.CancellationToken);
        await reconnected.InvokeAsync("Snapshot", SnapshotAfter(old, 2), Wait.CancellationToken);
        await reconnected.InvokeAsync("Actions", Increments(old, 3, 3), Wait.CancellationToken);

        var held = viewer.Registry.GetSession()!;
        Assert.Equal(newest, held.SessionId);
        Assert.Empty(held.History);
        Assert.Empty(viewer.IngestLogs(LogLevel.Warning));
        Assert.Empty(viewer.IngestLogs(LogLevel.Debug));
    }
}
