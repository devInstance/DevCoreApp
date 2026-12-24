# MCP server: enabling it and connecting AI clients

The host can expose an **MCP (Model Context Protocol) endpoint** so AI clients (Claude Code, Claude
Desktop, the MCP Inspector, or any other MCP client) can work with the application on a user's
behalf. Each tool call runs as the user the client signed in as, or who owns its token. It goes through the same services and
permission policies as the REST API, and only sees that user's organization.

This page is for whoever deploys the application and for the users who connect a client. For how
the server is built and how to add tools, see the MCP section of `src/Server/Api/CLAUDE.md`.

## 1. Enable the endpoint

MCP is **off by default**. Turn it on in the `Mcp` section of the host's `appsettings.json` (or with
environment variables such as `Mcp__Enabled=true`):

```jsonc
"Mcp": {
  "Enabled": true,          // maps the endpoint; nothing is exposed while false
  "Path": "/mcp",           // must start with "/", must not be under /api or a client's base path
  "ServerName": "",         // optional; the name clients show, defaults to the application name
  "SessionMode": "Stateless" // default; "StatefulForInitializeClients" only for old clients
}
```

Restart the host. The log shows `MCP endpoint mapped at /mcp (Stateless).` The endpoint URL is the
host's public address plus the path, for example `https://app.example.com/mcp`, or
`http://localhost:5211/mcp` on a developer machine.

Check it from a terminal. An anonymous request must be refused:

```bash
curl -i -X POST https://app.example.com/mcp \
  -H "Content-Type: application/json" -H "Accept: application/json, text/event-stream" \
  -d '{"jsonrpc":"2.0","id":1,"method":"tools/list"}'
# HTTP/1.1 401 Unauthorized
# WWW-Authenticate: Bearer
```

- **Behind a reverse proxy**, it must pass the `Authorization` header through, and must not buffer
  `text/event-stream` responses.
- **The stateless default needs no sticky sessions.** Every call is authenticated by its own request.

### 1a. Let clients sign in (OAuth)

Claude.ai and Claude Desktop **custom connectors** take only a URL and sign the user in with OAuth.
To support them, turn on the host's built-in authorization server. It is **off by default**:

```jsonc
"Mcp": {
  "Enabled": true,
  "OAuth": {
    "Enabled": true,
    "Issuer": "https://app.example.com",   // required: the public origin, no path
    "AccessTokenLifetime": "01:00:00",
    "RefreshTokenLifetime": "30.00:00:00",
    "AllowedRedirectHosts": [],            // empty = any https host; e.g. ["claude.ai"] to restrict
    "RegistrationsPerHour": 20,            // per client address
    "RequestsPerMinute": 60                // authorize / token / revoke, per client address
  }
}
```

- **`Issuer` must be the address users and clients reach the host at**, `https`, with no path (`http`
  is accepted only for `localhost` and `*.localhost`). It is not taken from the request, because behind
  a proxy the request's own scheme and host are not the public ones. The host refuses to start with
  OAuth enabled and no usable issuer.
- The log shows `MCP OAuth authorization server mapped; issuer …, resource …/mcp.`, and an anonymous
  request now answers:
  ```
  HTTP/1.1 401 Unauthorized
  WWW-Authenticate: Bearer resource_metadata="https://app.example.com/.well-known/oauth-protected-resource/mcp", scope="mcp"
  ```
- **Anyone can register a client** (that is how connectors work), so the consent screen is where a
  user decides. It shows the client's self-chosen name as unverified and, prominently, the host the
  approval is sent back to. `AllowedRedirectHosts` limits which hosts can be registered at all;
  loopback addresses are always allowed, because they reach only the user's own machine.
- **A proxy** must also pass through `/.well-known/oauth-authorization-server`,
  `/.well-known/oauth-protected-resource/…` and `/oauth/…`.
- **Claude.ai connects from Anthropic's servers**, so the host needs a public `https` address that
  their servers can reach. A developer machine works only with the bridge or the Inspector (below).
- Personal access tokens keep working unchanged alongside OAuth.

## 2. Create a personal access token

Clients that cannot sign in with OAuth (Claude Code, scripts, the Inspector) authenticate with a
**personal access token**, not with a password or the web application's login session. The login session does not open `/mcp`, and a token does not open
`/api`.

1. Sign in to the web application and open **your profile → Access tokens** (`/user/access-tokens`).
2. **Create token.** Give it a name that says where it will be used ("Claude Code on my laptop"), and
   pick an expiry. Prefer an expiry over "never".
3. **Copy the token now.** It starts with `pat_` and is shown exactly once. The server keeps only a
   hash, so a lost token cannot be recovered: revoke it and create another.

What a token can do:

- It acts as **you, with your current permissions**. Tools you lack the permission for are not even
  listed. Tokens have no scopes of their own yet, so treat one like your password.
- It is **bound to your primary organization at the moment you create it**. Through the token you see
  that organization and its sub-organizations, never another organization you also belong to.
  Anything the token creates is stamped with that organization. If you belong to several
  organizations, make sure the right one is your primary organization before you create the token.
- It **stops working** when it is revoked, when it expires, when your account is locked, or when you
  lose access to its organization.
- **Revoke** it from the same page at any time. Administrators with `Admin.AccessTokens.Manage` can
  list and revoke everyone's tokens in their organizations at `/admin/access-tokens`.

Keep tokens out of source control. The examples below read the token from an environment variable
wherever the client supports it.

## 3. Connect a client

In the examples, replace `https://app.example.com/mcp` with your endpoint and `pat_…` with your
token.

### Claude Code

Add the server from a terminal (`--scope user` makes it available in every project; the default is
the current project only):

```bash
claude mcp add --transport http --scope user \
  --header "Authorization: Bearer pat_…" \
  myapp https://app.example.com/mcp
```

