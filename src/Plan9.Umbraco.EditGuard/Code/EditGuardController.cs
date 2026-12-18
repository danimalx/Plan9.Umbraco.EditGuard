using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.Membership;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Web.Common.Authorization;

namespace Plan9.Umbraco.EditGuard;

/// <summary>
/// Heartbeats from the backoffice (App_Plugins/Plan9EditGuard/edit-guard.js).
/// Lives under /umbraco/management/api so the backoffice's login cookie authenticates it.
/// </summary>
[ApiController]
[ApiVersion("1.0")]
[ApiExplorerSettings(IgnoreApi = true)]
[Authorize(Policy = AuthorizationPolicies.BackOfficeAccess)]
[Route("umbraco/management/api/v{version:apiVersion}/plan9-edit-guard")]
public sealed class EditGuardController : Controller
{
    private readonly EditPresenceStore _store;
    private readonly EditConflictGuard _guard;
    private readonly IContentService _contentService;
    private readonly IBackOfficeSecurityAccessor _security;

    public EditGuardController(
        EditPresenceStore store,
        EditConflictGuard guard,
        IContentService contentService,
        IBackOfficeSecurityAccessor security)
    {
        _store = store;
        _guard = guard;
        _contentService = contentService;
        _security = security;
    }

    [HttpPost("heartbeat")]
    [MapToApiVersion("1.0")]
    public IActionResult Heartbeat([FromBody] HeartbeatRequest request)
    {
        IUser? user = _security.BackOfficeSecurity?.CurrentUser;
        if (user is null)
        {
            return Unauthorized();
        }

        IContent? content = _contentService.GetById(request.Key);
        EditSession session = _store.Touch(
            request.Session, request.Key, user.Key, user.Id, user.Name ?? user.Username,
            request.Opened, content?.UpdateDate);

        bool stale = _guard.Enabled && EditConflictGuard.IsStale(content, session.LoadedUpdateDate, user.Id);

        return Ok(new HeartbeatResponse
        {
            Enabled = _guard.Enabled,
            Others = _guard.OthersOn(request.Key, user.Key),
            Stale = stale,
            ChangedBy = stale ? _guard.WriterName(content!) ?? "someone else" : null,
            ChangedAt = stale ? EditConflictGuard.ToUtc(content!.UpdateDate) : null,
        });
    }

    [HttpPost("leave")]
    [MapToApiVersion("1.0")]
    public IActionResult Leave([FromBody] LeaveRequest request)
    {
        IUser? user = _security.BackOfficeSecurity?.CurrentUser;
        if (user is not null)
        {
            _store.Leave(request.Session, user.Key);
        }

        return Ok();
    }

    public sealed class HeartbeatRequest
    {
        /// <summary>The document's key (the workspace's "unique").</summary>
        public Guid Key { get; set; }

        /// <summary>Random id the client makes each time a document is opened.</summary>
        public Guid Session { get; set; }

        /// <summary>True on the first ping after opening: sets the version this editor is working from.</summary>
        public bool Opened { get; set; }
    }

    public sealed class LeaveRequest
    {
        public Guid Session { get; set; }
    }

    public sealed class HeartbeatResponse
    {
        public bool Enabled { get; set; }
        public IReadOnlyList<string> Others { get; set; } = [];
        public bool Stale { get; set; }
        public string? ChangedBy { get; set; }
        public DateTime? ChangedAt { get; set; }
    }
}
