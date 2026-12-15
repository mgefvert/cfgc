using Gefvert.Cfgc.Compilation;
using Gefvert.Cfgc.Diagnostics;
using Gefvert.Cfgc.Macros;
using Gefvert.Cfgc.Model;

namespace Gefvert.Cfgc.Tests;

[TestClass]
public sealed class CompilerTests
{
    private static (ConfigDocument Document, DiagnosticBag Diagnostics, IReadOnlyList<string> Files) Compile(string path)
    {
        var diagnostics = new DiagnosticBag();
        var result = new DefinitionCompiler(diagnostics).Compile(path);
        return (result.Document, diagnostics, result.Files);
    }

    private static string? Get(ConfigDocument doc, string env, string key) =>
        new ConfigEvaluator(doc, new EvaluatorOptions { ApplyOverrides = false }, env).GetRaw(env, key);

    [TestMethod]
    public void Includes_are_applied_in_order_before_the_including_file()
    {
        using var dir = new TempDir();
        dir.File("a.yaml", "default:\n  A: from-a\n  B: from-a\n  C: from-a\n");
        dir.File("b.yaml", "default:\n  B: from-b\n  C: from-b\n");
        var def = dir.File("app.def.yaml", "include:\n  - a.yaml\n  - b.yaml\ndefault:\n  C: from-app\n");

        var (doc, diagnostics, files) = Compile(def);

        Assert.AreEqual("from-a", Get(doc, "default", "A"));
        Assert.AreEqual("from-b", Get(doc, "default", "B"));
        Assert.AreEqual("from-app", Get(doc, "default", "C"));
        CollectionAssert.AreEqual(new[] { "a.yaml", "b.yaml", "app.def.yaml" }, files.Select(Path.GetFileName).ToArray());
        Assert.AreEqual(0, diagnostics.Items.Count);
        Assert.AreEqual(0, doc.Includes.Count);
    }

    [TestMethod]
    public void Nested_includes_are_relative_to_the_including_file()
    {
        using var dir = new TempDir();
        dir.File("shared/core.yaml", "include:\n  - more/deep.yaml\ndefault:\n  Core: 1\n");
        dir.File("shared/more/deep.yaml", "default:\n  Deep: 2\nprod:\n  Deep: 3\n");
        var def = dir.File("app/app.def.yaml", "include: [../shared/core.yaml]\ndefault:\n  App: 0\n");

        var (doc, _, _) = Compile(def);

        Assert.AreEqual("1", Get(doc, "default", "Core"));
        Assert.AreEqual("2", Get(doc, "default", "Deep"));
        Assert.AreEqual("3", Get(doc, "prod", "Deep"));
        CollectionAssert.AreEqual(new[] { "default", "prod" }, doc.OrderedEnvironmentNames().ToArray());
    }

    [TestMethod]
    public void Include_cycles_are_an_error()
    {
        using var dir = new TempDir();
        dir.File("a.yaml", "include: [b.yaml]\n");
        dir.File("b.yaml", "include: [a.yaml]\n");
        var def = dir.File("app.def.yaml", "include: [a.yaml]\n");

        var ex = Assert.ThrowsExactly<CfgcException>(() => Compile(def));
        Assert.AreEqual("CFGC2002", ex.Diagnostic.Code);
        StringAssert.Contains(ex.Diagnostic.Message, "a.yaml -> b.yaml -> a.yaml");
    }

