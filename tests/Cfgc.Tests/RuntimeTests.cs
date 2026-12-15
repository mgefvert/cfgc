using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Gefvert.Cfgc.Tests;

[TestClass]
public sealed class RuntimeTests
{
    private const string Config = """
        default:
          Db:
            Server: localhost
            Name: $(@appname)Db
          ConnectionStrings:
            Main: Server=$(db:server);Database=$(db:name);Password=$(Secrets:DbPassword)
          MyApp:
            Retries: 3
            Hosts: [a, b]
          Secrets:
            DbPassword: not-set
        uat:
          Db:
            Server: SQLTEST
          MyApp:
            Retries: 5
        """;

    private static CompiledConfig Create(params (string, string)[] variables) =>
        CompiledConfig.Parse("MyApp", Config, options: new CompiledConfigOptions { GetEnvironmentVariable = Yaml.Variables(variables) });

    public sealed class MyAppOptions
    {
        public int Retries { get; set; }
        public List<string> Hosts { get; set; } = [];
    }

    [TestMethod]
    public void IConfiguration_lookups_expand_macros()
    {
        var configuration = new ConfigurationBuilder().AddCfgc(Create()).Build();

        Assert.AreEqual("Server=localhost;Database=MyAppDb;Password=not-set", configuration.GetConnectionString("Main"));
        Assert.AreEqual("localhost", configuration["db:server"]);
        Assert.AreEqual(3, configuration.GetValue<int>("MyApp:Retries"));
        CollectionAssert.AreEquivalent(new[] { "Db", "ConnectionStrings", "MyApp", "Secrets" },
            configuration.GetChildren().Select(x => x.Key).ToArray());

        var options = configuration.GetSection("MyApp").Get<MyAppOptions>()!;
        Assert.AreEqual(3, options.Retries);
        CollectionAssert.AreEqual(new[] { "a", "b" }, options.Hosts);
    }

    [TestMethod]
    public void References_resolve_through_the_whole_configuration_stack()
    {
        var manager = new ConfigurationManager();
        manager.AddCfgc(Create());
        manager.AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:DbPassword"] = "from-key-vault" });

        Assert.AreEqual("Server=localhost;Database=MyAppDb;Password=from-key-vault", manager.GetConnectionString("Main"));
    }

    [TestMethod]
    public void Changing_environment_reloads_and_notifies()
    {
        var config = Create();
        var configuration = new ConfigurationBuilder().AddCfgc(config).Build();

        var services = new ServiceCollection()
            .Configure<MyAppOptions>(configuration.GetSection("MyApp"))
            .BuildServiceProvider();
        var monitor = services.GetRequiredService<IOptionsMonitor<MyAppOptions>>();
        Assert.AreEqual(3, monitor.CurrentValue.Retries);

        var changes = 0;
        using var _ = monitor.OnChange(_ => changes++);

        config.Environment = "uat";

        Assert.AreEqual(1, changes);
        Assert.AreEqual(5, monitor.CurrentValue.Retries);
        Assert.AreEqual("SQLTEST", configuration["Db:Server"]);
        StringAssert.Contains(configuration.GetConnectionString("Main"), "Server=SQLTEST");

        Assert.ThrowsExactly<CfgcException>(() => config.Environment = "nope");
        Assert.AreEqual("uat", config.Environment);
    }

    [TestMethod]
    public void CFGC_overrides_are_visible_through_IConfiguration()
    {
        var configuration = new ConfigurationBuilder().AddCfgc(Create(("CFGC_SECRETS_DBPASSWORD", "pw"), ("CFGC_ENV", "uat"))).Build();
        Assert.AreEqual("Server=SQLTEST;Database=MyAppDb;Password=pw", configuration.GetConnectionString("Main"));
    }

    [TestMethod]
    public void ICompiledConfig_helpers()
    {
        ICompiledConfig config = Create();

        Assert.AreEqual("MyApp", config.AppName);
        CollectionAssert.AreEqual(new[] { "default", "uat" }, config.GetAllEnvironments());
        CollectionAssert.Contains(config.GetAllKeys(), "MyApp:Hosts:1");
        Assert.AreEqual("MyAppDb", config["db:name"]);
        Assert.AreEqual(3, config.GetSectionOptions<MyAppOptions>("MyApp").Retries);
        Assert.AreEqual(0, config.GetSectionOptions<MyAppOptions>("Missing").Retries);
    }

    [TestMethod]
    public void Host_builder_registers_the_configuration_and_ICompiledConfig()
    {
        using var dir = new TempDir();
        dir.File("MyApp.config.yaml", Config);

        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        builder.AddCfgc("MyApp", new CompiledConfigOptions { Path = dir.Path, GetEnvironmentVariable = _ => null });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["Secrets:DbPassword"] = "user-secret" });

        using var host = builder.Build();
        var compiled = host.Services.GetRequiredService<ICompiledConfig>();
        var configuration = host.Services.GetRequiredService<IConfiguration>();

        Assert.AreEqual(Path.Combine(dir.Path, "MyApp.config.yaml"), compiled.FilePath);
        Assert.AreEqual("Server=localhost;Database=MyAppDb;Password=user-secret", configuration.GetConnectionString("Main"));
        Assert.AreEqual("Server=localhost;Database=MyAppDb;Password=user-secret", compiled["ConnectionStrings:Main"]);
    }

    [TestMethod]
    public void Bootstrap_exports_sections_as_environment_variables()
    {
        using var dir = new TempDir();
        dir.File("BootApp.config.yaml", """
            default:
              CfgcTestHost:
                Environment: Development
                Nested:
                  Setting: $(@env)-$(@appname)
              Other:
                Value: x
            uat:
              CfgcTestHost:
                Environment: Staging
            """);

        try
        {
            var config = CompiledConfig.Bootstrap("BootApp",
                new CompiledConfigOptions { Path = dir.Path, Environment = "uat", GetEnvironmentVariable = _ => null },
                "CfgcTestHost");

            Assert.AreSame(config, CompiledConfig.Current);
            Assert.AreEqual("Staging", Environment.GetEnvironmentVariable("CFGCTESTHOST_ENVIRONMENT"));
            Assert.AreEqual("uat-BootApp", Environment.GetEnvironmentVariable("CFGCTESTHOST_NESTED_SETTING"));
            Assert.IsNull(Environment.GetEnvironmentVariable("OTHER_VALUE"));
        }
        finally
        {
            Environment.SetEnvironmentVariable("CFGCTESTHOST_ENVIRONMENT", null);
            Environment.SetEnvironmentVariable("CFGCTESTHOST_NESTED_SETTING", null);
        }
    }

    [TestMethod]
    public void Load_reports_missing_or_ambiguous_files()
    {
        using var dir = new TempDir();
        Assert.AreEqual("CFGC1007", Assert.ThrowsExactly<CfgcException>(() => CompiledConfig.Load("Nope", dir.Path)).Diagnostic.Code);

        dir.File("Two.config.yaml", "default: {}\n");
        dir.File("Two.config.json", "{}");
        StringAssert.Contains(Assert.ThrowsExactly<CfgcException>(() => CompiledConfig.Load("Two", dir.Path)).Message, "More than one");
    }
}
