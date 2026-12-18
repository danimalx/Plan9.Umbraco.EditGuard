using Microsoft.Extensions.Logging;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Security;

namespace Plan9.Umbraco.EditGuard;

/// <summary>
/// Server-side enforcement. Runs on every content save and publish, from the backoffice and the
/// Management API (so MCP saves too). Saves with no backoffice user (scheduled publishing, migrations,
/// uSync imports at startup) are never blocked.
/// </summary>
public sealed class EditGuardNotificationHandlers :
    INotificationHandler<ContentSavingNotification>,
    INotificationHandler<ContentPublishingNotification>,
    INotificationHandler<ContentSavedNotification>,
    INotificationHandler<ContentPublishedNotification>
{
    private const string Category = "Edit conflict";

    private readonly EditConflictGuard _guard;
    private readonly EditPresenceStore _store;
    private readonly IBackOfficeSecurityAccessor _security;
    private readonly ILogger<EditGuardNotificationHandlers> _logger;

    public EditGuardNotificationHandlers(
        EditConflictGuard guard,
        EditPresenceStore store,
        IBackOfficeSecurityAccessor security,
        ILogger<EditGuardNotificationHandlers> logger)
    {
        _guard = guard;
        _store = store;
        _security = security;
        _logger = logger;
    }

    private IUser? CurrentUser => _security.BackOfficeSecurity?.CurrentUser;

    public void Handle(ContentSavingNotification notification) =>
        Check(notification, notification.SavedEntities, publishOnly: false);

    public void Handle(ContentPublishingNotification notification) =>
        Check(notification, notification.PublishedEntities, publishOnly: true);

    public void Handle(ContentSavedNotification notification) =>
        MarkUpToDate(notification.SavedEntities);

    public void Handle(ContentPublishedNotification notification) =>
        MarkUpToDate(notification.PublishedEntities);

    private void Check(CancelableObjectNotification<IEnumerable<IContent>> notification, IEnumerable<IContent> entities, bool publishOnly)
    {
        IUser? user = CurrentUser;
        if (user is null || !_guard.Enabled)
        {
            return;
        }

        foreach (IContent entity in entities)
        {
            if (!entity.HasIdentity)
            {
                continue; // brand new page, nothing to overwrite
            }

            string? reason = _guard.CheckSave(entity.Key, user, publishOnly);
            if (reason is null)
            {
                continue;
            }

            _logger.LogInformation(
                "Edit guard blocked {Action} of {NodeName} ({NodeKey}) by {User}: {Reason}",
                publishOnly ? "publish" : "save", entity.Name, entity.Key, user.Username, reason);

            notification.CancelOperation(new EventMessage(Category, reason, EventMessageType.Error));
            return;
        }
    }

    private void MarkUpToDate(IEnumerable<IContent> entities)
    {
        IUser? user = CurrentUser;
        if (user is null)
        {
            return;
        }

        foreach (IContent entity in entities)
        {
            _store.MarkUpToDate(entity.Key, user.Key, entity.UpdateDate);
        }
    }
}
