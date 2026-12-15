using Gefvert.Cfgc.Model;
using Gefvert.Cfgc.Parsing;

namespace Gefvert.Cfgc.Tests;

[TestClass]
public sealed class ReaderTests
{
    private static ConfigSection Env(ConfigDocument doc, string name = "default") => doc.Environments.TryGetValue(name, out var s) ? s : throw new KeyNotFoundException(name);

    private static ConfigValue Value(ConfigSection section, params string[] path)
    {
        ConfigNode node = section;
        foreach (var p in path)
            node = ((ConfigSection)node).Children.TryGetValue(p, out var child) ? child : throw new KeyNotFoundException(p);
        return (ConfigValue)node;
    }

    [TestMethod]
    public void Yaml_values_are_never_type_converted()
    {
        var doc = Yaml.Compiled("""
            default:
              Country: no
              Flag: True
              Version: 1.10
              Octal: 0012
              Empty:
              Tilde: ~
              Quoted: "true"
            """);

        var env = Env(doc);
        Assert.AreEqual("no", Value(env, "Country").Value);
        Assert.AreEqual("True", Value(env, "Flag").Value);
        Assert.AreEqual("1.10", Value(env, "Version").Value);
        Assert.AreEqual("0012", Value(env, "Octal").Value);
        Assert.AreEqual("", Value(env, "Empty").Value);
        Assert.AreEqual("", Value(env, "Tilde").Value);
        Assert.AreEqual("true", Value(env, "Quoted").Value);
        Assert.IsTrue(Value(env, "Quoted").Quoted);
        Assert.IsFalse(Value(env, "Flag").Quoted);
    }

    [TestMethod]
    public void Keys_are_case_insensitive_and_keep_their_casing()
    {
        var doc = Yaml.Compiled("""
            Default:
              ConnectionStrings:
                Main: x
            """);

        var env = Env(doc, "default");
        Assert.AreEqual("x", Value(env, "connectionstrings", "MAIN").Value);
        Assert.AreEqual("ConnectionStrings", env.Children.Keys.Single());
        Assert.AreEqual("Default", doc.Environments.Keys.Single());
    }

    [TestMethod]
    public void Duplicate_keys_differing_only_in_case_are_an_error()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("""
            default:
              Server: a
              server: b
            """));

        Assert.AreEqual("CFGC1003", ex.Diagnostic.Code);
        Assert.AreEqual(3, ex.Diagnostic.Location!.Value.Line);
    }

    [TestMethod]
    public void Keys_containing_a_colon_are_an_error()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("""
            default:
              "a:b": x
            """));
        Assert.AreEqual("CFGC1006", ex.Diagnostic.Code);
    }

    [TestMethod]
    public void Yaml_syntax_errors_have_a_location()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("default:\n  a: [1, 2\n  b: x\n"));
        Assert.AreEqual("CFGC1001", ex.Diagnostic.Code);
                Assert.IsFalse(ex.Diagnostic.Message.StartsWith("(Line", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Yaml_aliases_are_resolved()
    {
        var doc = Yaml.Compiled("""
            default:
              Base: &base
                Timeout: 30
              Copy: *base
            """);
        Assert.AreEqual("30", Value(Env(doc), "Copy", "Timeout").Value);
    }

    [TestMethod]
    public void Json_allows_comments_and_trailing_commas_and_keeps_number_text()
    {
        var doc = DocumentReader.Parse("""
            {
              // A comment
              "default": {
                "Ratio": 1.50,
                "Enabled": true,
                "Nothing": null,
                "Name": "x",
              },
            }
            """, "test.config.json", ConfigFormat.Json, DocumentKind.Compiled);

        var env = Env(doc);
        Assert.AreEqual("1.50", Value(env, "Ratio").Value);
        Assert.AreEqual("true", Value(env, "Enabled").Value);
        Assert.AreEqual("", Value(env, "Nothing").Value);
        Assert.IsTrue(Value(env, "Name").Quoted);
        Assert.IsFalse(Value(env, "Ratio").Quoted);
    }

    [TestMethod]
    public void Json_duplicate_keys_report_line_numbers()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => DocumentReader.Parse(
            "{\n  \"default\": {\n    \"A\": 1,\n    \"a\": 2\n  }\n}\n", "x.config.json", ConfigFormat.Json, DocumentKind.Compiled));
        Assert.AreEqual("CFGC1003", ex.Diagnostic.Code);
        Assert.AreEqual(4, ex.Diagnostic.Location!.Value.Line);
        Assert.AreEqual(5, ex.Diagnostic.Location!.Value.Column);
    }

    [TestMethod]
    public void Json_syntax_errors_have_a_location()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => DocumentReader.Parse(
            "{\n  \"default\": {\n    \"A\": ,\n  }\n}\n", "x.config.json", ConfigFormat.Json, DocumentKind.Compiled));
        Assert.AreEqual("CFGC1001", ex.Diagnostic.Code);
        Assert.AreEqual(3, ex.Diagnostic.Location!.Value.Line);
    }

    [TestMethod]
    public void Definition_files_read_includes()
    {
        var doc = DocumentReader.Parse("""
            include:
              - a.yaml
              - $/b.yaml
            default:
              X: 1
            """, "x.def.yaml", ConfigFormat.Yaml, DocumentKind.Definition);

        CollectionAssert.AreEqual(new[] { "a.yaml", "$/b.yaml" }, doc.Includes.Select(x => x.Path).ToArray());
        Assert.AreEqual(1, doc.Environments.Count);
    }

    [TestMethod]
    public void Compiled_files_cannot_have_includes_and_definitions_cannot_be_locked()
    {
        Assert.AreEqual("CFGC1002", Assert.ThrowsExactly<CfgcException>(() =>
            Yaml.Compiled("include: [a.yaml]\ndefault: {}\n")).Diagnostic.Code);

        Assert.AreEqual("CFGC1002", Assert.ThrowsExactly<CfgcException>(() =>
            DocumentReader.Parse("locked: prod\ndefault: {}\n", "x.def.yaml", ConfigFormat.Yaml, DocumentKind.Definition)).Diagnostic.Code);
    }

    [TestMethod]
    public void Locked_files_may_only_contain_default()
    {
        var ex = Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("locked: prod\ndefault: {}\nuat: {}\n"));
        Assert.AreEqual("CFGC1002", ex.Diagnostic.Code);
    }

    [TestMethod]
    public void Environments_must_be_sections_with_valid_names()
    {
        Assert.AreEqual("CFGC1002", Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("default: 5\n")).Diagnostic.Code);
        Assert.AreEqual("CFGC1004", Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("my.env: {}\n")).Diagnostic.Code);
        Assert.AreEqual("CFGC1002", Assert.ThrowsExactly<CfgcException>(() => Yaml.Compiled("- a\n- b\n")).Diagnostic.Code);
    }

    [TestMethod]
    public void Empty_files_and_empty_environments_are_allowed()
    {
        Assert.AreEqual(0, Yaml.Compiled("").Environments.Count);
        Assert.AreEqual(0, Env(Yaml.Compiled("default:\n")).Children.Count);
    }
}
