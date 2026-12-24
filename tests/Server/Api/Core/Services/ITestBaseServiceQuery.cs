using DevInstance.DevCoreApp.Shared.Model.Core.Common;
using DevInstance.DevCoreApp.Server.Services;
using DevInstance.DevCoreApp.Server.Services.Core;
using DevInstance.DevCoreApp.Server.Services.Core.Authentication;
using DevInstance.DevCoreApp.Server.Database.Core.Data;
using DevInstance.DevCoreApp.Server.Database.Core.Models.Base;
using DevInstance.DevCoreApp.Shared.Utils.Core;
using DevInstance.LogScope;
using DevInstance.WebServiceToolkit.Common.Model;
using DevInstance.WebServiceToolkit.Common.Tools;
using DevInstance.WebServiceToolkit.Database.Queries;

namespace DevInstance.DevCoreApp.Server.Tests.Core.Services;

public interface ITestBaseServiceQuery : /*IModelQuery<TestBaseServiceEntity, ITestBaseServiceQuery>,*/
                                   IQSearchable<ITestBaseServiceQuery>,
                                    IQPageable<ITestBaseServiceQuery>
{

}
