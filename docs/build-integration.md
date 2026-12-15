# Build integration

The `Gefvert.Cfgc.Build` package compiles definition files as part of every build:

```xml
<ItemGroup>
  <PackageReference Include="Gefvert.Cfgc" Version="x.y.z" />
  <PackageReference Include="Gefvert.Cfgc.Build" Version="x.y.z" PrivateAssets="all" />
</ItemGroup>
```

It contains the cfgc tool itself and runs it with `dotnet`. Nothing has to be installed globally or added to the
`PATH`, so it works the same on developer machines and CI agents.

## What it does

On every build (but not on IDE design-time builds):

1. Runs `cfgc update --recursive` on the project directory, which compiles every `*.def.yaml`, `*.def.yml` and
   `*.def.json` file. Unchanged output files are not rewritten.
2. Copies every `X.config.*` that has an `X.def.*` to the build output and to the publish output.
3. Makes sure `*.def.*` and `*.config.html` files are **never** copied to the build or publish output. This includes
   Web SDK projects, which would otherwise publish every `.json` file.

Errors and warnings appear as normal build diagnostics, with file and line:

```
MyApp.def.yaml(12,5): error CFGC1003: Duplicate key 'Server' (keys are case-insensitive).
MyApp.def.yaml(20,13): warning CFGC3004: 'ConnectionStrings:Main' references $(db:pasword), which does not exist (environment 'default').
```

## Properties

| Property | Default | Effect |
|---|---|---|
| `CfgcEnabled` | `true` | `false` turns everything off. |
| `CfgcHtml` | `true` | `false` skips the `.config.html` report. |
| `CfgcCopyToOutput` | `true` | `false` compiles but doesn't copy `.config.*` to the output. |
| `CfgcUpdateArguments` | | Extra arguments for `cfgc update`, e.g. `-v`. |
| `CfgcDotnetPath` | `$(DOTNET_HOST_PATH)`, or `dotnet` | The `dotnet` executable used to run the tool. |
| `CfgcToolPath` | the bundled tool | Run a different `Cfgc.Tool.dll`. |

For example, to skip the report on CI:

```xml
<PropertyGroup Condition="'$(CI)' == 'true'">
  <CfgcHtml>false</CfgcHtml>
</PropertyGroup>
```

## Without the package

If you'd rather not use `Gefvert.Cfgc.Build`, run the tool yourself before building, and copy the output in the project file:

```shell
dotnet tool restore
dotnet cfgc update --recursive
dotnet build
```

```xml
<ItemGroup>
  <None Update="MyApp.config.yaml" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
</ItemGroup>
```
