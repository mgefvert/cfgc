# The cfgc tool

## Installing

The recommended setup is a **local tool**, pinned per repository:

```shell
dotnet new tool-manifest          # once per repository, creates .config/dotnet-tools.json
dotnet tool install Gefvert.Cfgc.Tool
```

Commit `.config/dotnet-tools.json`. After that, every developer and CI agent runs:

```shell
dotnet tool restore
dotnet cfgc update --recursive
```

Other options:

- Global install: `dotnet tool install --global Gefvert.Cfgc.Tool`, then run `cfgc`.
- One-off run (.NET 10 and later): `dnx Gefvert.Cfgc.Tool update`.
- **Native binaries** for machines without the .NET SDK, such as release agents, are attached to each GitHub
  release: `cfgc-win-x64.zip`, `cfgc-linux-x64.tar.gz`, `cfgc-linux-arm64.tar.gz` and `cfgc-osx-arm64.tar.gz`.

Every command reports diagnostics in MSBuild format and exits with `0` on success or `1` on errors.

## update

```
cfgc update [-r|--recursive] [-v|--verbose] [-d|--directory <dir>] [--no-html]
```

Compiles every `.def.yaml`, `.def.yml` and `.def.json` file in the current directory, or the one given with
`--directory`, into a `.config.*` file of the same format, plus a `.config.html` report.

- `--recursive` also searches subdirectories. It skips `bin`, `obj`, `node_modules` and directories whose names start
  with `.`.
- Every file written is logged. Files whose content hasn't changed are not rewritten.
- `--verbose` logs every step, including each include file.
- `--no-html` skips the report.

Macros are not evaluated, but every reference is checked: references to keys that don't exist are reported as
warnings.

## lock

```
cfgc lock [-r|--recursive] [-v|--verbose] [-d|--directory <dir>] [-e|--environment <env>] [--fail-on-missing]
```

Locks every `.config.*` file in the directory to a single environment, for deployment:

1. The environment, from `--environment` or `CFGC_ENV`, is merged with `default`.
2. `CFGC_` overrides are applied.
3. Every macro is evaluated, except `$(@appname)`. References that can't be resolved are left for runtime resolution,
   with a warning. With `--fail-on-missing` they are an error, and the file is not written.
4. All other environments are discarded.

Locking is destructive. To get all environments back, run `cfgc update` on a machine that has the definition files.
Locking an already locked file to the same environment is allowed and changes nothing. Locking it to a different
environment is an error.

Files that aren't cfgc configuration files are skipped, even when their names match `*.config.json` (for example
`jest.config.json`).

## transform

```
cfgc transform -c|--config <file> -f|--file <filespec> [-e|--environment <env>] [-r|--recursive]
               [-d|--directory <dir>] [--start <text>] [--end <text>] [--appname <name>] [--fail-on-missing]
```

Replaces macros in other files, such as front-end environment files, with configuration values:

```shell
cfgc transform -c MyApp.config.yaml -f 'environ*.ts' -e prod -r --start '${' --end '}'
```

```ts
export const environment = {
  apiVersion: '2',
  server: '${db:server}'      // becomes the prod value of db:server
};
```

- `--file` is a file name pattern with `*` and `?`, matched case-insensitively. It may include a directory
  (`src/environ*.ts`).
- `--start` and `--end` change the delimiters (the defaults are `$(` and `)`). The escape is the first character of the
  start token, doubled: `$${` for `${`. Values referenced from inside the configuration always use `$(...)`.
- Unknown references are **left untouched**, because template syntax like `${x}` or jQuery's `$(...)` is common in
  these files. With `--fail-on-missing` they are errors, and no files are written.
- `CFGC_` overrides are applied. `$(@appname)` defaults to the configuration file's name; use `--appname` to change
  it.
- Files are only rewritten if they change, and keep their encoding and byte order mark.

Transform is destructive: the original file is overwritten.

## Diagnostics

| Code | Meaning |
|---|---|
| `CFGC1001` | Syntax error in a YAML or JSON file. |
| `CFGC1002` | Invalid structure, e.g. an environment that isn't a section, or includes in a compiled file. |
| `CFGC1003` | Duplicate key (keys are case-insensitive). |
| `CFGC1004` | Invalid environment name. |
| `CFGC1005` | A section has the same name as an environment. |
| `CFGC1006` | Invalid key: empty, or containing `:`. |
| `CFGC1007` | File not found. |
| `CFGC2001` | Include file not found. |
| `CFGC2002` | Circular include. |
| `CFGC2003` | *Warning*: include path casing doesn't match the file on disk. |
| `CFGC2004` | `$/` was used, but no `ROOT` or solution file was found. |
| `CFGC2005` | *Warning*: a section was replaced by a value, or a value by a section. |
| `CFGC3001` | Unknown environment. |
| `CFGC3002` | Circular reference. |
| `CFGC3003` | Ambiguous reference, e.g. `$(a.b)` when both `a:b` and `a.b` exist. |
| `CFGC3004` | *Warning* (error with `--fail-on-missing`): reference to a key that doesn't exist. |
| `CFGC3005` | *Warning*: two keys map to the same `CFGC_` variable, or a key maps to the reserved `CFGC_ENV`. |
| `CFGC4001` | The configuration is locked to a different environment. |
| `CFGC4002` | I/O error. |
| `CFGC4003` | Invalid command line arguments. |
