using FluxorViewer.Protocol;
using FluxorViewer.Server.Sessions;
using Microsoft.AspNetCore.SignalR.Client;

using static FluxorViewer.Server.Tests.Messages;

namespace FluxorViewer.Server.Tests;

// IN-3: Sessions are created, reconnect, disconnect and are cleared through the real ingest hub.
public class SessionLifecycleTests(Viewer viewer) : IClassFixture<Viewer>
{
    private static readonly DateTimeOffset StartedAt = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    private ReceivedSession Session(Guid sessionId) => viewer.Session(sessionId);

    [Fact]
    public async Task The_first_Snapshot_creates_a_connected_Session()
    {
        await using var connection = await viewer.ConnectAsync();
        var sessionId = Guid.Parse("3f2a0000-0000-0000-0000-000000000001");

        await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { AppName = "MyApp", Runtime = Runtime.WebAssembly, StartedAt = StartedAt }, Wait.CancellationToken);

        var session = Session(sessionId);
        Assert.Equal("MyApp", session.AppName);
        Assert.Equal(Runtime.WebAssembly, session.Runtime);
        Assert.Equal(new DateTimeOffset(2026, 11, 11, 10, 0, 0, TimeSpan.Zero), session.StartedAt);
        Assert.Equal("3f2a", session.ShortId);
        Assert.Equal(SessionStatus.Connected, session.Status);
    }

    [Fact]
    public async Task A_closed_connection_leaves_the_Session_disconnected_but_kept()
    {
        var sessionId = Guid.NewGuid();
        var connection = await viewer.ConnectAsync();
        await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId), Wait.CancellationToken);
        await connection.InvokeAsync("Actions", new[] { Increment(sessionId, 1) }, Wait.CancellationToken);

        await connection.DisposeAsync();

        await Wait.Until(() => Session(sessionId).Status == SessionStatus.Disconnected);
        Assert.Single(Session(sessionId).Actions);
    }

    [Fact]
    public async Task A_reconnect_reuses_the_Session_keeps_its_first_info_and_marks_it_connected()
    {
        var sessionId = Guid.NewGuid();
        var first = await viewer.ConnectAsync();
        await first.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { AppName = "MyApp" }, Wait.CancellationToken);
        await first.DisposeAsync();
        await Wait.Until(() => Session(sessionId).Status == SessionStatus.Disconnected);

        await using var second = await viewer.ConnectAsync();
        await second.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { AppName = "Renamed", Runtime = Runtime.WebAssembly }, Wait.CancellationToken);

        var session = Session(sessionId);
        Assert.Equal(SessionStatus.Connected, session.Status);
        Assert.Equal("MyApp", session.AppName);
        Assert.Equal(Runtime.Server, session.Runtime);
        Assert.Equal(sessionId, viewer.Registry.GetSession()!.SessionId);
    }

    [Fact]
    public async Task A_replaced_connection_neither_disconnects_the_Session_nor_adds_Actions()
    {
        var sessionId = Guid.NewGuid();
        var old = await viewer.ConnectAsync();
        await old.InvokeAsync("Snapshot", NewSnapshot(sessionId), Wait.CancellationToken);
        await using var current = await viewer.ConnectAsync();
        await current.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { LastSequence = 5 }, Wait.CancellationToken);

        await old.InvokeAsync("Actions", new[] { Increment(sessionId, 4) }, Wait.CancellationToken);
        Assert.Empty(Session(sessionId).Actions);

        // An ignored close has nothing to wait on, so the newer connection's next batch is the point to look from.
        await old.DisposeAsync();
        await current.InvokeAsync("Actions", new[] { Increment(sessionId, 6) }, Wait.CancellationToken);
        var session = Session(sessionId);
        Assert.Equal(SessionStatus.Connected, session.Status);
        Assert.Equal(current.ConnectionId, session.ConnectionId);
        Assert.Equal([6L], session.Actions.Select(a => a.Sequence));
    }

    [Fact]
    public async Task Clearing_a_disconnected_Session_removes_it_until_it_reconnects()
    {
        var sessionId = Guid.NewGuid();
        var connection = await viewer.ConnectAsync();
        await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId), Wait.CancellationToken);
        await connection.InvokeAsync("Actions", new[] { Increment(sessionId, 1) }, Wait.CancellationToken);
        await connection.DisposeAsync();
        await Wait.Until(() => Session(sessionId).Status == SessionStatus.Disconnected);

        viewer.Registry.Clear(sessionId);

        Assert.Null(viewer.Registry.GetSession());

        await using var again = await viewer.ConnectAsync();
        await again.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { LastSequence = 1 }, Wait.CancellationToken);

        var session = Session(sessionId);
        Assert.Empty(session.History);
        Assert.Equal(1, session.LastSequence);
    }

    [Fact]
    public async Task Clearing_a_connected_Session_keeps_its_current_state_and_goes_on_recording()
    {
        var sessionId = Guid.NewGuid();
        await using var connection = await viewer.ConnectAsync();
        var weather = new FeatureState("Weather", "App.WeatherState", """{"Loading":false}""");
        await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { Features = [Counter(0), weather] }, Wait.CancellationToken);
        await connection.InvokeAsync("Actions", new[] { Increment(sessionId, 1), Increment(sessionId, 2) }, Wait.CancellationToken);

        viewer.Registry.Clear(sessionId);

        var cleared = Session(sessionId);
        Assert.Equal(SessionStatus.Connected, cleared.Status);
        Assert.Empty(cleared.History);
        Assert.Equal(2, cleared.LastSequence);
        Assert.Equal("""{"Count":2}""", cleared.Current["Counter"].StateJson);
        Assert.Equal("""{"Loading":false}""", cleared.Current["Weather"].StateJson);

        await connection.InvokeAsync("Actions", new[] { Increment(sessionId, 3) }, Wait.CancellationToken);

        var next = Assert.Single(Session(sessionId).Actions);
        Assert.Equal(3, next.Sequence);
        Assert.Equal("""{"Count":2}""", next.Before["Counter"].StateJson);
    }

    [Fact]
    public async Task Clearing_an_unknown_Session_leaves_the_others_alone()
    {
        var sessionId = Guid.NewGuid();
        await using var connection = await viewer.ConnectAsync();
        await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId), Wait.CancellationToken);
        await connection.InvokeAsync("Actions", new[] { Increment(sessionId, 1) }, Wait.CancellationToken);

        viewer.Registry.Clear(Guid.NewGuid());

        Assert.Single(Session(sessionId).Actions);
    }

    [Fact]
    public async Task Many_Sessions_reporting_and_reconnecting_at_once_leave_the_newest_held_and_whole()
    {
        Guid[] racing = [.. Enumerable.Range(0, 10).Select(_ => Guid.NewGuid())];
        var sessions = new RacingSessions(viewer);

        await Task.WhenAll(racing.Select(sessions.ReportThenReconnect));

        // UI-15: whichever Session's first Snapshot came last is held, with all of its Actions; the rest were Replaced.
        var held = viewer.Registry.GetSession()!;
        Assert.Contains(held.SessionId, racing);
        Assert.Equal(SessionStatus.Connected, held.Status);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20], RacingSessions.Sequences(held));
        Assert.Equal(20, held.LastSequence);
        Assert.All(racing.Where(id => id != held.SessionId), id => Assert.Null(viewer.Registry.Find(id)));
    }

    /// <summary>Sessions reporting to one Viewer at the same time, each racing the others' reads and writes.</summary>
    private sealed class RacingSessions(Viewer viewer)
    {
        /// <summary>The Sequences of the Session's Actions, in order.</summary>
        public static long[] Sequences(ReceivedSession session) => [.. session.Actions.Select(action => action.Sequence)];

        /// <summary>Reports Actions 1–20, closes, and reconnects from where it was.</summary>
        public async Task ReportThenReconnect(Guid sessionId)
        {
            await using (var connection = await viewer.ConnectAsync())
            {
                await connection.InvokeAsync("Snapshot", NewSnapshot(sessionId), Wait.CancellationToken);
                await SendTenBatches(connection, sessionId);
            }

            var again = await viewer.ConnectAsync(); // left open: the Session stays connected for the assertions
            await again.InvokeAsync("Snapshot", NewSnapshot(sessionId) with { LastSequence = 20 }, Wait.CancellationToken);
        }

        /// <summary>
        /// Sends Actions 1–20 for <paramref name="sessionId"/> on <paramref name="connection"/> in batches of two, reading
        /// the Session between batches, so registry reads race the other Sessions' writes.
        /// </summary>
        private async Task SendTenBatches(HubConnection connection, Guid sessionId)
        {
            for (var sequence = 1; sequence <= 20; sequence += 2)
            {
                await connection.InvokeAsync("Actions", new[] { Increment(sessionId, sequence), Increment(sessionId, sequence + 1) }, Wait.CancellationToken);
                _ = viewer.Registry.GetSession();
            }
        }
    }
}
