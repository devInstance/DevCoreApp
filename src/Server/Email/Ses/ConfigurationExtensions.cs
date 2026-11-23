using Amazon;
using Amazon.SimpleEmailV2;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

using DevInstance.DevCoreApp.Server.EmailProcessor.Core;
using DevInstance.DevCoreApp.Server.EmailProcessor.Ses.Core;

namespace DevInstance.DevCoreApp.Server.EmailProcessor.Ses
{
    public static class ConfigurationExtensions
    {
        /// <summary>
        /// Registers <see cref="SesEmailProvider"/> from the <c>EmailConfiguration</c> section:
        /// <c>Region</c>, <c>ConfigurationSetName</c> and <c>ServiceUrl</c>, all optional.
        /// Credentials come from the AWS default chain (instance/task role, environment variables,
        /// shared profile) and are never read from configuration. The sender is
        /// <c>EmailConfiguration:FromEmail</c>, which must be (or belong to a domain) verified in SES.
        /// </summary>
        public static void AddSesEmail(this IServiceCollection services, IConfiguration configuration)
        {
            var section = configuration.GetSection("EmailConfiguration");
            var options = new SesEmailOptions
            {
                Region = NullIfEmpty(section["Region"]),
                ConfigurationSetName = NullIfEmpty(section["ConfigurationSetName"]),
                ServiceUrl = NullIfEmpty(section["ServiceUrl"])
            };

            services.AddSingleton(options);
            services.AddSingleton<IAmazonSimpleEmailServiceV2>(_ => CreateClient(options));
            services.AddSingleton<IEmailProvider, SesEmailProvider>();
        }

        private static IAmazonSimpleEmailServiceV2 CreateClient(SesEmailOptions options)
        {
            var config = new AmazonSimpleEmailServiceV2Config();

            if (options.ServiceUrl != null)
            {
                config.ServiceURL = options.ServiceUrl;
                config.AuthenticationRegion = options.Region ?? "us-east-1";
            }
            else if (options.Region != null)
            {
                config.RegionEndpoint = RegionEndpoint.GetBySystemName(options.Region);
            }

            return new AmazonSimpleEmailServiceV2Client(config);
        }

        private static string? NullIfEmpty(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
}
