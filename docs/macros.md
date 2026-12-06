# Macros

A value can reference other values with `$(...)`:

```yaml
default:
  db:
    Server: localhost
    User: root
  ConnectionStrings:
    Main: Server=$(db:server); User=$(db:user); Database=Member
```

## Evaluation

Macros are evaluated **when a value is read**, not when the file is compiled. If you switch environments at runtime,
or a value comes from another configuration source, every lookup still gets the current result. `cfgc lock` is the
exception: it evaluates macros once, at deploy time.

- Referenced values are expanded recursively.
- Circular references (`A` → `B` → `A`) are an error.
- A reference to a key that doesn't exist is **left in the text unchanged**. `cfgc update` warns about it. `cfgc lock`
  and `cfgc transform` also warn, or fail with `--fail-on-missing`.
- Lookups are case-insensitive.

## Key syntax

`:` is the separator, as in `IConfiguration`: `$(db:server)`.

`.` also works as a separator, so `$(db.server)` is the same as `$(db:server)`. Since key names can contain dots
(e.g. `Logging:LogLevel:Microsoft.AspNetCore`), every possible reading is tried:

- An expression that contains `:` is taken literally. `$(Logging:LogLevel:Microsoft.AspNetCore)` is the key with a
  dot in its last part.
- An expression without `:` matches whichever existing key fits.
  `$(Logging.LogLevel.Microsoft.AspNetCore)` finds `Logging:LogLevel:Microsoft.AspNetCore`.
- If more than one key fits, for example both `a:b` and `a.b` exist and you write `$(a.b)`, it is an error. Use `:` to
  say which one you mean.

## Special macros

| Macro | Value |
|---|---|
| `$(@appname)` | The application name, e.g. `MyApp`. **Never evaluated by `cfgc lock`**, since it depends on how the program starts. In `cfgc transform` and the HTML report, it defaults to the configuration file's name. |
| `$(@env)` | The current environment, e.g. `prod`. |
| `$(@key)` | The key the value belongs to, e.g. `Main`. |
| `$(@fullkey)` | The full key, e.g. `ConnectionStrings:Main`. |
| `$(uat:db:server)` | `db:server` in the `uat` environment. Used whenever the first part of the expression is an environment name. `$(@uat:db:server)` also works. |

An environment-qualified reference is fully expanded **in that environment**. Any macros inside the `uat` value are
evaluated as `uat`, including `$(@env)`. `CFGC_` overrides don't apply to it, because overrides belong to the current
environment.

## Escaping

`$$(` produces a literal `$(`:

```yaml
default:
  Note: Use $$(name) in templates    # Note is "Use $(name) in templates"
```

Escapes are matched left to right. `$$$(a)` is a `$` followed by the escape `$$(`, so it produces `$$(a)`.

A `$(` with no closing `)` is literal text.

## Where references are resolved

| Context | References resolve against |
|---|---|
| Application (`IConfiguration`) | The **whole configuration stack**: cfgc, `appsettings.json`, user secrets, Key Vault, environment variables and so on, with the usual precedence. `$(Secrets:DbPassword)` can come from Key Vault. |
| `ICompiledConfig` without a host | The cfgc file, plus `CFGC_` overrides. |
| `cfgc lock`, `cfgc transform` | The cfgc file, plus `CFGC_` overrides. |
| `cfgc update` and the HTML report | The cfgc file only. |

Because of this, a reference that `cfgc lock` can't resolve is left as a macro, so the application can still resolve
it at runtime from another source.

Environment-qualified references (`$(uat:...)`) always resolve against the cfgc file, since other configuration
sources have no environments.
