// Plan9.Umbraco.EditGuard: backoffice half (server half is the .NET code in this package).
//
// While a document is open, ping the server every 20s with which page this is. The server uses that to
// block saves from out-of-date copies (and, if configured, to stop API users saving while a person
// has the page open). Each ping's answer drives a banner: who else is on this page, and whether it has
// been saved by someone else since you opened it.

import { UmbControllerBase } from '@umbraco-cms/backoffice/class-api';
import { UMB_DOCUMENT_WORKSPACE_CONTEXT } from '@umbraco-cms/backoffice/document';
import { UMB_AUTH_CONTEXT } from '@umbraco-cms/backoffice/auth';

const API = '/umbraco/management/api/v1/plan9-edit-guard';
const INTERVAL_MS = 20000;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

// Umbraco 17 keeps the login token in an http-only cookie. Management API calls still need an
// "Authorization: Bearer <placeholder>" header, which the server swaps for the cookie's token, so use
// the auth context's own API config (base URL, credentials, token) like Umbraco's HTTP client does.
async function post(auth, path, body, keepalive = false) {
	const config = auth?.getOpenApiConfiguration?.();
	const token = config?.token ? await config.token() : undefined;
	const base = (config?.base ?? '').replace(/\/$/, '');

	return fetch(`${base}${API}/${path}`, {
		method: 'POST',
		credentials: config?.credentials ?? 'include',
		keepalive,
		headers: {
			'Content-Type': 'application/json',
			Accept: 'application/json',
			...(token ? { Authorization: `Bearer ${token}` } : {}),
		},
		body: JSON.stringify(body),
	});
}

function names(list) {
	if (list.length <= 1) return list.join('');
	return `${list.slice(0, -1).join(', ')} and ${list[list.length - 1]}`;
}

export class Plan9EditGuardWorkspaceContext extends UmbControllerBase {
	#key = null;
	#session = null;
	#opened = false;
	#timer = null;
	#auth = null;
	#banner = null;
	#onPageHide = () => this.#leave();

	constructor(host) {
		super(host, 'Plan9.EditGuard.WorkspaceContext');

		this.consumeContext(UMB_AUTH_CONTEXT, (auth) => {
			this.#auth = auth;
			if (auth && this.#key && !this.#timer) this.#start();
		});

		this.consumeContext(UMB_DOCUMENT_WORKSPACE_CONTEXT, (workspace) => {
			if (!workspace) return;
			this.observe(workspace.unique, (unique) => this.#open(unique), 'plan9EditGuardUnique');
		});

		window.addEventListener('pagehide', this.#onPageHide);
	}

	#open(unique) {
		if (unique === this.#key) return;
		this.#leave();
		this.#key = unique && GUID.test(unique) ? unique : null;
		if (!this.#key) return;

		this.#session = crypto.randomUUID();
		this.#opened = true;
		if (this.#auth) this.#start();
	}

	#start() {
		this.#ping();
		this.#timer = setInterval(() => this.#ping(), INTERVAL_MS);
	}

	async #ping() {
		const key = this.#key;
		const session = this.#session;
		if (!key || !this.#auth) return;

		try {
			const response = await post(this.#auth, 'heartbeat', { key, session, opened: this.#opened });
			if (!response.ok) return; // logged out, server restarting, etc: try again next time
			this.#opened = false;
			const state = await response.json();
			if (key === this.#key && session === this.#session) this.#render(state);
		} catch (error) {
			console.debug('[Plan9EditGuard] heartbeat failed', error);
		}
	}

	#leave() {
		if (this.#timer) clearInterval(this.#timer);
		this.#timer = null;
		if (this.#session && this.#auth) post(this.#auth, 'leave', { session: this.#session }, true).catch(() => {});
		this.#session = null;
		this.#key = null;
		this.#render(null);
	}

	#render(state) {
		const others = state?.enabled ? state.others ?? [] : [];
		const stale = !!(state?.enabled && state.stale);

		if (!stale && others.length === 0) {
			this.#banner?.remove();
			this.#banner = null;
			return;
		}

		if (!this.#banner) {
			this.#banner = document.createElement('div');
			this.#banner.setAttribute('role', 'status');
			Object.assign(this.#banner.style, {
				position: 'fixed',
				top: '64px',
				left: '50%',
				transform: 'translateX(-50%)',
				zIndex: '10000',
				maxWidth: 'min(720px, calc(100vw - 32px))',
				padding: '10px 16px',
				borderRadius: '6px',
				boxShadow: '0 4px 16px rgba(0,0,0,.2)',
				font: '14px/1.4 var(--uui-font-family, sans-serif)',
				display: 'flex',
				gap: '12px',
				alignItems: 'center',
			});
			document.body.appendChild(this.#banner);
		}

		const banner = this.#banner;
		banner.replaceChildren();
		banner.style.background = stale ? 'var(--uui-color-danger, #d42054)' : 'var(--uui-color-warning, #fbd142)';
		banner.style.color = stale ? 'var(--uui-color-danger-contrast, #fff)' : 'var(--uui-color-warning-contrast, #000)';

		const text = document.createElement('div');
		const lines = [];
		if (stale) {
			const at = state.changedAt ? new Date(state.changedAt).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' }) : '';
			lines.push(
				`${state.changedBy ?? 'Someone else'} saved this page${at ? ` at ${at}` : ''}, after you opened it. ` +
					`Saving is blocked so you don't overwrite their changes. Copy anything you need, then reload.`,
			);
		}
		if (others.length) {
			lines.push(`${names(others)} ${others.length === 1 ? 'also has' : 'also have'} this page open.`);
		}
		for (const line of lines) {
			const p = document.createElement('div');
			p.textContent = line; // names come from user accounts: never insert as HTML
			text.appendChild(p);
		}
		banner.appendChild(text);

		if (stale) {
			const reload = document.createElement('button');
			reload.type = 'button';
			reload.textContent = 'Reload page';
			Object.assign(reload.style, {
				border: '1px solid currentColor',
				background: 'transparent',
				color: 'inherit',
				borderRadius: '4px',
				padding: '4px 10px',
				cursor: 'pointer',
				whiteSpace: 'nowrap',
			});
			reload.addEventListener('click', () => window.location.reload());
			banner.appendChild(reload);
		}
	}

	destroy() {
		window.removeEventListener('pagehide', this.#onPageHide);
		this.#leave();
		super.destroy();
	}
}

export { Plan9EditGuardWorkspaceContext as api };
export default Plan9EditGuardWorkspaceContext;
