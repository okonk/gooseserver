using Microsoft.CodeAnalysis.CSharp.Scripting;
using Microsoft.CodeAnalysis.Scripting;
using System.Reflection;

namespace Goose.Scripting
{
    internal static class ScriptCompiler
    {
        // Test seam: the test projects install a compile cache here. The server never sets it.
        internal static Func<string, string, Type> Compile { get; set; } = CompileAndRun;

        internal static Type CompileAndRun(string filePath, string contents)
        {
            var script = Create(filePath, contents);
            script.Compile();

            return (Type)script.RunAsync().Result.ReturnValue;
        }

        internal static Microsoft.CodeAnalysis.Scripting.Script<object> Create(string filePath, string contents)
        {
            var options = ScriptOptions.Default
                .WithReferences(
                    Assembly.GetExecutingAssembly(),
                    typeof(System.Text.Json.JsonSerializer).Assembly)
                .WithImports(
                    "System", "System.Collections.Generic", "System.Linq",
                    "System.Text.Json",
                    "Goose", "Goose.Events", "Goose.Quests", "Goose.CommunityGoals", "Goose.Scripting")
                .WithFilePath(filePath);

            return CSharpScript.Create(contents, options);
        }
    }
}
