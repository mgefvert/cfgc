# Deployment

A typical setup:

1. **Build**: `Gefvert.Cfgc.Build` compiles `MyApp.def.yaml` into `MyApp.config.yaml`, which goes into the build and publish
   output. It contains every environment, with macros unevaluated.
2. **Release**: the pipeline sets secrets as `CFGC_` variables and locks the published configuration to the target
   environment.
3. **Run**: the application loads the locked file. Only the locked environment is present and its values are final,
   apart from `$(@appname)` and any references left for runtime resolution.

## Example release step

```shell
export CFGC_DB_PASSWORD="$PROD_DB_PASSWORD"         # from the pipeline's secret store
cfgc lock --directory ./publish --environment prod --fail-on-missing
```

The `cfgc` binary can come from the native release downloads, so no SDK is needed, or from `dotnet tool restore`.

Locking is optional. An unlocked file works fine: set `CFGC_ENV=prod` and the `CFGC_` overrides in the application's
environment instead. Locking has two advantages:

- the deployed file contains only the values for its environment, with secrets already applied;
- the application can't accidentally run as another environment. A locked file refuses any other `CFGC_ENV`.

## Secrets

- **Don't check in production credentials.** Inject them with `CFGC_` variables, or keep them in a secret store such
  as Key Vault and reference them, e.g. `$(Secrets:DbPassword)`. This also means a stray `CFGC_ENV=prod` on a
  developer machine can't connect to production.
- Test environment credentials in the definition file are a judgment call. They end up in the compiled file and in
  the HTML report.
- Never deploy or commit `.config.html`. `Gefvert.Cfgc.Build` keeps it out of the build and publish output, but you still need
  to add it to `.gitignore` yourself.

## Front-end files

For JavaScript or TypeScript environment files, run `cfgc transform` against the configuration in the release step.
See [the cfgc tool](cli.md#transform).
