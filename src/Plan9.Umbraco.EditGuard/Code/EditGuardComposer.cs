using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Notifications;

namespace Plan9.Umbraco.EditGuard;

// Plan9.Umbraco.EditGuard: stops one editor (a person, or an AI assistant using the Management API / MCP) saving over another's work:
//  - backoffice pages send a heartbeat while open (App_Plugins/Plan9EditGuard)
//  - saves from a stale copy are cancelled (optionally, API-user saves too while a person has the page open)
//  - the page shows a live banner when someone else is on it or has saved it since you opened it
// Settings: "Plan9:EditGuard" in appsettings (see EditGuardSettings).
public sealed class EditGuardComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.Configure<EditGuardSettings>(builder.Config.GetSection(EditGuardSettings.Section));
        builder.Services.AddSingleton<EditPresenceStore>();
        builder.Services.AddSingleton<EditConflictGuard>();

        builder
            .AddNotificationHandler<ContentSavingNotification, EditGuardNotificationHandlers>()
            .AddNotificationHandler<ContentPublishingNotification, EditGuardNotificationHandlers>()
            .AddNotificationHandler<ContentSavedNotification, EditGuardNotificationHandlers>()
            .AddNotificationHandler<ContentPublishedNotification, EditGuardNotificationHandlers>();
    }
}
