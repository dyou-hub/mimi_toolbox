using System.Xml.Linq;
using static MimiToolbox.Tests.SpecRunner;

namespace MimiToolbox.Tests;

internal static class ArchitectureSpecifications
{
    public static async Task RunAsync(SpecRunner runner)
    {
        var projectFiles = Directory.GetFiles(Path.Combine(runner.Root, "src"), "*.csproj", SearchOption.AllDirectories);
        var graph = projectFiles.ToDictionary(path => Path.GetFileNameWithoutExtension(path)!,
            path => XDocument.Load(path).Descendants("ProjectReference")
                .Select(reference => Path.GetFileNameWithoutExtension(reference.Attribute("Include")!.Value.Replace('\\', '/'))).ToArray());
        await runner.TestAsync("Domain and application projects depend inward; no UI or infrastructure leaks", () =>
        {
            foreach (var (project, references) in graph)
            {
                if (project!.EndsWith(".Domain")) True(references.All(r => r == "MimiToolbox.ToolContracts"), project);
                if (project.EndsWith(".Application")) True(references.All(r => r!.EndsWith(".Domain") || r.EndsWith(".Contracts") || r == "MimiToolbox.ToolContracts"), project);
                if (project.EndsWith(".Contracts")) True(references.All(r => r == "MimiToolbox.ToolContracts"), project);
                if (project == "MimiToolbox.ToolContracts") Equal(0, references.Length);
            }
            return Task.CompletedTask;
        });
        await runner.TestAsync("Bounded contexts integrate only through public contracts", () =>
        {
            foreach (var (project, references) in graph)
            {
                if (project!.EndsWith(".Desktop")) continue;
                var context = project.Split('.').ElementAtOrDefault(1);
                foreach (var reference in references)
                {
                    if (reference == "MimiToolbox.ToolContracts") continue;
                    var referencedContext = reference!.Split('.').ElementAtOrDefault(1);
                    True(context == referencedContext || reference.EndsWith(".Contracts"), $"{project} -> {reference}");
                }
            }
            return Task.CompletedTask;
        });
        await runner.TestAsync("Project graph is acyclic and has no framework packages in domain", () =>
        {
            var done = new HashSet<string>(); var stack = new HashSet<string>();
            void Visit(string project)
            {
                if (done.Contains(project)) return;
                True(stack.Add(project), $"Cycle at {project}");
                foreach (var dependency in graph[project]) Visit(dependency!);
                stack.Remove(project); done.Add(project);
            }
            foreach (var project in graph.Keys) Visit(project!);
            foreach (var path in projectFiles.Where(p => p.Contains(".Domain")))
            {
                True(!XDocument.Load(path).Descendants("PackageReference").Any(), path);
                foreach (var source in Directory.GetFiles(Path.GetDirectoryName(path)!, "*.cs", SearchOption.AllDirectories).Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
                {
                    var text = File.ReadAllText(source);
                    True(!text.Contains("System.Windows") && !text.Contains("System.IO") && !text.Contains("System.Text.Json"), source);
                }
            }
            return Task.CompletedTask;
        });
        await runner.TestAsync("Only desktop composition root references module infrastructure", () =>
        {
            var directory = Path.Combine(runner.Root, "src", "Host", "MimiToolbox.Desktop");
            foreach (var file in Directory.GetFiles(directory, "*.cs", SearchOption.AllDirectories)
                .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !p.Contains($"{Path.DirectorySeparatorChar}CompositionRoot{Path.DirectorySeparatorChar}")))
                True(!File.ReadAllText(file).Contains(".Infrastructure"), file);
            return Task.CompletedTask;
        });
    }
}
