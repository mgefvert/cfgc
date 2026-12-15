using System.CommandLine;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Operations;

namespace Gefvert.Cfgc.Tool;

internal static class Program
{
    private static int Main(string[] args)
    {
        var result = BuildCommand().Parse(args);
        if (result.Errors.Count > 0)
        {
            // Report argument errors in MSBuild format too, so they are visible when run from a build.
            foreach (var error in result.Errors)
                Console.Error.WriteLine((string?)new Diagnostic(DiagnosticSeverity.Error, "CFGC4003", error.Message).ToString());
            Console.Error.WriteLine("Run 'cfgc --help' for usage.");
            return 1;
        }

        return result.Invoke();
    }

    internal static RootCommand BuildCommand()
    {
        var root = new RootCommand("cfgc: compiles environment-aware YAML/JSON configuration.");
        root.Subcommands.Add(UpdateCommand());
        root.Subcommands.Add(LockCommand());
        root.Subcommands.Add(TransformCommand());
        return root;
    }

    private static Command UpdateCommand()
    {
        var recursive = Recursive();
        var verbose = Verbose();
        var directory = Directory();
        var noHtml = new Option<bool>("--no-html") { Description = "Do not write the .config.html report." };

        var command = new Command("update", "Compile .def.yaml/.def.json files into .config.yaml/.config.json files.")
        {
            recursive, verbose, directory, noHtml,
        };

        command.SetAction(result => Execute(result.GetValue(verbose), log =>
            UpdateOperation.Run(new UpdateOptions(
                result.GetValue(directory) ?? ".",
                result.GetValue(recursive),
                Html: !result.GetValue(noHtml)), log)));

        return command;
    }

    private static Command LockCommand()
    {
        var recursive = Recursive();
        var verbose = Verbose();
        var directory = Directory();
        var environment = Environment();
        var failOnMissing = FailOnMissing();

        var command = new Command("lock",
            "Lock .config.* files to one environment: apply CFGC_ overrides, evaluate macros and discard other environments.")
        {
            recursive, verbose, directory, environment, failOnMissing,
        };

        command.SetAction(result => Execute(result.GetValue(verbose), log =>
            LockOperation.Run(new LockOptions(
                result.GetValue(directory) ?? ".",
                result.GetValue(environment),
                result.GetValue(recursive),
                result.GetValue(failOnMissing)), log)));

        return command;
    }

    private static Command TransformCommand()
    {
        var config = new Option<string>("--config", "-c") { Description = "The .config.yaml/.config.json file to use.", Required = true };
        var file = new Option<string>("--file", "-f") { Description = "The files to transform, e.g. 'environ*.json'.", Required = true };
        var environment = Environment();
        var recursive = Recursive();
        var directory = Directory();
        var verbose = Verbose();
        var start = new Option<string>("--start") { Description = "The macro start token.", DefaultValueFactory = _ => "$(" };
        var end = new Option<string>("--end") { Description = "The macro end token.", DefaultValueFactory = _ => ")" };
        var appName = new Option<string?>("--appname") { Description = "The value of $(@appname). Defaults to the configuration file name." };
        var failOnMissing = FailOnMissing();

        var command = new Command("transform", "Replace macros in other files (e.g. JavaScript) with configuration values.")
        {
            config, file, environment, recursive, directory, verbose, start, end, appName, failOnMissing,
        };

        command.SetAction(result => Execute(result.GetValue(verbose), log =>
            TransformOperation.Run(new TransformOptions(
                result.GetValue(config)!,
                result.GetValue(file)!,
                result.GetValue(directory) ?? ".",
                result.GetValue(environment),
                result.GetValue(recursive),
                result.GetValue(start)!,
                result.GetValue(end)!,
                result.GetValue(appName),
                result.GetValue(failOnMissing)), log)));

        return command;
    }

    private static Option<bool> Recursive() => new("--recursive", "-r") { Description = "Include subdirectories." };

    private static Option<bool> Verbose() => new("--verbose", "-v") { Description = "Describe every action in detail." };

    private static Option<string?> Directory() => new("--directory", "-d") { Description = "The directory to work in. Defaults to the current directory." };

    private static Option<string?> Environment() => new("--environment", "-e") { Description = "The environment. Defaults to CFGC_ENV." };

    private static Option<bool> FailOnMissing() => new("--fail-on-missing") { Description = "Fail if a referenced key does not exist." };

    private static int Execute(bool verbose, Func<OperationLog, bool> operation)
    {
        var log = new OperationLog(
            Console.Out.WriteLine,
            verbose ? Console.Out.WriteLine : null,
            diagnostic => Console.Error.WriteLine((string?)diagnostic.ToString()));

        try
        {
            return operation(log) ? 0 : 1;
        }
        catch (CfgcException ex)
        {
            Console.Error.WriteLine(ex.Diagnostic.ToString());
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine((string?)new Diagnostic(DiagnosticSeverity.Error, "CFGC4002", ex.Message).ToString());
            return 1;
        }
    }
}
