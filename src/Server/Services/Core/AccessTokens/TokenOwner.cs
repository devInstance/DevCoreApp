using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using DevInstance.BlazorToolkit.Tools;
using DevInstance.DevCoreApp.Server.Database.Core.Models;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using Microsoft.AspNetCore.Identity;

namespace DevInstance.DevCoreApp.Server.Services.Core.AccessTokens;

/// <summary>The owner of a bearer token, once verified: who it authenticates as.</summary>
public sealed record TokenOwner(Guid ApplicationUserId, string UserName, IReadOnlyList<string> Roles);
