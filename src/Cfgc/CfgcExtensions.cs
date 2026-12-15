using Gefvert.Cfgc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

// Extension methods live in the namespaces of the types they extend, so they are found without extra usings.

namespace Microsoft.Extensions.Configuration
{
    /// <summary>cfgc extensions for <see cref="IConfigurationBuilder"/>.</summary>
    public static class CfgcConfigurationBuilderExtensions
    {
        /// <summary>
        /// Adds <c>{appName}.config.yaml</c> (or <c>.json</c>) from the application directory. If
        /// <see cref="CompiledConfig.Bootstrap(string, string[])"/> was called for the same application, that
        /// configuration is reused.
        /// </summary>
        public static IConfigurationBuilder AddCfgc(this IConfigurationBuilder builder, string appName,
            CompiledConfigOptions? options = null) =>
            builder.AddCfgc(CfgcServiceCollectionExtensions.LoadOrReuse(appName, options));

        /// <summary>Adds an already loaded configuration.</summary>
        public static IConfigurationBuilder AddCfgc(this IConfigurationBuilder builder, CompiledConfig config) =>
            builder.Add(new CfgcConfigurationSource(config));
    }
}

namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>cfgc extensions for <see cref="IServiceCollection"/>.</summary>
    public static class CfgcServiceCollectionExtensions
    {
        /// <summary>Registers <see cref="ICompiledConfig"/> and <see cref="CompiledConfig"/> as singletons.</summary>
        public static IServiceCollection AddCompiledConfig(this IServiceCollection services, CompiledConfig config)
        {
            services.TryAddSingleton(config);
            services.TryAddSingleton<ICompiledConfig>(config);
            return services;
        }

        internal static CompiledConfig LoadOrReuse(string appName, CompiledConfigOptions? options)
        {
            var current = CompiledConfig.Current;
            if (current != null && options == null && string.Equals(current.AppName, appName, StringComparison.OrdinalIgnoreCase))
                return current;

            return CompiledConfig.Load(appName, options);
        }
    }
}

namespace Microsoft.Extensions.Hosting
{
    /// <summary>cfgc extensions for hosts.</summary>
    public static class CfgcHostExtensions
    {
        /// <summary>
        /// Adds the cfgc configuration for <paramref name="appName"/> to the host's configuration, and registers
        /// <see cref="ICompiledConfig"/>. References are resolved through the host's whole configuration.
        /// </summary>
        public static TBuilder AddCfgc<TBuilder>(this TBuilder builder, string appName, CompiledConfigOptions? options = null)
            where TBuilder : IHostApplicationBuilder
        {
            var config = CfgcServiceCollectionExtensions.LoadOrReuse(appName, options);
            builder.Configuration.AddCfgc(config);
            builder.Services.AddCompiledConfig(config);
            return builder;
        }

        /// <summary>
        /// Adds the cfgc configuration for <paramref name="appName"/> to a generic host
        /// (<see cref="IHostBuilder"/>), and registers <see cref="ICompiledConfig"/>.
        /// </summary>
        public static IHostBuilder UseCfgc(this IHostBuilder builder, string appName, CompiledConfigOptions? options = null)
        {
            var config = CfgcServiceCollectionExtensions.LoadOrReuse(appName, options);
            builder.ConfigureAppConfiguration((_, c) => c.AddCfgc(config));
            builder.ConfigureServices((context, services) =>
            {
                config.AttachTo(context.Configuration);
                services.AddCompiledConfig(config);
            });
            return builder;
        }
    }
}