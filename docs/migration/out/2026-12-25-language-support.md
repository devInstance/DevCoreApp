---
origin: DevCoreApp
targets: [Tentrie, ThreadIQ, NoCrast]
scope:
  - Shared.Model.Core.Localization, Shared.Model.Core.Common (ErrorCodes, ErrorDetail), Shared.Utils.Core.Localization
  - Shared.Model.Core.UserAdmin (CurrentUserItem, CreateUserRequest), Shared.Model.Core.Authentication.JwtLoginResponse
  - Server.Services.Core.Localization, Server.Services.Core.Exceptions.ErrorDetailExtensions
  - Server.Services.Core.Settings (ISettingsService, SettingsService)
  - Server.Services.Core.Notifications (IdentityEmailSender, Templates), wwwroot/email-templates
  - Server.Services.Core (AccountService), .Authentication.JwtAuthService, .OAuth.OAuthAuthorizationService, .UserAdmin
  - Server.Api.Core.Controllers (ApiControllerBase, MeController, UsersController), Server.Api.Core.Middleware
  - Client.Services.Core.Localization, .Auth, .Me, .Users, ClientServicesExtensions
  - Client.Desktop and Client.Mobile (account, profile, home, not-found pages, layouts, LanguagePicker, Program, index.html)
status: pending
related:
  - "#1399"
  - docs/Localization.md
  - docs/CoreSyncTasks.md, D27
---

# Language support, with Ukrainian as the second language

## Why

Users of a product may not read English. Sign-in, account and profile pages, their errors and the account emails can now be in
the user's language. A product that does not configure a second language looks and works as before.

## What each fork needs

| Fork | Apply |
|---|---|
| Tentrie, ThreadIQ | All |
| NoCrast | The Desktop client, account emails and error codes. It has no settings, so either leave out `LanguageService`'s saved language and keep the browser's choice only, or take the settings feature first. Leave out the invitation language and Mobile |

## Change

Copy the files in `scope`. No migration is needed: the language is the setting `Appearance.Language` at user scope. In places a
fork is likely to have changed:

1. **`Program.cs` of the server:** register `SupportedLanguages` as a singleton. `IEmailSender<ApplicationUser>` becomes
   **scoped**, because the sender now reads the recipient's language.
2. **`Program.cs` of both clients:** call `ClientLanguage.InitializeAsync()` between `Build()` and `RunAsync()`.
   `AddClientServices` calls `AddLocalization`.
3. **`.csproj` of both clients:** `BlazorWebAssemblyLoadAllGlobalizationData`. See the size below.
4. **`Languages`:** leave it out to stay English only. To use Ukrainian, add it to the three appsettings files.
5. **`ApiControllerBase`** no longer calls `HandleWebRequestAsync`. It builds the same body itself and adds `details`.
6. **`IEmailTemplateService.RenderAsync`** has an optional third argument. Moq setups need it too.
7. **Own wording:** a fork that changed the English text of a shared page puts that text in the fork's copy of `Texts.resx`,
   inside a `project-specific` comment, and translates it.

Two older faults were found on the same pages and are fixed here. Take them even without the language support:

- **`ConfirmEmail.razor`:** an invited user could not set a password. `UserId` and `Code` are required but were filled in only
  after validation, so the button did nothing. They are now set in `OnInitializedAsync`.
- **Desktop `#blazor-error-ui`:** its style was in `MainLayout.razor.css`, which never matches an element of `index.html`, so the
  error text was always at the bottom of the page. It is now in `app.scss`.

Texts of the product itself are separate work: see "Adding a language or product texts" in `docs/Localization.md`.

## Verify

- [ ] Without `Languages`: no picker, no `lang` change, texts and dates as before, also in a browser set to Ukrainian.
- [ ] With `uk-UA`: choose it on the sign-in page, sign in, reload, sign out. The page stays Ukrainian.
- [ ] Request a password reset from the Ukrainian page for a user without a saved language. The email is Ukrainian.
- [ ] A wrong password and a too short new password give Ukrainian messages.
- [ ] Invite a user in Ukrainian, open the link and set a password.
- [ ] `dotnet test` passes.

## Download size

Brotli-compressed, first load of a page:

| | Before | After |
|---|---|---|
| ICU data, English browser | 144 KB | 330 KB |
| ICU data, Ukrainian browser | 222 KB | 330 KB |
| Code, Desktop | 3,476 KB | 3,509 KB |
| Code, Mobile | 3,258 KB | 3,276 KB |
| Ukrainian texts, loaded only in Ukrainian | | 6 KB |

An English user downloads about 0.2 MB more, once; then it is cached. A fork that stays English only can leave
`BlazorWebAssemblyLoadAllGlobalizationData` out and keep the smaller ICU file.
