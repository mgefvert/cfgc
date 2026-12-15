using Gefvert.Cfgc.Macros;

namespace Gefvert.Cfgc.Tests;

[TestClass]
public sealed class EvaluatorTests
{
    private const string PlanExample = """
        default:
          db:
            Server: localhost
            User: root
            Password: secret
          ConnectionStrings:
            MemberContext: Server=$(db:server); User=$(db.user); Password=$(db:password); Database=Member
          MyApp:
            UseFlip: true
            Env: $(@env)
        uat:
          db:
            Server: SQLTEST
            User: testuser
            Password: secretpassword123!
        prod:
          db:
            Server: SQLPROD
            User: realuser
            Password: invalid-set-by-release-pipeline
        """;

    [TestMethod]
    public void Environments_inherit_from_default_and_macros_expand_lazily()
    {
        var evaluator = Yaml.Evaluator(PlanExample);

        Assert.AreEqual("Server=localhost; User=root; Password=secret; Database=Member", evaluator.GetValue("ConnectionStrings:MemberContext"));

        evaluator.CurrentEnvironment = "PROD";
        Assert.AreEqual("prod", evaluator.CurrentEnvironment);
        Assert.AreEqual("Server=SQLPROD; User=realuser; Password=invalid-set-by-release-pipeline; Database=Member",
            evaluator.GetValue("connectionstrings:membercontext"));
        Assert.AreEqual("true", evaluator.GetValue("MyApp:UseFlip"));
        Assert.AreEqual("prod", evaluator.GetValue("MyApp:Env"));
    }

    [TestMethod]
    public void Unknown_environments_are_a_hard_error()
    {
        var evaluator = Yaml.Evaluator(PlanExample);
        var ex = Assert.ThrowsExactly<CfgcException>(() => evaluator.CurrentEnvironment = "prdo");
        Assert.AreEqual("CFGC3001", ex.Diagnostic.Code);
        StringAssert.Contains(ex.Diagnostic.Message, "default, uat, prod");

        Assert.ThrowsExactly<CfgcException>(() => Yaml.Evaluator(PlanExample, environment: "nope"));
    }

    [TestMethod]
    public void Environment_is_taken_from_CFGC_ENV()
    {
        var evaluator = new ConfigEvaluator(Yaml.Compiled(PlanExample), new EvaluatorOptions
        {
            GetEnvironmentVariable = Yaml.Variables(("CFGC_ENV", "uat")),
        });

        Assert.AreEqual("uat", evaluator.CurrentEnvironment);
        Assert.AreEqual("SQLTEST", evaluator.GetValue("db:server"));
    }

