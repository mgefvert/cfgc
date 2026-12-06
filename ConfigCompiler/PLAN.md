# ConfigCompiler

The purpose of this is to create a library and a dotnet tool for compiling configuration files.

It should work both with JSON and YAML.

## Inputs and outputs

The input file should be a file named MyApp.def.yaml, where MyApp is the name of the targeted application.

There should be two output files:
 - MyApp.config.yaml or MyApp.config.json, that contains the compiled configuration.
 - MyApp.config.html, which lists all the configuration, all expanded values (we'll get to that), in every environment.

The HTML file can be skipped if not wanted; it's for a developer to examine the configuration in each environment and ensure that no
gaps exist.

The .def.yaml file does not get deployed, only the .config.yaml file does.

## Environments

Each .def.yaml file (and also include files) looks like this.

    default:
        db:
            Server:   localhost
            User:     root
            Password: secret
        ConnectionStrings:
            MemberContext: Server=$(db.server); User=$(db.root); Password=$(db.password); Database=Member
        MyApp:
            UseFlip: true
            UseFlop: false

    uat:
        db:
            Server:   SQLTEST
            User:     testuser
            Password: secretpassword123!

    prod:
        db:
            Server:   SQLPROD
            User:     realuser
            Password: invalid-set-by-release-pipeline

Each top-level key defines an environment. The default environment gets "inherited" by each specific environment, uat, prod, etc.
So if I run in the default environment, my MemberContext connection string would be

    Server=localhost; User=root; Password=secret; Database=Member

whereas if I ran it in prod, it would be

    Server=SQLPROD; User=realuser; Password=invalid-set-by-release-pipeline; Database=Member

It should be possible to programmatically switch environments by setting CurrentEnvironment. It should also inspect the application
environment variable `CFGC_ENV` which may be set to "prod", "uat", etc. This causes key lookups to select the currently selected
environment.

## Includes

Any .config.yaml file can include other files, like this:

    include:
        - core.yaml
        - ../globals.yaml
        - $/config/connectionstrings.yaml

These need to applied in order, before any of the keys in the file - so the current file can override them. Worth noting is that
include files may also have include files, so we have to guard against cyclic references; and all includes still have to be applied
in order.

$ in this case should resolve to the "root" directory; this can be applied in two different ways. You can either create a file
named ROOT somewhere in the parent directories, or you could go by the current solution file and make things relative to that.
The solution should be a fallback if there isn't a ROOT file available.

## Environment overrides

It is worth noting aside from the CFGC_ENV variable, that the application environment should be able to provide overrides for values,
such as the prod database password above. Release pipelines, execution environments and so on must be able to provide replacements
for key values; in this case, they should be labeled CFGC_variable, e.g. CFGC_DB_SERVER, CFGC_MYAPP_USEFLOP etc. This also makes it
tricky to use pure arrays, which is why the recommendation is to always use named keys instead of arrays, as far as possible.

This should also apply in reverse:

    default:
        AspNetCore:
            Environment: Development

    uat:
        AspNetCore:
            Environment: Staging

    prod:
        AspNetCore:
            Environment: Production

With `CFGC_ENV=uat`, this should set `ASPNETCORE_ENVIRONMENT=Staging` in such a way as to cause ASP.NET to pick it up
on application startup and cause appropriate action to be taken. 

Section and key lookup is case-insensitive. Exported names are uppercase, with the section prefix and each `:`
replaced by a single underscore: `AspNetCore:Environment` becomes `ASPNETCORE_ENVIRONMENT`, and
`DotNet:Some:Setting` becomes `DOTNET_SOME_SETTING`.

## The macro language

As noted, you can write $(...) to reference another key. This is handy in order to define certain overrides which can be
composed into connection strings and so on. Note that both syntaxes are fully valid: $(db.server) works as well as $(db:server).

These macros are always evaluated lazily, meaning that unless we do a "cfgc lock" operation as described below, the macros
are always evaluated at fetch time, so even with changing environment strings at runtime, we should be able to compose variables
directly.

There are a few special macros:

 - `$(@appname)` gives you the name of the current application (e.g. "MyApp"). Note that this must *never* be statically compiled as it
   depends on the initialization at program startup.
 - `$(@key)` will expand to the current key; like `MemberContext` or similar.
 - `$(@fullkey)` will expand to the full key, e.g. `ConnectionStrings:MemberContext`.
 - `$(@env)` will expand to the currently applied environment.
 - `$(@uat:db:server)` will fetch the db:server value specifically for the uat environment.

It is recommended that prod credentials never be checked in, partly because it's good security, but also because we never want to
accidentally run a program against production server with a stray CFGC_ENV=prod.

# Compilation

As part of the build process, all .def.yaml or .def.json files need to compiled. This means running `cfgc update` as outlined below;
it will search for the current .def.yaml file and compile it into a .config.yaml file. The .config.yaml file should always be deployed
with the application; the .def.yaml file should never be deployed.

The main purpose of running the update step is to evaluate all the include files and produce a single, standalone .config.yaml file
that contains all the keys and values. The macros are still not evaluated; this is done either in the lock step, or dynamically at
runtime by the program.

A .config.html file is produced adjacent to the .config.yaml file; this contains all the environments as columns, and all key values
as rows. Sections like ConnectionStrings and grouped together with minor spacing around them to provide an easier overview. The text is
small (tiny) but legible, and long URLs or other long values are broken up as needed by forcing <wbr/> hidden line breaks into them.
The current row should be highlighted as we hover over it. There should also be a highlighting step for values that are different from
the default: Values in environments that differ from the default should have a white background, values that are the same as the default
should be slightly dim or grayed to indicate "no change".

# The programmatic interface

The cfgc system should work seamlessly with IConfiguration and the regular .NET patterns for configuration. All configuration values
should be accessible through the normal get, getsection, and bind operations. In this case, every fetch should evaluate the macros
and expand them fully.

The extension method that initializes the config system must take the current AppName as a parameter. This will initialize the @Appname
macro, as well as a property - which is why $(@appname) must never be locked.

There should also be another class injected into the DI context: ICompiledConfig, which provides a few easy access methods:

 - `string Environment { get; set; }` - gets or sets the current environment.
 - `string[] GetAllEnvironments()` - gets a list of all environments
 - `string[] GetAllKeys()` - gets all keys
 - `T GetRootOptions<T>()` - gets the current root config as a typed object
 - `T GetSectionOptions<T>(string? name = null)` - gets a named subsection config as a typed object
 - 

# The cfgc application

The cfgc application is ...

QUESTION: Should this be a freestanding executable, a `dotnet cfgc` command, or both? We need it both in development and production
environments. Research what is the best approach.

## update

The update command looks like as follows:

    cfgc update [-r|--recursive] [-v|--verbose] [-d|--directory <dir>] [--no-html]

This searches the current directory, or a specified directory with -d or --directory, for any .def.yaml or .def.json file that may need
to be updated and recompiled into proper .config.yaml files.

A .def.json file will always produce a .config.json file; a .def.yaml file will always produce a .config.yaml file.

--recursive operates on all directories recursively.

The program should log all the files it transforms. If a file becomes identical as the saved one, the file will not be updated.

--verbose describes each action in detail, including all the include files it processes.

QUESTION: What is the best way to automatically inject it into the build process? In previous development, we've simply run

    <Target Name="UpdateConfigFiles" BeforeTargets="Build">
        <Exec Command="cfgc update" IgnoreExitCode="true"/>
    </Target>

...but this does generate a lot of error messages in CI/CD environments. Generally we use a global `cfgc update --recursive` transform
as part of the build step; as the CI/CD build doesn't always know what to do with the `cfgc` command.

QUESTION: Is it possible to automatically register .config.yaml output files as "copy to output directory on build"?

## lock

The lock command locks down a specific .config.yaml file into a single environment. This is useful on deployment, where we can lock
configuration to uat, prod, staging etc and discard all other values. lock also evaluates all macros statically, which is why it also
takes care to examine the current application environment. Typically release pipelines will inject override configuration as environment
variables, and these are included in the lock step to produce a final, deployed version. As noted before, the $(@appname) macro will
still be lazily evaluated.

    cfgc lock [-r|--recursive] [-v|--verbose] [-d|--directory <dir>] [-e|--environment <env>]

Same as the update command, this operates on the current or given directory, possibly recursively, and it expects either `-e name` to
set the environment, or CFGC_ENV set to an environment. The resulting .config.yaml file will from that point on only have a default:
environment in the file; to know the specific environment, you can easily include a setting like

    default:
        MyApp:
            env: $(@env)

This will be transformed to the name of the locked environment and "frozen in time".

Note that this is a destructive operation and destroys the other environments in the config file. However, it can be easily restored
by running the update command again (on a dev machine).

## transform

The transform command transforms other files (e.g. JavaScript files or other files with macros in them) using the currently selected
configuration.

    cfgc transform -c|--config <cfgfile> -f|--file <filespec> [-e|--environment <env>] [-r|--recursive] \  
                   [--start <text>] [--end <text>] [--fail-on-missing]

For instance:

    cfgc transform -c MyApp.config.yaml -f 'environ*.json' -e prod -r --start '${' --end '}'

This will load the selected configuration file, search for all files named environ*.json recursively from the current directory,
will select the "prod" environment, use ${...} as the syntax instead of the default $(...) syntax, and replace all macros it finds
in those files with the evaluated configuration values. The --start and --end overrides the start and end token syntax; and
--fail-on-missing produces an error with an errorlevel 1 if any configuration value is missing (key doesn't exist, the value can still
be blank).

This enables you to have configuration like

    export const environment = {
      apiVersion: '2',
      server: '$(db:server)'
    }

and have cfgc automatically inject the appropriate configuration into the .js file.

Note that this is also a destructive operation.
