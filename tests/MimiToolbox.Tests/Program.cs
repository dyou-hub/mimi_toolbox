using MimiToolbox.Tests;

// 无第三方测试包的可执行规格。失败时退出码为 1，供 verify.ps1 / CI 使用。
var root = args.Length == 1 ? Path.GetFullPath(args[0]) : Directory.GetCurrentDirectory();
if (!File.Exists(Path.Combine(root, "MimiToolbox.sln"))) throw new ArgumentException("请提供包含 MimiToolbox.sln 的项目根目录。");
var runner = new SpecRunner(root);
await CoreSpecifications.RunAsync(runner);
await PersistenceSpecifications.RunAsync(runner);
await ArchitectureSpecifications.RunAsync(runner);
return runner.Complete();