    [TestMethod]
    public void Special_macros()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              ConnectionStrings:
                MemberContext: $(@appname)/$(@key)/$(@fullkey)/$(@env)
              Spaced: $( @appname )
            uat:
              x: 1
            """, environment: "uat");

        Assert.AreEqual("MyApp/MemberContext/ConnectionStrings:MemberContext/uat", evaluator.GetValue("ConnectionStrings:MemberContext"));
        Assert.AreEqual("MyApp", evaluator.GetValue("Spaced"));
    }

    [TestMethod]
    public void Environment_qualified_references_are_expanded_in_that_environment()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              Db:
                Server: local
                Name: $(@env)-db
              Compare: $(uat:db:server) vs $(@prod:db:server) vs $(db:server) ($(uat.db.name))
            uat:
              Db:
                Server: test
            prod:
              Db:
                Server: live
            """);

        Assert.AreEqual("test vs live vs local (uat-db)", evaluator.GetValue("Compare"));
    }

    [TestMethod]
    public void Dotted_key_names_are_resolved_when_unambiguous()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              Logging:
                LogLevel:
                  Microsoft.AspNetCore: Warning
              A: $(Logging.LogLevel.Microsoft.AspNetCore)
              B: $(Logging:LogLevel:Microsoft.AspNetCore)
            """);

        Assert.AreEqual("Warning", evaluator.GetValue("A"));
        Assert.AreEqual("Warning", evaluator.GetValue("B"));
    }

    [TestMethod]
    public void Ambiguous_dotted_references_are_an_error()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              a:
                b: section
              a.b: dotted
              X: $(a.b)
            """);

        Assert.AreEqual("CFGC3003", Assert.ThrowsExactly<CfgcException>(() => evaluator.GetValue("X")).Diagnostic.Code);
    }

    [TestMethod]
    public void Escaped_macros_are_literal()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              A: 1
              X: $$(A) is $(A), $$$(A) and $( unterminated
            """);

        // Escapes are matched left to right: "$$$(A)" is "$" followed by the escape "$$(".
        Assert.AreEqual("$(A) is 1, $$(A) and $( unterminated", evaluator.GetValue("X"));
    }

    [TestMethod]
    public void Circular_references_are_an_error()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              A: x$(B)
              B: y$(C)
              C: z$(a)
            """);

        var ex = Assert.ThrowsExactly<CfgcException>(() => evaluator.GetValue("A"));
        Assert.AreEqual("CFGC3002", ex.Diagnostic.Code);
        StringAssert.Contains(ex.Diagnostic.Message, "A -> B -> C -> a");

        // The evaluator is still usable afterwards.
        Assert.ThrowsExactly<CfgcException>(() => evaluator.GetValue("B"));
    }

    [TestMethod]
    public void Unresolved_references_are_left_unchanged_and_reported()
    {
        var unresolved = new List<UnresolvedReference>();
        var evaluator = Yaml.Evaluator("""
            default:
              X: $(nope) and $(@nope) and $(@appname)
            """, appName: null, onUnresolved: unresolved.Add);

        Assert.AreEqual("$(nope) and $(@nope) and $(@appname)", evaluator.GetValue("X"));
        CollectionAssert.AreEqual(new[] { "nope", "@nope", "@appname" }, unresolved.Select(x => x.Expression).ToArray());
    }

    [TestMethod]
    public void CFGC_overrides_apply_to_the_current_environment_only()
    {
        var evaluator = Yaml.Evaluator(PlanExample, environment: "prod", variables: new()
        {
            ["CFGC_DB_PASSWORD"] = "real-$(db:user)",
            ["CFGC_NOT_A_KEY"] = "ignored",
        });

        Assert.AreEqual("real-realuser", evaluator.GetValue("db:password"));
        StringAssert.Contains(evaluator.GetValue("ConnectionStrings:MemberContext"), "Password=real-realuser;");

        // Explicit environment lookups don't see the override, nor do other environments.
        Assert.AreEqual("secretpassword123!", evaluator.GetValue("uat", "db:password"));
        Assert.IsNull(evaluator.GetValue("not:a:key"));
    }

    [TestMethod]
    public void External_lookup_resolves_references_in_the_current_environment()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              Secret: from-cfgc
              X: '[$(Secret)] [$(FromElsewhere)]'
            """);
        evaluator.ExternalLookup = key => key.Equals("FromElsewhere", StringComparison.OrdinalIgnoreCase) ? "external"
            : key.Equals("Secret", StringComparison.OrdinalIgnoreCase) ? "overridden" : null;

        Assert.AreEqual("[overridden] [external]", evaluator.GetValue("X"));
    }

    [TestMethod]
    public void Locked_documents_only_accept_their_environment()
    {
        var doc = Yaml.Compiled("locked: prod\ndefault:\n  X: 1\n");
        var evaluator = new ConfigEvaluator(doc, new EvaluatorOptions { GetEnvironmentVariable = _ => null });

        Assert.AreEqual("prod", evaluator.CurrentEnvironment);
        Assert.AreEqual("1", evaluator.GetValue("X"));
        CollectionAssert.AreEqual(new[] { "prod" }, evaluator.Environments.ToArray());
        Assert.AreEqual("CFGC4001", Assert.ThrowsExactly<CfgcException>(() => evaluator.CurrentEnvironment = "uat").Diagnostic.Code);

        Assert.ThrowsExactly<CfgcException>(() => new ConfigEvaluator(doc, new EvaluatorOptions
        {
            GetEnvironmentVariable = Yaml.Variables(("CFGC_ENV", "uat")),
        }));
    }

    [TestMethod]
    public void Lock_mode_escapes_literals_and_preserves_appname()
    {
        var evaluator = new ConfigEvaluator(Yaml.Compiled("""
            default:
              A: 1
              X: $(@appname) $(A) $$(A) $(missing)
            """), new EvaluatorOptions { PreserveAppName = true, EscapeOutput = true, GetEnvironmentVariable = _ => null });

        Assert.AreEqual("$(@appname) 1 $$(A) $(missing)", evaluator.GetValue("X"));
    }

    [TestMethod]
    public void Transform_syntax_uses_custom_delimiters_for_the_text_only()
    {
        var evaluator = Yaml.Evaluator("""
            default:
              Db:
                Server: $(Host)
              Host: sql01
            """);

        var text = "server: '${db:server}', other: ${unknown}, escaped: $${db:server}, jquery: $(db:server)";
        Assert.AreEqual("server: 'sql01', other: ${unknown}, escaped: ${db:server}, jquery: $(db:server)",
            evaluator.ExpandText(text, new MacroSyntax("${", "}")));
    }
}
