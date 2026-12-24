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

public class QueryEcho
{
    public int Top { get; set; }
    public int Page { get; set; }
    public string? SortField { get; set; }
    public bool? IsAsc { get; set; }
    public string? Search { get; set; }
    public DateTime? StartDate { get; set; }
    public string? StartKind { get; set; }
    public DateTime? EndDate { get; set; }
    public string? EndKind { get; set; }
}
