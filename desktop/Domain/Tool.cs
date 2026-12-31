using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;

namespace MiniToolbox.Domain
{
    public sealed class ParameterSpec
    {
        public string Key { get; private set; }
        public string Label { get; private set; }
        public string Type { get; private set; }
        public bool Required { get; private set; }
        public object Default { get; private set; }
        public ReadOnlyCollection<string> Options { get; private set; }
        public ParameterSpec(string key, string label, string type, bool required, object defaultValue, IEnumerable<string> options)
        {
            if (key == null || !Regex.IsMatch(key, "^[a-zA-Z][a-zA-Z0-9_]*$")) throw new ArgumentException("参数 key 无效");
            if (String.IsNullOrWhiteSpace(label)) throw new ArgumentException("参数名称不能为空");
            if (!new[] { "string", "number", "boolean", "select", "file", "directory" }.Contains(type)) throw new ArgumentException("不支持的参数类型");
            Key = key; Label = label; Type = type; Required = required;
            Options = new List<string>(options ?? new string[0]).AsReadOnly();
            if (type == "select" && Options.Count == 0) throw new ArgumentException("select 必须有 options");
            Default = defaultValue;
            if (defaultValue != null) Validate(defaultValue);
        }
        public void Validate(object value)
        {
            if (value == null || (value is string && ((string)value).Length == 0))
            { if (Required) throw new ArgumentException("请填写：" + Label); return; }
            if (Type == "boolean") { if (!(value is bool)) throw new ArgumentException(Label + "必须为布尔值"); }
            else if (Type == "number")
            {
                if (!(value is double || value is int || value is decimal || value is long)) throw new ArgumentException(Label + "必须为数字");
                double number = Convert.ToDouble(value);
                if (Double.IsNaN(number) || Double.IsInfinity(number)) throw new ArgumentException(Label + "必须为有限数值");
            }
            else if (!(value is string)) throw new ArgumentException(Label + "必须为文本");
            if (Type == "select" && !Options.Contains((string)value)) throw new ArgumentException(Label + "选项无效");
        }
    }
    public sealed class ToolSpec
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Version { get; private set; }
        public string Description { get; private set; }
        public string Command { get; private set; }
        public string WorkingDirectory { get; private set; }
        public ReadOnlyCollection<string> Arguments { get; private set; }
        public ReadOnlyCollection<ParameterSpec> Parameters { get; private set; }
        public ReadOnlyCollection<string> Capabilities { get; private set; }
        public ToolSpec(string id, string name, string version, string description, string command, string cwd, IEnumerable<string> args, IEnumerable<ParameterSpec> parameters, IEnumerable<string> capabilities)
        {
            if (id == null || !Regex.IsMatch(id, "^[a-z][a-z0-9.-]{2,63}$")) throw new ArgumentException("工具 ID 无效");
            if (String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(version) || String.IsNullOrWhiteSpace(command)) throw new ArgumentException("名称、版本和入口不能为空");
            Id = id; Name = name.Trim(); Version = version; Description = description ?? ""; Command = command; WorkingDirectory = cwd ?? ".";
            Arguments = new List<string>(args ?? new string[0]).AsReadOnly();
            Parameters = new List<ParameterSpec>(parameters ?? new ParameterSpec[0]).AsReadOnly();
            Capabilities = new List<string>(capabilities ?? new string[0]).AsReadOnly();
            if (Parameters.Select(p => p.Key).Distinct().Count() != Parameters.Count) throw new ArgumentException("参数 key 重复");
        }
    }
    public sealed class ToolRegistration
    {
        public string Id { get; private set; }
        public string Name { get; private set; }
        public string Location { get; private set; }
        public string ManifestPath { get; private set; }
        public string ManifestSnapshot { get; private set; }
        public ToolSpec Spec { get; private set; }
        public bool Enhanced { get { return Spec != null; } }
        public ToolRegistration(string id, string name, string location, string manifestPath, string manifestSnapshot, ToolSpec spec)
        {
            if (String.IsNullOrWhiteSpace(id) || String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(location)) throw new ArgumentException("工具 ID、名称和路径不能为空");
            if (spec != null && spec.Id != id) throw new ArgumentException("协议与工具 ID 不一致");
            Id = id; Name = name.Trim(); Location = location; ManifestPath = manifestPath; ManifestSnapshot = manifestSnapshot; Spec = spec;
        }
        public override string ToString() { return Name; }
    }
    // Aggregate root: unique identities and user-defined order form one consistency boundary.
    public sealed class ToolCatalog
    {
        private readonly List<ToolRegistration> items;
        public ToolCatalog(IEnumerable<ToolRegistration> tools)
        {
            items = new List<ToolRegistration>(tools);
            if (items.Select(t => t.Id).Distinct().Count() != items.Count) throw new ArgumentException("工具 ID 重复");
        }
        public ReadOnlyCollection<ToolRegistration> Items { get { return items.AsReadOnly(); } }
        public ToolRegistration Get(string id) { var t = items.FirstOrDefault(x => x.Id == id); if (t == null) throw new ArgumentException("工具不存在"); return t; }
        public void Add(ToolRegistration tool)
        {
            if (items.Any(t => t.Id == tool.Id || String.Equals(t.Location, tool.Location, StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("工具已导入，请先移除原登记后再导入");
            items.Add(tool);
        }
        public void Remove(string id) { items.Remove(Get(id)); }
        public void Replace(ToolRegistration tool)
        {
            int index = items.IndexOf(Get(tool.Id));
            if (items.Any(t => t.Id != tool.Id && String.Equals(t.Location,tool.Location,StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("工具位置重复");
            items[index] = tool;
        }
        public void Move(string id, int offset)
        {
            if (offset != -1 && offset != 1) throw new ArgumentException("移动方向无效");
            int index = items.IndexOf(Get(id)), target = index + offset;
            if (target < 0 || target >= items.Count) return;
            var item = items[index]; items[index] = items[target]; items[target] = item;
        }
    }
}
