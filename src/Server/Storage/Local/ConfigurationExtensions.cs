using System.IO;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using DevInstance.DevCoreApp.Server.StorageProcessor.Core;
using DevInstance.DevCoreApp.Server.StorageProcessor.Local.Core;

namespace DevInstance.DevCoreApp.Server.StorageProcessor.Local
{
    public static class ConfigurationExtensions
    {
        public static void AddLocalFileStorage(this IServiceCollection services, IConfiguration configuration)
        {
            var storageConfig = new StorageConfiguration
            {
                Provider = "Local",
                // Default: outside wwwroot, so uploads are never served as static files.
                BasePath = configuration["StorageConfiguration:BasePath"] ?? Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "file-storage"),
                BaseUrl = configuration["StorageConfiguration:BaseUrl"]
            };
            services.AddScoped<IFileStorageProvider>(x => new LocalFileStorageProvider(storageConfig));
        }
    }
}
