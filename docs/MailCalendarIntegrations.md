# Mailbox and calendar integrations

Libraries that let a product connect a **user's own** mailbox and calendar: read and synchronize messages, send from the
user's address, and read events. Microsoft 365 (Microsoft Graph) is the only provider so far.

This is separate from `src/Server/Email`, which sends the application's own mail (confirmations, password resets).

**DevCoreApp ships the libraries only.** No page, table or endpoint uses them, and the host does not register them. A product
adds those under `App/`.

| Project | Holds |
|---|---|
| `src/Server/Integrations/Email/Abstractions` | `IMailProvider`, `IMailProviderResolver`, message, sync and error types |
| `src/Server/Integrations/Email/Graph` | The Microsoft Graph adapter |
| `src/Server/Integrations/Calendar/Abstractions` | `ICalendarProvider`, `ICalendarProviderResolver` |
| `src/Server/Integrations/Calendar/Graph` | The Microsoft Graph adapter |

Nothing outside a `Graph` project refers to the Microsoft Graph package.

## Wire it into a product

1. Reference the four projects from `Server.Services`. The server project must not refer to them directly.
2. Register them in an [`IAppModule`](ExtensionPoints.md):

   ```csharp
   builder.Services.AddEmailIntegration();
   builder.Services.AddGraphMailProvider();
   builder.Services.AddCalendarIntegration();
   builder.Services.AddGraphCalendarProvider();
   ```

3. Bind `MailOptions` and `CalendarOptions` to the `Mail` section. Both read the same provider list:

   ```json
   "Mail": {
     "DefaultProvider": "microsoft",
     "Providers": [
       {
         "Key": "microsoft",
         "Type": "MicrosoftGraph",
         "DisplayName": "Microsoft 365",
         "TenantId": "common",
         "ClientId": "",
         "ClientSecret": ""
       }
     ]
   }
   ```

   `Key` is stored with every connected mailbox. Changing it orphans them. Keep the secret in user secrets or an environment
   variable.
4. Store the tokens. Implement `IMailCredentialStore` and encrypt them with ASP.NET Core data protection. The keys are in the
   database (see [Deployment.md](Deployment.md)); losing them disconnects every mailbox. Mark the token columns
   `[AuditExclude]`.
5. Run synchronization in a background task. Save the watermark after every page, so an interrupted sync continues from there.

## Microsoft Entra app registration

- Platform **Web**, with the product's callback address as the redirect URI. The sign-in uses PKCE.
- **Delegated** Microsoft Graph permissions: `offline_access`, `User.Read`, `Mail.Read`, `Calendars.Read`, `Mail.Send`. No
  application permissions.
- `TenantId`: `common` accepts users of any organization. Use the tenant's own id for a single-company installation.

`Calendars.Read` and `Mail.Send` are always requested, even when `Scopes` lists others. A mailbox connected without them must be
reconnected.

## Errors a caller handles

| Exception | Meaning |
|---|---|
| `MailAuthorizationRequiredException`, `CalendarAuthorizationRequiredException` | The user must connect again |
| `MailThrottledException`, `CalendarThrottledException` | Too many requests; retry later |
| `MailCapabilityNotSupportedException`, `CalendarCapabilityNotSupportedException` | This provider cannot do it |
| `MailSendOutcomeUnknownException` | The message may have been sent. **Do not retry automatically** |

The adapters are covered by unit tests under `tests/Server/Integrations`. They have not been run against a live mailbox from
this repository.
