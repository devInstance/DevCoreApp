# Languages

What a user reads outside the administration pages can be in their own language. DevCoreApp ships English (US) and
Ukrainian. Administration pages, logs, API documentation and MCP tool descriptions stay English.

## Turning languages on

List them under `Languages`, the same in three files: `src/Server/Api/appsettings.json` and `wwwroot/appsettings.json` of
both clients. A test compares the three.

```json
"Languages": [ "en-US", "uk-UA" ]
```

English is always there and is the default. Without the section, or with English alone, there is no picker, the browser's own
date and number formats are kept, and the product looks as it did before.

## Which language is used

1. The signed-in user's saved language (`GET api/me`, setting `Appearance.Language` at user scope).
2. The one cached in the browser (`localStorage`, shared by both clients).
3. The first language of the browser that is supported. `uk` matches `uk-UA`.
4. English.

A saved language that is no longer supported is ignored.

Blazor WebAssembly loads language resources only at startup. `ClientLanguage.InitializeAsync` therefore runs in `Program.cs`
before the app starts, and a change reloads the page. After sign-in the page reloads once if the saved language differs.

Culture follows the language, so `ILocalTimeService`, `LocalTime` and `ToString()` give "5:30 PM" and "1.5" or "17:30" and
"1,5". Never format a value for the API with the current culture. `.Query(model)` already uses the invariant one.

## Writing texts

```razor
@inject IStringLocalizer<Texts> L
<h1>@L["Reset_Title"]</h1>
<p>@L["Profile_MemberSince", date]</p>
<p>@L.Plural("Tasks", count)</p>
```

- Resources are in `Client.Services/Core/Localization`: `Texts`, `ErrorMessages`, `ValidationMessages`. Write the English
  file first; the `.uk-UA.resx` file needs the same keys and placeholders, and a test checks it.
- Keep a sentence whole, with placeholders. Never join translated pieces: word order differs.
- Do not decline names or use verbs that need a gender: "Додано: Мая".
- Use `’` in Ukrainian, not `'`.
- For numbers use `L.Plural(key, number)`. English needs `key_one` and `key_other`. Ukrainian needs `key_one` (1, 21),
  `key_few` (2, 22), `key_many` (5, 11) and `key_other` (1.5). Another language may need a rule in `PluralRules`.
- On a translated page put `<LocalizedValidator />` in the form instead of `<DataAnnotationsValidator />`.
- The error bar in each `index.html` is outside the app; its texts are in that file.

## Errors

The server writes English and adds a code that the client translates:

```csharp
throw new BadRequestException("Invalid password reset link.").WithCode(ErrorCodes.InvalidResetLink);
```

```json
{ "errorType": 3, "message": "Invalid password reset link.", "details": [ { "code": "Account.InvalidResetLink", "args": [] } ] }
```

`ErrorTranslationHandler` replaces `message` in the client, so pages show errors as before. In English, or when a code has no
text, the server's message is shown.

| Codes | Errors |
|---|---|
| `Unexpected` | any 500 outside Development |
| `Auth.InvalidCredentials`, `Auth.AccountNotActive` | rejected sign-in (`JwtLoginResponse.ErrorCode`, because it is a 200) |
| `Account.RegistrationClosed`, `.InvalidResetLink`, `.InvalidConfirmationLink`, `.InvalidInvitationLink` | registration and links from emails |
| `Identity.*` | ASP.NET Identity: password rules, duplicate email, expired link |
| `Me.UnsupportedLanguage` | `PUT api/me/language` |
| `Consent.*` | connecting an app over OAuth |
| `Client.Unreachable` | no answer from the server; made by the client |

Messages that only administrators see have no code and stay English.

## Emails

An email is in the recipient's language: the saved one, else that of the page that asked for it (the clients send
`Accept-Language`), else English. Get it with `ILanguageService.GetRecipientLanguageAsync` and pass it to
`IEmailTemplateService.RenderAsync`.

An administrator picks the language of an invitation on the New User page, preset to their own. It becomes the new user's
language. Through the API, `CreateUserRequest.Language` is optional.

A translated template is a file next to the English one, `registration.uk-UA.html`, and its subject is in
`EmailSubjects.uk-UA.resx` under the English subject. Without the file the whole email is English.

## Adding a language or product texts

A new language needs its code in the three `Languages` lists, a `.resx` file next to each English one, the email templates,
a line in both `index.html` files, and a plural rule if it differs from English.

A product keeps its own texts under `App` and does not edit the shared files:

- **Pages:** a class `App/Localization/InvoiceTexts.cs` with `InvoiceTexts.resx` and `InvoiceTexts.uk-UA.resx` next to it,
  used as `IStringLocalizer<InvoiceTexts>`.
- **Errors:** its own codes, and `services.Configure<ErrorTextOptions>(o => o.Resources.Add(typeof(InvoiceErrors)))` in the
  client's `Program.cs`.
- **Validation:** `ErrorMessageResourceType` and `ErrorMessageResourceName` on the attribute; `LocalizedValidator` leaves them alone.