To share the server definition with a team without sharing a token, check in a `.mcp.json` at the
repository root. Claude Code expands environment variables in it:

```json
{
  "mcpServers": {
    "myapp": {
      "type": "http",
      "url": "https://app.example.com/mcp",
      "headers": { "Authorization": "Bearer ${MYAPP_MCP_TOKEN}" }
    }
  }
}
```

Each person then sets `MYAPP_MCP_TOKEN` to their own token. Check the connection with
`claude mcp list`, or with `/mcp` inside a session, which lists the server's tools. Ask "who am I in
myapp?" and the `whoami` tool answers with your user, roles and permissions.

### Claude.ai and Claude Desktop (custom connector)

Needs OAuth enabled (§1a) and a public `https` address.

1. In Claude, open **Settings → Connectors → Add custom connector**. Enter a name and the URL
   (`https://app.example.com/mcp`). Leave the OAuth client ID and secret empty: Claude registers itself.
2. Claude opens the application's **Connect an application** page in your browser. Sign in if asked.
3. Check that **Approval will be sent to** shows the host you expect (`claude.ai` for Claude), pick the
   **organization** the connection should work in (your primary one is preselected), and **Approve**.
4. Back in Claude, enable the connector's tools in a chat. Ask "who am I?" and `whoami` answers.

What a connection can do:

- It acts as **you, with your permissions, in the organization you picked**: that organization and
  its sub-organizations, never another one you also belong to. Unlike a token, you choose the
  organization on the consent page, so your primary organization does not matter.
- Claude refreshes its access on its own (access tokens last an hour, refresh tokens 30 days of
  disuse). It **stops working** when you disconnect it, when your account is locked, or when you lose
  access to its organization.
- **Disconnect** it under **Access tokens → Connected apps** (`/user/access-tokens`). Administrators
  with `Admin.AccessTokens.Manage` see everyone's connected apps at `/admin/access-tokens`.

### Claude Desktop through the local bridge

Without OAuth, or against a server Claude.ai cannot reach (localhost), connect Claude Desktop through
the small local bridge `mcp-remote`, which needs Node.js and adds a token header for you. Edit
`claude_desktop_config.json`:

- Windows: `%APPDATA%\Claude\claude_desktop_config.json`
- macOS: `~/Library/Application Support/Claude/claude_desktop_config.json`

```json
{
  "mcpServers": {
    "myapp": {
      "command": "npx",
      "args": [
        "-y", "mcp-remote", "https://app.example.com/mcp",
        "--header", "Authorization:${MYAPP_AUTH}"
      ],
      "env": { "MYAPP_AUTH": "Bearer pat_…" }
    }
  }
}
```

- **Write `Authorization:${…}` with no space.** Claude Desktop on Windows splits arguments on
  spaces, which is why the space-containing value goes in `env`.
- **Restart Claude Desktop**, then open the tools menu in a new chat to check the server and its
  tools are there.
- **Localhost works with the bridge**, because it runs on your machine. A custom connector is reached
  from Anthropic's servers and needs a public `https` address.

### MCP Inspector (for testing)

The [MCP Inspector](https://github.com/modelcontextprotocol/inspector) shows exactly what a client
sees. It is the quickest way to check a deployment or a new tool.

```bash
npx @modelcontextprotocol/inspector
```

In the page it opens:

1. Choose **Transport: Streamable HTTP** and enter the URL.
2. Under **Authentication**, add the header `Authorization` with the value `Bearer pat_…`.
3. Click **Connect**, then **Tools → List Tools**.

To check from a terminal or a script, use its CLI mode:

```bash
npx @modelcontextprotocol/inspector --cli https://app.example.com/mcp --transport http \
  --header "Authorization: Bearer pat_…" --method tools/list

npx @modelcontextprotocol/inspector --cli https://app.example.com/mcp --transport http \
  --header "Authorization: Bearer pat_…" --method tools/call --tool-name whoami
```

Without a token the Inspector reports `auth_required` and offers an OAuth sign-in. With OAuth enabled
(§1a) that works — and it works against `localhost`, because the Inspector runs in your browser: use
**Open Auth Settings → Quick OAuth Flow**, approve on the consent page, then **Connect**. It is the
quickest way to try the sign-in flow before a public deployment. Without OAuth, check the token instead.

## 4. Troubleshooting

| Symptom | Cause |
|---|---|
| `404` or `405` on the URL | `Mcp:Enabled` is false, or the path differs from `Mcp:Path` |
| `401`, `WWW-Authenticate: Bearer` (with `resource_metadata=…` when OAuth is on) | No token was sent; check the client's header configuration, or let it sign in |
| `401`, `error="invalid_token"` | The token is mistyped, revoked or expired, the connected app was disconnected, your account is locked, or you lost access to the organization |
| The connector says it cannot reach or register with the server | OAuth is off, `Issuer` is not the public address, or a proxy blocks `/.well-known/…` or `/oauth/…` |
| "The application could not be connected" page in the browser | The client's registration is unknown (it was cleaned up, or registered with another server) or its redirect address does not match; remove the connector and add it again |
| `invalid_redirect_uri` when the client registers | The redirect host is not `https`, or not in `AllowedRedirectHosts` |
| `429` from `/oauth/…` | Rate limit (`RegistrationsPerHour`, `RequestsPerMinute`); behind a proxy that hides client addresses, everyone shares one limit |
| Connected, but a tool is missing | You lack the permission it requires; `whoami` lists the permissions you hold |
| A tool reports "An unexpected error occurred" with a correlation id | A server-side failure. The details are in the host's log under that id; clients never get stack traces |

The host logs one line per tool call: the user, organization, tool, outcome and duration. It never
logs the arguments or the results.
