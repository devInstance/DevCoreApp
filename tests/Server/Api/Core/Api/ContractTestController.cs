using System;
using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Server.Services.Core.Exceptions;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Server.Api.Core.Middleware;
using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Exceptions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Api;

[Route("api/test")]
public class ContractTestController : ApiControllerBase
{
    [HttpGet("ok")]
    public ActionResult<ContractItem> GetOk() => HandleService(() => ServiceActionResult<ContractItem>.OK(
        new ContractItem { Name = "a", At = new DateTime(2026, 9, 25, 14, 30, 0, DateTimeKind.Utc) }));

    [HttpGet("null")]
    public ActionResult<ContractItem?> GetNull() => HandleService(() => ServiceActionResult<ContractItem?>.OK(null));

    [HttpGet("string")]
    public ActionResult<string> GetString() => HandleService(() => ServiceActionResult<string>.OK("Kanban"));

    [HttpGet("failed-validation")]
    public ActionResult<ContractItem> FailedValidation() => HandleService(() => ServiceActionResult<ContractItem>.Failed(
        new ServiceActionError { ErrorType = ServiceActionErrorType.Validation, Message = "Name is required", PropertyName = "Name" }));

    [HttpGet("failed-general")]
    public ActionResult<ContractItem> FailedGeneral() => HandleService(() => ServiceActionResult<ContractItem>.Failed("Rule broken"));

    [HttpGet("unauthorized")]
    public ActionResult<ContractItem> NotAuthorized() => HandleService(() => ServiceActionResult<ContractItem>.Unauthorized());

    [HttpGet("throws/{kind}")]
    public Task<ActionResult<ContractItem>> Throws(string kind) => HandleServiceAsync<ContractItem>(() => kind switch
    {
        "notfound" => throw new RecordNotFoundException("abc"),
        "business" => throw new BusinessRuleException("Cannot move under own child", "ParentId"),
        "coded" => throw new BadRequestException("Invalid link.").WithCode(ErrorCodes.InvalidResetLink, "a"),
        "forbidden" => throw new ForbiddenException("Not yours"),
        _ => throw new InvalidOperationException("secret connection string")
    });

    [HttpGet("escapes")]
    public ActionResult<ContractItem> Escapes() => throw new RecordNotFoundException("escaped");

    [HttpPost("validate")]
    public ActionResult<ContractItem> Validate([FromBody] ValidatedBody body) =>
        HandleService(() => ServiceActionResult<ContractItem>.OK(new ContractItem { Name = body.Name }));

    [HttpGet("query")]
    public ActionResult<QueryEcho> Query([FromQuery] DateRangeListQuery query) => HandleService(() => ServiceActionResult<QueryEcho>.OK(new QueryEcho
    {
        Top = query.Top,
        Page = query.Page,
        SortField = query.SortField,
        IsAsc = query.IsAsc,
        Search = query.Search,
        StartDate = query.StartDate,
        StartKind = query.StartDate?.Kind.ToString(),
        EndDate = query.EndDate,
        EndKind = query.EndDate?.Kind.ToString()
    }));
}
