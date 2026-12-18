# Plan9 Edit Guard

**Stop Umbraco editors, and the AI assistants working alongside them, from silently saving over each other's changes.**

Plan9 Edit Guard watches who has each page open in the backoffice. When a page changes underneath you, you're told on screen straight away. If you try to save your out-of-date copy, the save is blocked on the server, so nobody's work is lost. Nobody has to lock anything.

Works with Umbraco 17.

![An AI assistant saved the page while it was open, so the editor sees a red banner telling them to reload](https://raw.githubusercontent.com/danimalx/Plan9.Umbraco.EditGuard/main/docs/screenshots/stale-copy-banner.png)

## The problem

Umbraco lets two people open the same page. Whoever saves last wins, and the other person's changes disappear without warning. The only way to get them back is the page history.

AI assistants make this happen far more often. When an assistant such as Claude edits content through the Management API or an MCP server, the workflow usually looks like this:

1. You open a page in the backoffice.
2. You ask the assistant to update it.
3. The assistant saves its changes through the API.
4. You click **Save and preview** to look at the result.

Step 4 saves the copy you loaded in step 1, which is now out of date, and the assistant's work is gone. Nothing in the backoffice tells you the page changed, and the assistant can't see that you have the page open.

## How this differs from content locking packages

Locking packages, such as Content Lock, let an editor lock a page so that others can't edit it. That works when everyone remembers to lock and unlock. It breaks down in exactly the cases that cause the most damage:

| | Locking packages | Plan9 Edit Guard |
|---|---|---|
| Someone has to remember to do something | Yes, lock before editing and unlock after | No, it works automatically whenever a page is open |
| Works for API and MCP edits | No. An API client doesn't know a lock is expected, or that you have the page open | Yes. Every save goes through the same server-side check, whatever made it |
| A forgotten lock blocks everyone | Yes, until an admin clears it | Nothing to forget. Presence expires 90 seconds after the page is closed |
| Stops an out-of-date save | Only if the page was locked | Always. It compares the version you loaded with what's in the database |
| Tells you when the page changed under you | No | Yes, a live banner with a Reload button |

In short, locking is about stopping people starting work. Edit Guard is about never losing work that's already been done, and it doesn't rely on anyone, human or AI, following a process.

## Why it suits working with AI assistants

- **The assistant can keep working.** Its saves go through even while you have the page open, which is what you want when you've just asked it for a change. You'll see a red banner on your page within about 20 seconds, saying who saved it and when.
- **Your stale copy can't overwrite its work.** Until you reload, Save (and Save and publish) from the old copy is blocked.
- **Nothing extra to set up for the assistant.** It doesn't need to know the package exists or call anything special. The check happens in Umbraco's own save pipeline, so it covers the backoffice, the Management API, MCP servers and any other code that saves as a backoffice user.
- **Optional stricter mode.** If you'd rather assistants never save a page a person has open, turn on `BlockApiUsers`. Their saves are then cancelled with "Cancelled by notification" until the page is closed.

The same rules apply between two people. If a colleague saves a page you have open, you get the banner, and your out-of-date save is blocked.

## What you see

- **Amber banner:** another user also has this page open.

![Amber banner: another user also has this page open](https://raw.githubusercontent.com/danimalx/Plan9.Umbraco.EditGuard/main/docs/screenshots/also-open-banner.png)

- **Red banner:** someone saved this page after you opened it. It shows who and when, with a **Reload page** button. Until you reload, saving is blocked.

![Red banner: the page was saved by someone else after you opened it](https://raw.githubusercontent.com/danimalx/Plan9.Umbraco.EditGuard/main/docs/screenshots/stale-copy-banner-closeup.png)

If you click Save or Publish anyway, the save is cancelled and you get an "Edit conflict" message instead of overwriting their work:

![Edit conflict message shown when saving an out-of-date copy](https://raw.githubusercontent.com/danimalx/Plan9.Umbraco.EditGuard/main/docs/screenshots/save-blocked.png)

## Installation

```
dotnet add package Plan9.Umbraco.EditGuard
```

That's it. The package registers itself, and the defaults need no configuration.

## Settings

All optional, in `appsettings.json`:

```json
{
  "Plan9": {
    "EditGuard": {
      "Enabled": true,
      "PresenceSeconds": 90,
      "BlockApiUsers": false,
      "BlockWhileOthersEditing": []
    }
  }
}
```

| Setting | Default | What it does |
|---|---|---|
| `Enabled` | `true` | Turns the save checks on or off. Banners stop when it's off. |
| `PresenceSeconds` | `90` | How long a page counts as open after its last heartbeat. Pages ping every 20 seconds, and browsers slow background tabs to about once a minute, so keep this above 60. |
| `BlockApiUsers` | `false` | When `true`, API users (such as an assistant over MCP) can't save or publish a page while someone else has it open. |
| `BlockWhileOthersEditing` | `[]` | Emails or usernames of other users who should get the same treatment as `BlockApiUsers`. |

## How it works

1. While a document is open in the backoffice, a small extension sends a heartbeat every 20 seconds to `/umbraco/management/api/v1/plan9-edit-guard/heartbeat`.
2. The server records which user has which page open, and which version of the page they loaded.
3. A `ContentSavingNotification` handler runs on every save. If the user's copy is older than the database, and someone else saved it since, the save is cancelled.
4. Each heartbeat reply tells the page whether to show a banner.

## Limitations

- **Accounts, not people.** Two people sharing one login, or one person with the page open in two tabs, aren't warned about each other.
- **Single server.** Presence is held in memory. On a load-balanced backoffice, use sticky sessions or a single backoffice server.
- **Documents only.** Media and members aren't covered yet.
- **English only.** The banner text isn't translatable yet.
- **Generic message over the API.** When a save is blocked, Management API clients get Umbraco's standard "Cancelled by notification" error. The reason is written to the Umbraco log.

## Licence

MIT
