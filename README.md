# cfgc

**cfgc** compiles environment-aware YAML or JSON configuration for .NET applications.

You write one definition file with every environment in it:

```yaml
# MyApp.def.yaml
include:
  - $/config/shared.yaml

default:
  db:
    Server: localhost
    User: root
    Password: secret
  ConnectionStrings:
    Main: Server=$(db:server); User=$(db:user); Password=$(db:password); Database=Member

uat:
  db:
    Server: SQLTEST
    User: testuser

prod:
  db:
    Server: SQLPROD
    User: realuser
    Password: set-by-release-pipeline
```

cfgc compiles it into a standalone `MyApp.config.yaml` on build, and your application reads it through the normal
`IConfiguration` APIs:

```csharp
var builder = WebApplication.CreateBuilder(args);
builder.AddCfgc("MyApp");

// With CFGC_ENV=uat: "Server=SQLTEST; User=testuser; Password=secret; Database=Member"
var connectionString = builder.Configuration.GetConnectionString("Main");
```

## Features

- **Environments**: `default` plus any number of named environments. Each one inherits from `default`, and the
  `CFGC_ENV` variable selects one. An unknown environment is always an error.
- **Includes**: share configuration between applications, with paths relative to the file or to the repository root
  (`$/`).
- **Macros**: `$(db:server)`, `$(@appname)`, `$(@env)`, `$(uat:db:server)`. These are evaluated each time a value is
  read, and can resolve against every configuration source, including user secrets, Key Vault and environment
  variables.
- **Overrides**: release pipelines override any value with `CFGC_` environment variables, e.g. `CFGC_DB_PASSWORD`.
- **Lock**: when you deploy, `cfgc lock` reduces the configuration to a single environment with every value
  evaluated.
- **HTML report**: a table of every value in every environment, so you can spot gaps.
- **First-class .NET**: works with `IConfiguration`, `IOptions<T>`/`IOptionsMonitor<T>` and dependency injection,
  and builds through MSBuild. Diagnostics use MSBuild's format, so they appear as normal build errors.

## Packages

| Package | Use it for |
|---|---|
| [`Gefvert.Cfgc`](https://www.nuget.org/packages/Gefvert.Cfgc) | Reading compiled configuration in your application. |
| [`Gefvert.Cfgc.Build`](https://www.nuget.org/packages/Gefvert.Cfgc.Build) | Compiling `.def.*` files on build and copying the output. No tool install needed. |
| [`Gefvert.Cfgc.Tool`](https://www.nuget.org/packages/Gefvert.Cfgc.Tool) | The `cfgc` command line tool (`update`, `lock`, `transform`). |

Native `cfgc` binaries for release pipelines without the .NET SDK are attached to each
[GitHub release](../../releases).

## Quick start

1. Add the packages:

   ```shell
   dotnet add package Gefvert.Cfgc
   dotnet add package Gefvert.Cfgc.Build
   ```

2. Create `MyApp.def.yaml` next to the project file, like the example above.

3. Load it at startup:

   ```csharp
   using Gefvert.Cfgc;

   // Optional: export AspNetCore:Environment as ASPNETCORE_ENVIRONMENT before the host starts.
   CompiledConfig.Bootstrap("MyApp", "AspNetCore");

   var builder = WebApplication.CreateBuilder(args);
   builder.AddCfgc("MyApp");
   ```

4. Build. `MyApp.config.yaml` and `MyApp.config.html` are generated next to the definition file, and
   `MyApp.config.yaml` is copied to the build output.

5. Run with `CFGC_ENV=uat` (or `prod`, ...) to select an environment.

## Documentation

- [Configuration files](docs/configuration-files.md): environments, merging, includes and file formats.
- [Macros](docs/macros.md): references, special macros and escaping.
- [Using cfgc in an application](docs/runtime.md): `IConfiguration`, `ICompiledConfig`, overrides and `Bootstrap`.
- [Build integration](docs/build-integration.md): the `Gefvert.Cfgc.Build` package.
- [The cfgc tool](docs/cli.md): `update`, `lock`, `transform` and diagnostics.
- [Deployment](docs/deployment.md): locking configuration in a release pipeline.

## License

MIT
