using System.Diagnostics;
using DevInstance.LogScope;
using DevInstance.DevCoreApp.Server.Api.Core.Middleware;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog.Context;

namespace DevInstance.DevCoreApp.Server.Api.Core.Mcp;

/// <summary>
/// Wraps every <c>tools/call</c>: refuses an unauthenticated caller, maps exceptions to clean tool
/// errors (<see cref="McpToolErrors"/>), and writes exactly one log entry per invocation.
///
/// Two hooks, because the SDK refuses some calls before any call-tool filter runs: the
/// <c>[Authorize]</c> check on a tool and an unknown tool name are answered as JSON-RPC errors
/// ahead of the request-filter pipeline. <see cref="WrapToolCall"/> (a call-tool filter) handles
/// every call that reaches the tool; <see cref="WrapIncomingMessage"/> (an incoming message filter)
/// sees every <c>tools/call</c> message and logs the ones the first never saw as
/// <see cref="OutcomeRejected"/>. They share a flag through the message's <c>Items</c>.
///
/// The entry goes through LogScope like the rest of the server, with <c>UserId</c> and
/// <c>OrganizationId</c> pushed as Serilog properties — the same names the production
/// <c>ApplicationLogs</c> sink writes to its own columns (see <c>SerilogConfiguration</c>), so
/// tool calls are queryable by user and organization next to every other request. It records the
/// tool name, outcome and duration; never the arguments or the result.
/// </summary>
public sealed class McpToolInvocationFilter
{
    public const string ToolNameProperty = "McpTool";
    public const string DurationProperty = "McpDurationMs";
    public const string OutcomeProperty = "McpOutcome";

    public const string OutcomeSuccess = "Success";
    public const string OutcomeToolError = "ToolError";
    /// <summary>Refused by the SDK before the tool ran: not authorized, unknown tool or malformed call.</summary>
    public const string OutcomeRejected = "Rejected";

    private const string LoggedItemKey = "DevCore.Mcp.InvocationLogged";

    private readonly IScopeLog log;

    public McpToolInvocationFilter(IScopeManager logManager)
    {
        log = logManager.CreateLogger(this);
    }

    public McpRequestHandler<CallToolRequestParams, CallToolResult> WrapToolCall(
        McpRequestHandler<CallToolRequestParams, CallToolResult> next)
    {
        return async (context, cancellationToken) =>
        {
            var toolName = context.Params?.Name ?? "(unknown)";
            var caller = ResolveCaller(context.Services);
            var stopwatch = Stopwatch.StartNew();
            context.Items[LoggedItemKey] = true;

            using var toolProperty = LogContext.PushProperty(ToolNameProperty, toolName);

            // Defence in depth: the endpoint already demands an authenticated user
            // (IMcpEndpointAuthentication), but a replaced hook must not be able to run tools
            // anonymously: the services below would then run without a user or an organization.
            if (context.User?.Identity?.IsAuthenticated != true)
            {
                Write(toolName, caller, stopwatch, "Unauthenticated", isUnexpected: false, exception: null);
                return McpToolErrors.Error(McpToolErrors.AuthenticationRequiredMessage);
            }

            try
            {
                var result = await next(context, cancellationToken);
                Write(toolName, caller, stopwatch, result.IsError == true ? OutcomeToolError : OutcomeSuccess, false, null);
                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                Write(toolName, caller, stopwatch, "Cancelled", false, null);
                throw;
            }
            catch (Exception ex)
            {
                var mapped = McpToolErrors.ToResult(ex, caller.CorrelationId);
                if (mapped is null)
                {
                    // Protocol-level (malformed arguments): the SDK answers it as a JSON-RPC error,
                    // which carries no server internals.
                    Write(toolName, caller, stopwatch, OutcomeRejected, false, null);
                    throw;
                }

                var (result, classification) = mapped.Value;
                Write(toolName, caller, stopwatch, classification.Kind, classification.IsUnexpected, ex);
                return result;
            }
        };
    }

    public McpMessageHandler WrapIncomingMessage(McpMessageHandler next)
    {
        return async (context, cancellationToken) =>
        {
            if (context.JsonRpcMessage is not JsonRpcRequest { Method: RequestMethods.ToolsCall } request)
            {
                await next(context, cancellationToken);
                return;
            }

            var stopwatch = Stopwatch.StartNew();
            try
            {
                await next(context, cancellationToken);
            }
            finally
            {
                if (!context.Items.ContainsKey(LoggedItemKey))
                {
                    var toolName = ReadToolName(request) ?? "(unknown)";
                    using var toolProperty = LogContext.PushProperty(ToolNameProperty, toolName);
                    Write(toolName, ResolveCaller(context.Services), stopwatch, OutcomeRejected, false, null);
                }
            }
        };
    }

    private static string? ReadToolName(JsonRpcRequest request)
    {
        try
        {
            return request.Params?["name"]?.GetValue<string>();
        }
        catch (Exception)
        {
            return null;
        }
    }

    private void Write(string toolName, Caller caller, Stopwatch stopwatch, string outcome, bool isUnexpected, Exception? exception)
    {
        var elapsed = stopwatch.ElapsedMilliseconds;
        using var userProperty = LogContext.PushProperty("UserId", caller.UserId);
        using var organizationProperty = LogContext.PushProperty("OrganizationId", caller.OrganizationId);
        using var durationProperty = LogContext.PushProperty(DurationProperty, elapsed);
        using var outcomeProperty = LogContext.PushProperty(OutcomeProperty, outcome);

        var message = $"MCP tool '{toolName}' {outcome} in {elapsed} ms " +
                      $"[UserId={caller.UserId?.ToString() ?? "-"} OrganizationId={caller.OrganizationId?.ToString() ?? "-"} " +
                      $"CorrelationId={caller.CorrelationId ?? "-"}]";

        if (isUnexpected)
        {
            // Server log only — the client got McpToolErrors.UnexpectedMessage and the reference.
            log.E($"{message}: {exception}");
        }
        else if (outcome == OutcomeSuccess)
        {
            log.I(message);
        }
        else
        {
            log.W(exception == null ? message : $"{message}: {exception.GetType().Name}");
        }
    }

    private readonly record struct Caller(Guid? UserId, Guid? OrganizationId, string? CorrelationId);

    /// <summary>
    /// Who is calling, for the log. Never lets a failure here fail the tool call: an unresolvable
    /// caller is logged as "-".
    /// </summary>
    private static Caller ResolveCaller(IServiceProvider? services)
    {
        if (services == null)
        {
            return default;
        }

        var correlationId = services.GetService<IHttpContextAccessor>()?.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string;
        try
        {
            var operation = services.GetService<IOperationContext>();
            return new Caller(operation?.UserId, operation?.PrimaryOrganizationId, correlationId ?? operation?.CorrelationId);
        }
        catch (Exception)
        {
            return new Caller(null, null, correlationId);
        }
    }
}
