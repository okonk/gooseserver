using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using Goose.Scripting;
using Microsoft.CodeAnalysis;

namespace Goose.Testing;

internal static class ScriptCompileCache
{
    private sealed record Dependency(string RelativePath, string Contents);

    private sealed record Image(byte[] Bytes, string TypeName, string MethodName, Dependency[] Dependencies);

    private static readonly ConcurrentDictionary<(string FileName, string Contents), List<Image>> Images = new();

    [ModuleInitializer]
    internal static void Install() => ScriptCompiler.Compile = Compile;

    // Caches compiled bytes, not types: scripts keep static state, so each caller loads its own assembly.
    private static Type Compile(string filePath, string contents)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
        var images = Images.GetOrAdd((Path.GetFileName(filePath), contents), _ => []);

        Image? image;
        lock (images)
        {
            image = images.Find(i => i.Dependencies.All(d => IsCurrent(directory, d)));
            if (image is null)
            {
                image = Emit(filePath, contents, directory);
                if (image is not null) images.Add(image);
            }
        }

        return image is null ? ScriptCompiler.CompileAndRun(filePath, contents) : Load(image);
    }

    private static bool IsCurrent(string directory, Dependency dependency)
    {
        var path = Path.Combine(directory, dependency.RelativePath);
        return File.Exists(path) && File.ReadAllText(path) == dependency.Contents;
    }

    private static Image? Emit(string filePath, string contents, string directory)
    {
        var compilation = ScriptCompiler.Create(filePath, contents).GetCompilation();
        using var stream = new MemoryStream();
        if (!compilation.Emit(stream).Success) return null;

        var entryPoint = compilation.GetEntryPoint(CancellationToken.None)!;
        var dependencies = compilation.SyntaxTrees
            .Where(t => Path.GetFullPath(t.FilePath) != Path.GetFullPath(filePath))
            .Select(t => new Dependency(Path.GetRelativePath(directory, t.FilePath), t.GetText().ToString()))
            .ToArray();
        return new Image(stream.ToArray(), entryPoint.ContainingType.MetadataName, entryPoint.MetadataName, dependencies);
    }

    private static Type Load(Image image)
    {
        var factory = Assembly.Load(image.Bytes).GetType(image.TypeName, throwOnError: true)!
            .GetMethod(image.MethodName, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        // Roslyn submission array: slot 0 is the globals object, slot 1 this script's own state.
        var run = (Task<object>)factory.Invoke(null, [new object?[2]])!;
        return (Type)run.GetAwaiter().GetResult();
    }
}
