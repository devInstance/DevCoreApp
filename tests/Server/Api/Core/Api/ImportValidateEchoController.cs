using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Services;
using DevInstance.DevCoreApp.Server.Api.Core.Controllers;
using DevInstance.DevCoreApp.Shared.Model.Core.ImportExport;
using DevInstance.DevCoreApp.Shared.TestUtils.Core;
using DevInstance.LogScope;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ClientImportExportService = DevInstance.DevCoreApp.Client.Services.Core.ImportExport.ImportExportService;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Api;

/// <summary>Binds <see cref="ImportValidateForm"/> exactly as the real action does and echoes it.</summary>
[Route("api/import-export")]
public class ImportValidateEchoController : ApiControllerBase
{
    [HttpPost("import/validate")]
    public ActionResult<ImportValidationResult> Validate([FromForm] ImportValidateForm form) =>
        HandleService(() => ServiceActionResult<ImportValidationResult>.OK(new ImportValidationResult
        {
            SessionId = $"{form.EntityType}|{form.OrganizationId ?? "(none)"}|{form.File.FileName}|{form.File.Length}|"
                + string.Join(";", form.Mappings.Select(m => $"{m.SourceColumnIndex}:{m.SourceColumnName}->{m.TargetField ?? "(none)"}"))
        }));
}
