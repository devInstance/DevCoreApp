using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

public sealed record TokenOwnerVerification(TokenOwner? Owner, string? FailureReason)
{
    public bool Succeeded => Owner != null;
}
