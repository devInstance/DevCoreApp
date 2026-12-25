namespace DevInstance.DevCoreApp.Server.Database.Core.Data;

/// <summary>
/// Hands back an <see cref="IQueryRepository"/> that owns a fresh short-lived context — one
/// unit of work per logical operation. Blazor-facing services open one per method via
/// <c>await using var repo = RepositoryFactory.Create();</c> so concurrent components on a
/// circuit never share a context. See <c>src/Server/Database/UnitOfWork.md</c>.
/// </summary>
public interface IQueryRepositoryFactory
{
    IQueryRepository Create();

    /// <summary>
    /// A unit of work in system scope: the organization filter is off for this repository only.
    /// <para>
    /// For server work that spans organizations or runs before one is known, such as claiming background
    /// tasks or looking up an access token by its hash. Never use it to answer a user's query, and do the
    /// work for one organization in a normal unit of work.
    /// </para>
    /// </summary>
    IQueryRepository CreateSystem();
}
