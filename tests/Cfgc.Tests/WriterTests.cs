using System.Text;
using Gefvert.Cfgc.Parsing;
using Gefvert.Cfgc.Writers;

namespace Gefvert.Cfgc.Tests;

[TestClass]
public sealed class WriterTests
{
    [TestMethod]
    public void Yaml_output_is_readable_and_round_trips()
    {
        var doc = Yaml.Compiled("""
            prod:
              Db:
                Server: SQLPROD
            default:
              Db:
                Server: localhost
                Port: 1433
                Quoted: "1433"
                Bool: "yes"
                Plain: yes
                Empty:
                Long: Server=a; Database=b; Integrated Security=true; TrustServerCertificate=true; Application Name=something long
                Multi: "line1\nline2"
                Special: "a: b # c"
              Hosts:
                - a
                - b
            """);

        var yaml = DocumentWriter.WriteYaml(doc, "Header line 1\nHeader line 2");

        Assert.AreEqual("""
            # Header line 1
            # Header line 2
            default:
              Db:
                Server: localhost
                Port: 1433
                Quoted: "1433"
                Bool: "yes"
                Plain: yes
                Empty: ""
                Long: Server=a; Database=b; Integrated Security=true; TrustServerCertificate=true; Application Name=something long
                Multi: |-
                  line1
                  line2
                Special: 'a: b # c'
              Hosts:
                - a
                - b
            prod:
              Db:
                Server: SQLPROD

            """.ReplaceLineEndings("\n").TrimEnd('\n') + "\n", yaml);

        // Writing what we read gives the same text.
        Assert.AreEqual(yaml, DocumentWriter.WriteYaml(Yaml.Compiled(yaml), "Header line 1\nHeader line 2"));
    }

    [TestMethod]
    public void Json_output_keeps_numbers_and_booleans()
    {
        var doc = Yaml.Compiled("""
            default:
              Port: 1433
              Quoted: "1433"
              Enabled: true
              Yes: yes
              Text: Ünïcode & <html>
              List: [1, two]
            """);

        var json = DocumentWriter.WriteJson(doc);

        Assert.AreEqual("""
            {
              "default": {
                "Port": 1433,
                "Quoted": "1433",
                "Enabled": true,
                "Yes": "yes",
                "Text": "Ünïcode & <html>",
                "List": [
                  1,
                  "two"
                ]
              }
            }

            """.ReplaceLineEndings("\n").TrimEnd('\n') + "\n", json);

        var reread = DocumentReader.Parse(json, "x.config.json", ConfigFormat.Json, DocumentKind.Compiled);
        Assert.AreEqual(json, DocumentWriter.WriteJson(reread));
    }

    [TestMethod]
    public void Locked_documents_write_the_locked_key_first()
    {
        var doc = Yaml.Compiled("locked: prod\ndefault:\n  X: 1\n");
        Assert.AreEqual("locked: prod\ndefault:\n  X: 1\n", DocumentWriter.WriteYaml(doc));
        StringAssert.StartsWith(DocumentWriter.WriteJson(doc), "{\n  \"locked\": \"prod\",\n  \"default\"");
    }

    [TestMethod]
    public void Output_never_contains_carriage_returns()
    {
        var doc = Yaml.Compiled("default:\n  A:\n    B: [1, 2]\n");
        Assert.IsFalse(DocumentWriter.WriteYaml(doc, "x").Contains('\r'));
        Assert.IsFalse(DocumentWriter.WriteJson(doc).Contains('\r'));
    }

    [TestMethod]
    public void Html_breakable_text_inserts_wbr_and_encodes()
    {
        var sb = new StringBuilder();
        HtmlReport.AppendBreakable(sb, "https://a.b/<x>&aaaaaaaaaaaaaaaaaaaaaaaaa");
        Assert.AreEqual("https:<wbr/>/<wbr/>/<wbr/>a.<wbr/>b/<wbr/>&lt;x&gt;&amp;<wbr/>aaaaaaaaaaaaaaaaaaaa<wbr/>aaaaa", sb.ToString());
    }
}
