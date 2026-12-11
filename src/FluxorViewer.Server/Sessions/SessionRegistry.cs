using FluxorViewer.Protocol;

namespace FluxorViewer.Server.Sessions;

/// <summary>
/// The one Session the Viewer holds, the newest, with its status and History, kept in memory (ADR 0006). A Snapshot from
/// a Session it hasn't seen Replaces it; a replaced Session is ignored until the Viewer restarts.
/// </summary>
/// <remarks>
/// One lock guards everything: hub calls from many Sessions, closes and Clears are serialised, and readers get copies.
/// <see cref="Changed"/> is raised after the lock is released.
/// </remarks>
public sealed class SessionRegistry(ILogger<SessionRegistry> logger, TimeProvider time, SessionLimits limits) : ISessionRegistry
{
    private readonly Lock gate = new();
    private readonly HashSet<Guid> replaced = [];
    private KnownSession? held;

    /// <summary>
    /// Raised at most once per kind of change per call, after the change is made and outside the lock, synchronously on
    /// the calling thread (a hub invocation or a Clear). Handlers must not block and must marshal to their own context
    /// (in Blazor, <c>InvokeAsync</c>). A handler that throws is logged and doesn't affect ingestion or other handlers.
    /// </summary>
    public event Action<SessionChange>? Changed;

    /// <inheritdoc/>
    /// <remarks>
    /// A Snapshot from a Session the Viewer hasn't seen Replaces the one it holds, connected or not, raising
    /// <see cref="SessionReplaced"/> before <see cref="SessionAdded"/>. A replaced Session's Snapshot is discarded.
    /// A Snapshot older than what the Session already sent breaks ADR 0005; it's still taken, as a Resync with no lost
    /// count, and logged at Warning once per Session.
    /// </remarks>
    public void SnapshotReceived(string connectionId, Snapshot snapshot)
    {
        List<SessionChange> changes = [];
        lock (gate)
        {
            // ADR 0006: accepted and discarded, not rejected, so the Host app logs nothing on an ordinary reload.
            if (replaced.Contains(snapshot.SessionId))
                return;
            var session = held is { } same && same.SessionId == snapshot.SessionId
                ? Resume(same, changes)
                : HoldNew(snapshot, changes);
            Take(session, snapshot, connectionId, changes);
        }
        foreach (var change in changes)
            Raise(change);
    }

    /// <inheritdoc/>
    public void ActionsReceived(string connectionId, IReadOnlyList<ActionRecorded> actions)
    {
        SessionChange? change = null;
        lock (gate)
        {
            // Actions from a connection the Session has moved away from are already covered by the newer Snapshot, and
            // a replaced Session's are discarded.
            if (ReportedBy(connectionId) is not { } session)
                return;
            var appended = actions.Count(session.Record);
            if (appended > 0)
                change = new EntriesAppended(session.SessionId, appended);
        }
        Raise(change);
    }

    /// <inheritdoc/>
    /// <remarks>The Session stays, disconnected, until it's Cleared or Replaced.</remarks>
    public void ConnectionClosed(string connectionId)
    {
        SessionChange? change = null;
        lock (gate)
        {
            // A late close from a replaced connection, or from a replaced Session, leaves the held Session as it is.
            if (ReportedBy(connectionId) is not { } session)
                return;
            session.Disconnect();
            change = new SessionStatusChanged(session.SessionId, SessionStatus.Disconnected);
        }
        Raise(change);
    }

    /// <summary>
    /// Discards a Session's History. A disconnected Session is removed, leaving the Viewer holding none; a connected one
    /// keeps its current Feature states and last Sequence as its new starting point and goes on recording. A Session the
    /// Viewer doesn't hold is ignored.
    /// </summary>
    public void Clear(Guid sessionId)
    {
        lock (gate)
        {
            if (held?.SessionId != sessionId)
                return;
            if (held.IsDisconnected)
                held = null;
            else
                held.ClearHistory();
        }
        Raise(new SessionCleared(sessionId));
    }

    /// <summary>A copy of the Session the Viewer holds, safe to read while ingestion continues; null while it holds none.</summary>
    public ReceivedSession? GetSession()
    {
        lock (gate)
            return held?.ToView();
    }

    /// <summary>
    /// Holds a new Session for the Snapshot in place of the one held, which is remembered as replaced; logged at Debug.
    /// </summary>
    /// <remarks>Adds the changes to raise: the old Session replaced, if there was one, then the new one added.</remarks>
    /// <returns>The new Session, now held.</returns>
    private KnownSession HoldNew(Snapshot snapshot, List<SessionChange> changes)
    {
        if (held is { } old)
        {
            replaced.Add(old.SessionId);
            logger.LogDebug("Session {SessionId} replaced Session {Replaced}.", snapshot.SessionId, old.SessionId);
            changes.Add(new SessionReplaced(old.SessionId));
        }
        held = new KnownSession(snapshot, limits.History);
        changes.Add(new SessionAdded(snapshot.SessionId));
        return held;
    }

    /// <summary>The held Session, reporting again; if it was disconnected, adds the change to connected.</summary>
    private static KnownSession Resume(KnownSession session, List<SessionChange> changes)
    {
        if (session.IsDisconnected)
            changes.Add(new SessionStatusChanged(session.SessionId, SessionStatus.Connected));
        return session;
    }

    /// <summary>
    /// Has <paramref name="session"/> take the Snapshot on <paramref name="connectionId"/>, adding the change if it
    /// appended a Resync and warning if it's older than what the Session already sent.
    /// </summary>
    private void Take(KnownSession session, Snapshot snapshot, string connectionId, List<SessionChange> changes)
    {
        var taken = session.Take(snapshot, connectionId, time.GetLocalNow());
        if (taken.ResyncAppended)
            changes.Add(new EntriesAppended(session.SessionId, 1));
        if (taken.FirstOlderThan is { } received)
            WarnOlderSnapshot(snapshot, received);
    }

    /// <summary>The held Session, if <paramref name="connectionId"/> is its current connection.</summary>
    private KnownSession? ReportedBy(string connectionId) =>
        held is { } session && session.ConnectionId == connectionId ? session : null;

    private void WarnOlderSnapshot(Snapshot snapshot, long received) =>
        logger.LogWarning(
            "Session {SessionId} sent a Snapshot at Sequence {LastSequence}, older than the {Received} already received; recorded as a Resync.",
            snapshot.SessionId, snapshot.LastSequence, received);

    private void Raise(SessionChange? change)
    {
        if (change is null || Changed is not { } handlers)
            return;
        foreach (var handler in handlers.GetInvocationList().Cast<Action<SessionChange>>())
        {
            try
            {
                handler(change);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "A {Change} handler threw; ingestion continues.", change.GetType().Name);
            }
        }
    }
}
