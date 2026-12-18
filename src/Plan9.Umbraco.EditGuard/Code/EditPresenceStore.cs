using System.Collections.Concurrent;
using Microsoft.Extensions.Options;

namespace Plan9.Umbraco.EditGuard;

/// <summary>
/// In-memory record of who has which document open in the backoffice. One entry per open editor tab
/// (the client makes a new session id each time a document is opened), kept alive by heartbeats.
/// Held in memory, so it suits single-server sites. Anything lost on a restart comes back with the next
/// heartbeat (20s). On a load-balanced backoffice, use sticky sessions or a single backoffice server.
/// </summary>
public sealed class EditPresenceStore
{
    private readonly ConcurrentDictionary<Guid, EditSession> _sessions = new();
    private readonly IOptionsMonitor<EditGuardSettings> _settings;

    public EditPresenceStore(IOptionsMonitor<EditGuardSettings> settings) => _settings = settings;

    private TimeSpan Expiry => TimeSpan.FromSeconds(Math.Max(30, _settings.CurrentValue.PresenceSeconds));

    /// <summary>
    /// Records a heartbeat. <paramref name="opened"/> is true on the first ping after the page loads, which
    /// (re)sets the version the editor is working from to what's in the database right now.
    /// </summary>
    public EditSession Touch(Guid sessionId, Guid nodeKey, Guid userKey, int userId, string userName, bool opened, DateTime? currentUpdateDate)
    {
        Prune();
        DateTime now = DateTime.UtcNow;

        EditSession session = _sessions.AddOrUpdate(
            sessionId,
            _ => new EditSession(sessionId, nodeKey, userKey, userId, userName) { LoadedUpdateDate = currentUpdateDate, LastSeenUtc = now },
            (_, existing) =>
            {
                if (existing.NodeKey != nodeKey || existing.UserKey != userKey)
                {
                    // Same tab moved to another page (or a forged id): start afresh.
                    return new EditSession(sessionId, nodeKey, userKey, userId, userName) { LoadedUpdateDate = currentUpdateDate, LastSeenUtc = now };
                }

                lock (existing)
                {
                    if (opened || existing.LoadedUpdateDate is null)
                    {
                        existing.LoadedUpdateDate = currentUpdateDate;
                    }

                    existing.LastSeenUtc = now;
                }

                return existing;
            });

        return session;
    }

    public void Leave(Guid sessionId, Guid userKey)
    {
        if (_sessions.TryGetValue(sessionId, out EditSession? s) && s.UserKey == userKey)
        {
            _sessions.TryRemove(sessionId, out _);
        }
    }

    /// <summary>Open sessions on a document, newest first.</summary>
    public IReadOnlyList<EditSession> ActiveOn(Guid nodeKey)
    {
        DateTime cutoff = DateTime.UtcNow - Expiry;
        return _sessions.Values
            .Where(s => s.NodeKey == nodeKey && s.LastSeenUtc >= cutoff)
            .OrderByDescending(s => s.LastSeenUtc)
            .ToList();
    }

    /// <summary>After a user saves or publishes, their open copies of that page are up to date again.</summary>
    public void MarkUpToDate(Guid nodeKey, Guid userKey, DateTime updateDate)
    {
        foreach (EditSession s in _sessions.Values.Where(s => s.NodeKey == nodeKey && s.UserKey == userKey))
        {
            lock (s)
            {
                s.LoadedUpdateDate = updateDate;
            }
        }
    }

    private void Prune()
    {
        DateTime cutoff = DateTime.UtcNow - Expiry - Expiry; // keep a margin so ActiveOn decides, not pruning
        foreach (KeyValuePair<Guid, EditSession> pair in _sessions)
        {
            if (pair.Value.LastSeenUtc < cutoff)
            {
                _sessions.TryRemove(pair.Key, out _);
            }
        }
    }
}

public sealed class EditSession
{
    public EditSession(Guid sessionId, Guid nodeKey, Guid userKey, int userId, string userName)
    {
        SessionId = sessionId;
        NodeKey = nodeKey;
        UserKey = userKey;
        UserId = userId;
        UserName = userName;
    }

    public Guid SessionId { get; }
    public Guid NodeKey { get; }
    public Guid UserKey { get; }
    public int UserId { get; }
    public string UserName { get; }

    /// <summary>The document's UpdateDate when this editor loaded it (or last saved it themselves).</summary>
    public DateTime? LoadedUpdateDate { get; set; }

    public DateTime LastSeenUtc { get; set; }
}
