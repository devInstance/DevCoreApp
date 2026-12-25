# CLAUDE.md — Database/Core

Entities, EF configuration, query classes and decorators. Services reach them only through query classes; see "Data Access
Pattern" in the root [`CLAUDE.md`](../../../../CLAUDE.md) and [`UnitOfWork.md`](../UnitOfWork.md).

## Layout

This project is grouped **by kind**, not by feature, and has no `Core` marker (Rule 3).

```
Database/Core/
├── ApplicationDbContext.cs              # Org global query filter (IOrganizationScoped), model config
├── Models/                              # Shared entities: Organization.cs, ApiKey.cs, …
│   ├── Base/                            # DatabaseBaseObject / DatabaseObject / DatabaseEntityObject
│   └── <Feature>/                       # Sub-folder only when a feature has several entities
├── App/                                 # Product entities, configurations, queries, decorators
└── Data/
    ├── Queries/IInvoiceQuery.cs                         # Query interface
    ├── Queries/BasicsImplementation/CoreInvoiceQuery.cs # Implementation (Core prefix)
    ├── Decorators/InvoiceDecorators.cs                  # ToView() / ToRecord() extensions
    ├── IQueryRepository.cs / IQueryRepositoryFactory.cs # Unit-of-work seam
    ├── IOperationContext.cs / AuditInterceptor.cs
    └── IDataSeeder.cs
```

- Shared queries stay flat in `Data/Queries/`. Their namespace is part of the sync key, so do not regroup them in one repository.
- A **shared** query needs a `Get{Entity}Query(...)` method in `IQueryRepository` and `CoreQueryRepository`. A **product** query
  needs neither: call `repo.GetQuery<IInvoiceQuery>(profile)` ([`docs/ExtensionPoints.md`](../../../../docs/ExtensionPoints.md)).

## Optional organization

An entity that belongs to an organization **or** to the installation implements `IOptionallyOrganizationScoped` (nullable
`OrganizationId`), not `IOrganizationScoped`. It gets **no global filter and no stamping**. Give its query `OfOrganizations(OrganizationFilter)`,
and call it in every administration service: [`docs/OperationContext.md`](../../../../docs/OperationContext.md#administration-scope).

## Search

`Search(string search)` splits the text into words and requires **every word to match some column**:

```csharp
foreach (var term in SearchTokens.Split(search))
{
    currentQuery = currentQuery.Where(c => c.FirstName.ToLower().Contains(term) || c.LastName.ToLower().Contains(term));
}
```

- Use `column.ToLower().Contains(term)`. It works on every provider; `EF.Functions.ILike` would tie shared code to Npgsql.
- A list that highlights matches uses the same columns in its service. Change both together.

## Sensitive columns

Put `[AuditExclude]` on hashes, tokens and secrets, or they are copied into `AuditLogs`. Database audit triggers do not know the
attribute: before attaching one to a table with such a column, add the column to `excluded` in `AuditTriggerExtensions` and
re-create the function in a migration. `AuditLogSecretsTests` fails when one is missing.
