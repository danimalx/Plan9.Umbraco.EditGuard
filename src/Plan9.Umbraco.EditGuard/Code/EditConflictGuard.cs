using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Services;

namespace Plan9.Umbraco.EditGuard;

/// <summary>
/// The rules, shared by the save guard and the heartbeat endpoint (so the banner and the block always agree).
/// 1. Stale copy: a user may not save a page that someone else has saved since they opened it.
/// 2. Optionally (BlockApiUsers), API users such as an AI assistant over MCP may not save or publish a page while anyone else has it open.
/// </summary>
public sealed class EditConflictGuard
{
    // UpdateDate round-trips through the database, so allow a little slack when comparing.
    private static readonly TimeSpan Tolerance = TimeSpan.FromSeconds(1);

    private readonly EditPresenceStore _store;
    private readonly IContentService _contentService;
    private readonly IUserService _userService;
    private readonly IOptionsMonitor<EditGuardSettings> _settings;

    public EditConflictGuard(
        EditPresenceStore store,
        IContentService contentService,
        IUserService userService,
        IOptionsMonitor<EditGuardSettings> settings)
    {
        _store = store;
        _contentService = contentService;
        _userService = userService;
        _settings = settings;
    }

    public bool Enabled => _settings.CurrentValue.Enabled;

    /// <summary>Is this user only allowed to save when nobody else has the page open?</summary>
    public bool MustWaitForOthers(IUser user)
    {
        if (user.Kind == UserKind.Api)
        {
            return _settings.CurrentValue.BlockApiUsers;
        }

        string[] listed = _settings.CurrentValue.BlockWhileOthersEditing ?? [];
        return listed.Any(x =>
            string.Equals(x, user.Email, StringComparison.OrdinalIgnoreCase)
            || string.Equals(x, user.Username, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Names of other users with the page open (distinct, most recently active first).</summary>
    public IReadOnlyList<string> OthersOn(Guid nodeKey, Guid userKey) =>
        _store.ActiveOn(nodeKey)
            .Where(s => s.UserKey != userKey)
            .Select(s => s.UserName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    /// <summary>Has someone else saved this page since <paramref name="loaded"/>?</summary>
    public static bool IsStale(IContent? current, DateTime? loaded, int userId) =>
        current is not null
        && loaded is not null
        && ToUtc(current.UpdateDate) - ToUtc(loaded.Value) > Tolerance
        && current.WriterId != userId;

    /// <summary>
    /// Returns why this user's save of <paramref name="nodeKey"/> must be blocked, or null if it may go ahead.
    /// </summary>
    public string? CheckSave(Guid nodeKey, IUser user, bool publishOnly = false)
    {
        if (!Enabled)
        {
            return null;
        }

        if (MustWaitForOthers(user))
        {
            IReadOnlyList<string> others = OthersOn(nodeKey, user.Key);
            if (others.Count > 0)
            {
                return $"{JoinNames(others)} {(others.Count == 1 ? "has" : "have")} this page open in the backoffice. "
                     + $"The {(publishOnly ? "publish" : "save")} was blocked so it doesn't overwrite their work. Try again once they've closed it.";
            }
        }

        if (publishOnly)
        {
            return null; // publishing doesn't overwrite the draft, so the stale rule doesn't apply
        }

        // Stale copy: use the newest copy this user has open, so a second tab doesn't cause false alarms.
        DateTime? loaded = _store.ActiveOn(nodeKey)
            .Where(s => s.UserKey == user.Key && s.LoadedUpdateDate is not null)
            .Select(s => s.LoadedUpdateDate)
            .Max();

        if (loaded is null)
        {
            return null; // not open in the backoffice by this user (e.g. a script), nothing to compare against
        }

        IContent? current = _contentService.GetById(nodeKey);
        if (IsStale(current, loaded, user.Id))
        {
            return $"{Describe(current!)} since you opened it, so saving now would overwrite those changes. "
                 + "Copy anything you need, then reload the page and redo your edits.";
        }

        return null;
    }

    /// <summary>"Saved by Jo at 10:42" style text for a document's latest save.</summary>
    public string Describe(IContent content)
    {
        string who = WriterName(content) ?? "someone else";
        return $"This page was saved by {who} at {ToUtc(content.UpdateDate).ToLocalTime():HH:mm}";
    }

    public string? WriterName(IContent content) => _userService.GetProfileById(content.WriterId)?.Name;

    /// <summary>Umbraco 17 stores system dates in UTC; treat anything unspecified as UTC.</summary>
    public static DateTime ToUtc(DateTime d) => d.Kind switch
    {
        DateTimeKind.Utc => d,
        DateTimeKind.Local => d.ToUniversalTime(),
        _ => DateTime.SpecifyKind(d, DateTimeKind.Utc),
    };

    private static string JoinNames(IReadOnlyList<string> names) => names.Count switch
    {
        1 => names[0],
        2 => $"{names[0]} and {names[1]}",
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };
}
