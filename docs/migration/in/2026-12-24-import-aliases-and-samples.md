---
origin: ThreadIQ
targets: [DevCoreApp]
scope:
  - Shared.Model.Core.ImportExport.ImportFieldDescriptor    # + Group, Aliases
  - Shared.Model.Core.ImportExport.ImportParseResult        # + SampleValues
  - Shared.Model.Core.ImportExport.ImportColumnMappingItem
  - Server.Services.Core.ImportExport.ImportExportService
  - Client.Desktop.Core.UI.Pages.Admin.ImportPage           # auto-mapping by alias, samples
status: pending
change: "ThreadIQ fa3c274"
---

# Import: column aliases, field groups and sample values

_Written at the hub on 2026-12-24 from ThreadIQ's code. ThreadIQ never sent a document for this._

## Proposed change

- A handler can list other headers that mean a field (`Aliases`) and a heading to show it under (`Group`).
- Parsing returns the first non-blank value of each column (`SampleValues`), shown next to the mapping.

ThreadIQ uses them on its own CRM import page (`App`). The shared `ImportPage` must learn them here.

## Verification

Import a CSV whose header is an alias: the column is mapped without help, and a sample is shown.
