---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  # Port (EmailIntegration.Abstractions.csproj)
  - Server.Integrations.Email.Core.MailOutgoingMessage        # + BodyHtml (optional); BodyText docs
  # Microsoft Graph adapter (EmailIntegration.Graph.csproj)
  - Server.Integrations.Email.Graph.Core.GraphMessageMapper   # GraphMessageMapper.Outgoing.cs: HTML body when BodyHtml is set
  # Tests (EmailIntegration.Graph.Tests.csproj)
  - Server.Integrations.Email.Graph.Tests.Core.GraphMailSendTests   # + 2 tests
status: pending
change: "84408e0"   # ThreadIQ dev/1334-mass-communication-letters, "#1334: Mass communication letters - phase 1"
related:
  - docs/migration/out/2026-10-08-mail-port-send.md   # PREREQUISITE: this doc extends the send it introduced
  - docs/newsletters-plan.md                          # ThreadIQ-local: the feature that needs HTML (§4.1)
---

# The mail port can send an HTML body

## Delivery & audit log — DevCoreApp

| Date | Event |
|---|---|
| 2026-11-23 | Authored in ThreadIQ `out/` under `#1334`. Not yet delivered. **Deliver after** `2026-10-08-mail-port-send.md`, which adds the send this changes. |

## Why

`MailOutgoingMessage` carried a plain-text body only, so everything sent through
`IMailProvider.SendAsync` went out as `contentType: Text`. A product that sends formatted mail (in
ThreadIQ, newsletters) needs HTML. The change is additive and vendor-neutral. A caller that does not
set the new property sends exactly what it sent before.

## Change

| Surface | Before | After |
|---|---|---|
| `MailOutgoingMessage.BodyHtml` | — | New, optional `string?`. When set (not blank), the provider sends it **instead of** `BodyText`, as HTML. Sent as-is: the caller owns the markup, including HTML-encoding any values it substituted in. |
| `MailOutgoingMessage.BodyText` | Plain text, sent as-is | Still required. Sent when `BodyHtml` is absent. When `BodyHtml` is set it is not sent, but stays the readable form a caller records, so history and search never read markup. |
| `GraphMessageMapper.ToGraph` (`GraphMessageMapper.Outgoing.cs`) | `ItemBody { ContentType = Text, Content = BodyText }` | `BodyHtml` not blank → `ItemBody { ContentType = Html, Content = BodyHtml }`; otherwise unchanged. |

No scope change: `Mail.Send` covers HTML bodies. Nothing changes in `GraphMailProvider`, the retry
policy or the Sent Items confirmation.

## Tests

`GraphMailSendTests`:
- `posts_an_html_body_when_one_is_given`: `BodyHtml` set → `BodyType.Html`, content is `BodyHtml`.
- `a_blank_html_body_falls_back_to_text`: whitespace `BodyHtml` → `BodyType.Text`, content is `BodyText`.

## Apply

1. Add the property and the doc comments to `MailOutgoingMessage`.
2. Change the `Body` initializer in `GraphMessageMapper.ToGraph`.
3. Add the two tests next to `posts_a_plain_text_message_under_the_callers_message_id`.

## Open questions

None.
