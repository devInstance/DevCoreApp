using DevInstance.DevCoreApp.Server.Database.Core.Data;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace DevInstance.DevCoreApp.Server.Services.Core.ApiKeys;

public interface IApiKeyPermissionSnapshotService
{
    Task<List<string>> GetEffectivePermissionsAsync(Guid userProfileId, CancellationToken cancellationToken = default);
}
