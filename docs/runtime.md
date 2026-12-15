# Using cfgc in an application

Reference the `Cfgc` package. It targets .NET 8 and later.

## Adding cfgc to a host

```csharp
var builder = WebApplication.CreateBuilder(args);   // or Host.CreateApplicationBuilder(args)
builder.AddCfgc("MyApp");
```

This does three things:

- loads `MyApp.config.yaml`, `.config.yml` or `.config.json` from the application directory
  (`AppContext.BaseDirectory`);
- adds it to `builder.Configuration`;
- registers `ICompiledConfig` (and `CompiledConfig`) as singletons.

The application name is required. It locates the file and supplies `$(@appname)`.

Every value is then available through the usual APIs, with macros expanded on every read:

```csharp
var cs = builder.Configuration.GetConnectionString("Main");
builder.Services.Configure<MyAppOptions>(builder.Configuration.GetSection("MyApp"));
```

References resolve through the whole configuration stack. If `$(Secrets:DbPassword)` is defined in user secrets or
Key Vault, that value is used. **Order matters as usual**: sources added after cfgc override cfgc's values.

### Other hosting models

```csharp
// Generic host (IHostBuilder)
Host.CreateDefaultBuilder(args).UseCfgc("MyApp");

// No host
var config = CompiledConfig.Load("MyApp");
IConfiguration configuration = new ConfigurationBuilder().AddCfgc(config).Build();
services.AddCompiledConfig(config);
```

Without a host, a plain `ConfigurationBuilder` doesn't let cfgc see the other sources, so references resolve
against cfgc only. To resolve them through the final configuration, call `config.AttachTo(configuration)` once it
has been built.

### Options

```csharp
builder.AddCfgc("MyApp", new CompiledConfigOptions
{
    Path = "/etc/myapp",           // a file, or a directory containing MyApp.config.yaml
    Environment = "uat",           // instead of CFGC_ENV
});
```

If both `MyApp.config.yaml` and `MyApp.config.json` exist, loading fails. Delete the one you don't use.

## ICompiledConfig

```csharp
public interface ICompiledConfig
{
    string AppName { get; }
    string? FilePath { get; }
    string Environment { get; set; }
    bool IsLocked { get; }
    string[] GetAllEnvironments();
    string[] GetAllKeys();
    string? this[string key] { get; }
    string? GetValue(string key);
    T GetRootOptions<T>();
    T GetSectionOptions<T>(string? name = null);   // name defaults to typeof(T).Name
}
```

`CompiledConfig` also has `GetValue(environment, key)` to read another environment's value.

`GetRootOptions` and `GetSectionOptions` use the reflection-based configuration binder. In trimmed or Native AOT
applications, use `IConfiguration` with the
[configuration binding source generator](https://learn.microsoft.com/dotnet/core/extensions/configuration-generator)
instead.

## Environments

The environment is chosen when the configuration is loaded:

1. `CompiledConfigOptions.Environment`, if set;
2. otherwise the `CFGC_ENV` environment variable;
3. otherwise `default` (or, for a locked file, its locked environment).

An environment that doesn't exist is an error (`CfgcException`, code `CFGC3001`).

### Switching at runtime

```csharp
compiledConfig.Environment = "uat";
```

Every environment is kept in memory, and no files are re-read. Switching only changes which environment lookups use.
It also raises the standard configuration change notification, so `IOptionsMonitor<T>` and `IOptionsSnapshot<T>`
pick up the new values, and `IOptionsMonitor<T>.OnChange` callbacks run.

A locked configuration can't be switched to another environment.

## Overrides: CFGC_ environment variables

Any value can be overridden with an environment variable named `CFGC_` plus the full key, uppercased, with `:`
replaced by `_`:

| Key | Variable |
|---|---|
| `db:Password` | `CFGC_DB_PASSWORD` |
| `MyApp:UseFlop` | `CFGC_MYAPP_USEFLOP` |
| `Hosts:0` | `CFGC_HOSTS_0` |

- Only keys that exist in the configuration can be overridden.
- Overrides apply to the current environment, and are read every time a value is looked up.
- An override value can contain macros: `CFGC_DB_PASSWORD=$(Secrets:Db)`.
- Use uppercase names. Environment variables are case-sensitive on Linux.

## Bootstrap: setting ASPNETCORE_ENVIRONMENT from configuration

`CFGC_ENV` and `ASPNETCORE_ENVIRONMENT` are separate settings. `CFGC_ENV` selects a cfgc environment.
`ASPNETCORE_ENVIRONMENT` tells ASP.NET Core whether it is in `Development`, `Staging` or `Production` (developer
exception page, `appsettings.{Environment}.json`, and so on). cfgc never reads `ASPNETCORE_ENVIRONMENT`, but your
configuration can **set** it, so one variable (`CFGC_ENV`) controls both.

The catch is timing. `WebApplication.CreateBuilder` reads `ASPNETCORE_ENVIRONMENT` immediately, and the environment
can't be changed afterwards. Ordinary configuration is loaded too late, so cfgc provides `Bootstrap`, which runs before
the builder is created:

```yaml
# MyApp.def.yaml
default:
  AspNetCore:
    Environment: Development
uat:
  AspNetCore:
    Environment: Staging
prod:
  AspNetCore:
    Environment: Production
```

```csharp
using Gefvert.Cfgc;

CompiledConfig.Bootstrap("MyApp", "AspNetCore", "DotNet");   // before CreateBuilder

var builder = WebApplication.CreateBuilder(args);
builder.AddCfgc("MyApp");                                      // reuses the bootstrapped configuration
```

With `CFGC_ENV=uat`, `Bootstrap` sets `ASPNETCORE_ENVIRONMENT=Staging`, and ASP.NET Core starts in `Staging`.

- Only the sections you name are exported. Each key becomes an uppercase variable with `:` replaced by `_`:
  `AspNetCore:Environment` → `ASPNETCORE_ENVIRONMENT`, and `DotNet:Some:Setting` → `DOTNET_SOME_SETTING`.
- Values are fully expanded, and **overwrite** existing variables, including `Development` from
  `launchSettings.json`. To override an exported value, use a `CFGC_` variable: `CFGC_ASPNETCORE_ENVIRONMENT=...`.
- `CompiledConfig.Current` returns the bootstrapped configuration, and `AddCfgc` reuses it for the same application
  name.
- `GetExports(...)` returns the variables without setting them, if you want to inspect them.

Use `Bootstrap` only for settings that the host reads before configuration exists. Everything else should be read
through `IConfiguration`.

## Errors

Every cfgc failure throws `CfgcException`. Its `Diagnostic` property has a `Code`, such as `CFGC3001`, a `Message`
and, where known, a `Location`. The codes are listed in [the cfgc tool](cli.md#diagnostics).
