using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MiniToolbox.Domain;

namespace MiniToolbox.Application
{
    public interface ICatalogRepository { ToolCatalog Load(); void Save(ToolCatalog catalog); }
    public interface IManifestReader { ToolSpec Parse(string json); }
    public interface ILocalFiles
    {
        string ReadManifest(string path);
        string FullPath(string path);
        string Parent(string path);
        string Resolve(string root, string relativeOrAbsolute, bool directory);
        void RequireExecutable(string path);
    }
    public interface IToolExecutor
    {
        Task<LaunchResult> Execute(LaunchRequest request, IProgress<RunUpdate> progress, CancellationToken cancellation);
    }
    public sealed class LaunchRequest
    {
        public ToolRegistration Tool;
        public string Executable;
        public string WorkingDirectory;
        public IDictionary<string, object> Values;
    }
    public sealed class ToolUpdateTarget
    {
        public string Executable;
        public string ManifestPath;
    }
    public sealed class RunUpdate { public string Text; public double? Progress; }
    public sealed class LaunchResult
    {
        public string Status;
        public string Output;
        public int ProcessId;
        public static LaunchResult Of(string status, string output, int pid) { return new LaunchResult { Status = status, Output = output, ProcessId = pid }; }
    }
}
