using Gefvert.Cfgc;

CompiledConfig.Bootstrap("WebLogin", ["AspNetCore", "DotNet"]);

var builder = WebApplication.CreateBuilder(args);
builder.AddCfgc("WebLogin");

// Note: This example prints all configuration keys and values, including passwords,
// which can leak sensitive information. Use with caution.

foreach (var key in CompiledConfig.Current!.GetAllKeys())
    Console.WriteLine(key + ": " + CompiledConfig.Current!.GetValue(key));
