# Extension points

How a product plugs its own code into the shared template without editing a shared file. Product code goes under `App/`
(see "Shared Core vs Product Code" in the root [`CLAUDE.md`](../CLAUDE.md)). Fence a shared file (Rule 6) only when none of
these hooks fits.

| To add | Do this |
|---|---|
| A service | Put `[BlazorService]` on it. Nothing to register |
| Seeders, task handlers, import handlers, options, HTTP clients, health checks | A class that implements `IAppModule` |
| Controllers | Put them under `Server.Api/App/Controllers`. Nothing to register |
| Other endpoints (hubs, minimal APIs) | `IAppModule.MapEndpoints` |
| MCP tools | `services.AddMcpTools<T>()` in an `IAppModule`; see [Mcp.md](Mcp.md) |
| An entity | An `IEntityTypeConfiguration<T>` in a namespace with `.App.` |
| A query class | `repo.GetQuery<IInvoiceQuery>(profile)` |
| Permissions | A static class with `[PermissionSet]` |
| A background task | `BackgroundRequestType.Custom` and a handler |
| Navigation, home page, user menu, organization cards, themes | A class that implements `IDesktopModule` |
| Languages, and texts and errors in them | `Languages` in appsettings and `.resx` files under `App`; see [Localization.md](Localization.md#adding-a-language-or-product-texts) |
| Desktop styles | `Styles/App/_product.scss` |

Modules are found by themselves. They need a parameterless constructor and run in order of their full type name.

## Server module

```csharp
namespace DevInstance.DevCoreApp.Server.Api.App;

public class InvoicesModule : IAppModule
{
    public void AddServices(WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<IDataSeeder, InvoiceSettingsSeeder>();
        builder.Services.AddSingleton<IBackgroundTaskHandler, SendRemindersHandler>();
        builder.Services.Configure<AppearanceOptions>(o => o.ProductThemes.Add("Ocean"));
    }
}
```

`AddServices` runs after the shared registrations, so it can also replace one. `MapEndpoints` runs after the shared
endpoints and before the client fallbacks.

## Entities and queries

```csharp
namespace DevInstance.DevCoreApp.Server.Database.Core.App.Models.Invoices;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder) => builder.HasIndex(i => i.Number);
}
```

- The configuration is enough to add the entity to the model, with the organization filter when it is
  `IOrganizationScoped`. `ApplicationDbContext` is `partial`, so `DbSet` properties can go into a file under `App/`.
- `GetQuery<TQuery>` finds the one class in the same assembly that implements the interface. Its constructor takes
  `(IScopeManager, ITimeProvider, ApplicationDbContext, UserProfile)`, like the shared query classes.
- Then generate the migration with `dotnet ef`.

## Permissions

```csharp
[PermissionSet]
public static class SalesPermissions
{
    public static class Sales
    {
        public static class Invoice
        {
            public const string View = "Sales.Invoice.View";

            [DefaultRoles("Admin")]
            public const string Approve = "Sales.Invoice.Approve";
        }
    }
}
```

The class lives in `Shared.Model/App`. The seeder adds the keys and gives Owner all of them. Without `[DefaultRoles]`, Admin
also gets each key, and User gets the ones that end in `.View`.

## Background tasks

See "How to add a new task type" in [BackgroundTasks.md](BackgroundTasks.md).

## Desktop module

```csharp
namespace DevInstance.DevCoreApp.Client.Desktop.App;

public class InvoicesDesktopModule : IDesktopModule
{
    public void Configure(DesktopExtensions ui)
    {
        ui.Navigation.Add(typeof(InvoicesNav));
        ui.Home = typeof(Dashboard);
        ui.Themes.Add(new ThemeOption("Ocean", "bi-water", "dark"));
    }
}
```

`DesktopExtensions` has these slots. Each entry is a Razor component without parameters, except where noted:

| Slot | Place |
|---|---|
| `Navigation` | Above the Administration group |
| `AdministrationLinks` | End of the Administration group |
| `UserMenu` | User menu, below Profile (`li` items) |
| `OrganizationSettings` | Cards on the organization page; each gets an `OrganizationId` string parameter |
| `Home` | Shown at `/` instead of the welcome page |
| `CollapseAdministration` | `true` starts the Administration group closed |
| `Themes` | Extra themes. Add the same names to `AppearanceOptions` on the server |

A product theme sets `data-app-theme="ocean"` on the page. Style it in `_product.scss`.
