# CLAUDE.md — tests

Commands are in the root [`CLAUDE.md`](../CLAUDE.md). `tests/` mirrors `src/`, including the `Core/` and `App/` split.

| Need | Use |
|---|---|
| Log and clock fakes | `tests/Shared/TestUtils`: `IScopeManagerMock`, `TimerProviderMock.CreateTimerProvider()` (fixed time) |
| A service with its queries, without a database | `TestRepositoryFactory` and `TestOperationContext` in `tests/Server/Api/Core` |
| Constraints, migrations, transactions, `ExecuteUpdate` | `tests/Server/Integration`: real PostgreSQL, one database per class |
| A storage provider | A subclass of `FileStorageProviderContractTests` |

- Call `TestOperationContext.ScopeTo(organizationId)` before reading. The organization filter is off while no organization is
  visible, so a test that forgets it passes without checking anything.
- The in-memory provider enforces no indexes or foreign keys.
- `ITimeProvider` is a parameter everywhere. Do not use `DateTime.Now` in a test.
- Integration tests are **skipped** without a server. Check that they ran before relying on them.