    [TestMethod]
    public void A_file_included_twice_is_applied_once_at_its_first_position()
    {
        using var dir = new TempDir();
        dir.File("common.yaml", "default:\n  X: common\n  Y: common\n");
        dir.File("a.yaml", "include: [common.yaml]\ndefault:\n  X: a\n");
        dir.File("b.yaml", "include: [common.yaml]\ndefault:\n  Y: b\n");
        var def = dir.File("app.def.yaml", "include: [a.yaml, b.yaml]\n");

        var (doc, _, files) = Compile(def);

        // If common.yaml were applied again by b.yaml, it would undo a.yaml's X.
        Assert.AreEqual("a", Get(doc, "default", "X"));
        Assert.AreEqual("b", Get(doc, "default", "Y"));
        CollectionAssert.AreEqual(new[] { "common.yaml", "a.yaml", "b.yaml", "app.def.yaml" }, files.Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void Root_prefix_uses_ROOT_file_before_solution_file()
    {
        using var dir = new TempDir();
        dir.File("ROOT", "");
        dir.File("config/shared.yaml", "default:\n  Where: root\n");
        dir.File("repo/My.slnx", "<Solution />");
        dir.File("repo/config/shared.yaml", "default:\n  Where: solution\n");
        var def = dir.File("repo/src/app/app.def.yaml", "include: [$/config/shared.yaml]\n");

        Assert.AreEqual("root", Get(Compile(def).Document, "default", "Where"));

        File.Delete(dir.Combine("ROOT"));
        Assert.AreEqual("solution", Get(Compile(def).Document, "default", "Where"));
    }

    [TestMethod]
    public void Missing_include_is_an_error_with_location()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", "include:\n  - nope.yaml\n");

        var ex = Assert.ThrowsExactly<CfgcException>(() => Compile(def));
        Assert.AreEqual("CFGC2001", ex.Diagnostic.Code);
        Assert.AreEqual(2, ex.Diagnostic.Location!.Value.Line);
    }

    [TestMethod]
    public void Include_casing_mismatch_is_resolved_with_a_warning()
    {
        using var dir = new TempDir();
        dir.File("Shared/Core.yaml", "default:\n  X: 1\n");
        var def = dir.File("app.def.yaml", "include: [shared/core.yaml]\n");

        var (doc, diagnostics, _) = Compile(def);

        Assert.AreEqual("1", Get(doc, "default", "X"));
        Assert.AreEqual("CFGC2003", diagnostics.Items.Single().Code);
    }

    [TestMethod]
    public void Yaml_and_json_includes_can_be_mixed()
    {
        using var dir = new TempDir();
        dir.File("a.json", """{ "default": { "Json": "yes" } }""");
        var def = dir.File("app.def.yaml", "include: [a.json]\ndefault:\n  Yaml: yes\n");

        var (doc, _, _) = Compile(def);
        Assert.AreEqual("yes", Get(doc, "default", "Json"));
        Assert.AreEqual("yes", Get(doc, "default", "Yaml"));
    }

    [TestMethod]
    public void Lists_are_replaced_not_merged()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", """
            default:
              Hosts: [a, b, c]
            prod:
              Hosts: [x]
            """);

        var doc = Compile(def).Document;
        var evaluator = new ConfigEvaluator(doc, new EvaluatorOptions { ApplyOverrides = false });
        CollectionAssert.AreEqual(new[] { "Hosts:0", "Hosts:1", "Hosts:2" }, evaluator.GetKeys("default").ToArray());
        CollectionAssert.AreEqual(new[] { "Hosts:0" }, evaluator.GetKeys("prod").ToArray());
    }

    [TestMethod]
    public void Replacing_a_section_with_a_value_warns()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", "default:\n  Db:\n    Server: x\nprod:\n  Db: nope\n");

        var (_, diagnostics, _) = Compile(def);
        Assert.AreEqual("CFGC2005", diagnostics.Items.Single().Code);
    }

    [TestMethod]
    public void A_section_named_like_an_environment_is_an_error()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", "default:\n  prod:\n    X: 1\nprod: {}\n");

        Assert.AreEqual("CFGC1005", Assert.ThrowsExactly<CfgcException>(() => Compile(def)).Diagnostic.Code);
    }

    [TestMethod]
    public void Keys_mapping_to_the_same_override_variable_warn()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", "default:\n  A_B: 1\n  A:\n    B: 2\n");

        var (_, diagnostics, _) = Compile(def);
        var warning = diagnostics.Items.Single();
        Assert.AreEqual("CFGC3005", warning.Code);
        StringAssert.Contains(warning.Message, "CFGC_A_B");
    }

    [TestMethod]
    public void Default_environment_is_always_present_and_first()
    {
        using var dir = new TempDir();
        var def = dir.File("app.def.yaml", "prod:\n  X: 1\ndefault:\n  X: 0\n");

        CollectionAssert.AreEqual(new[] { "default", "prod" }, Compile(def).Document.OrderedEnvironmentNames().ToArray());
    }
}
