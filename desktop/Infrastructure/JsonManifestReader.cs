using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MiniToolbox.Application;
using MiniToolbox.Domain;

namespace MiniToolbox.Infrastructure
{
    public sealed class JsonManifestReader : IManifestReader
    {
        internal static BoundedJson Serializer() { return new BoundedJson(); }
        internal static IDictionary<string, object> Object(object value)
        { var result = value as IDictionary<string, object>; if (result == null) throw new ArgumentException("需要 JSON 对象"); return result; }
        internal static string Text(IDictionary<string, object> obj, string key, string fallback)
        {
            object value; if (!obj.TryGetValue(key, out value)) { if (fallback != null) return fallback; throw new ArgumentException("缺少字段：" + key); }
            if (!(value is string)) throw new ArgumentException(key + "必须为字符串"); return (string)value;
        }
        internal static object[] Array(IDictionary<string, object> obj, string key)
        {
            object value; if (!obj.TryGetValue(key, out value)) return new object[0];
            var result = value as object[]; if (result == null) throw new ArgumentException(key + "必须为数组"); return result;
        }
        internal static string[] Strings(IDictionary<string, object> obj, string key)
        { return Array(obj, key).Select(v => { if (!(v is string)) throw new ArgumentException(key + "必须为字符串数组"); return (string)v; }).ToArray(); }
        public ToolSpec Parse(string json)
        {
            var obj = Object(Serializer().DeserializeObject(json));
            Text(obj, "$schema", "");
            if (Text(obj, "protocolVersion", null) != "1.0") throw new ArgumentException("仅支持协议 1.0");
            var entry = Object(obj.ContainsKey("entry") ? obj["entry"] : null);
            if (Text(entry, "type", null) != "executable") throw new ArgumentException("仅支持 executable 入口");
            Text(obj, "description", ""); Text(obj, "category", "");
            var capabilities = Strings(obj, "capabilities");
            var supported = new[] { "filesystem.read", "filesystem.write", "network", "clipboard.read", "clipboard.write" };
            if (capabilities.Distinct().Count() != capabilities.Length || capabilities.Any(v => !supported.Contains(v))) throw new ArgumentException("capabilities 无效或重复");
            if (obj.ContainsKey("output") && Text(Object(obj["output"]), "transport", "jsonl") != "jsonl") throw new ArgumentException("仅支持 jsonl 输出");
            var parameters = new List<ParameterSpec>();
            foreach (var item in Array(obj, "parameters"))
            {
                var p = Object(item); object required, def;
                bool isRequired = p.TryGetValue("required", out required) && required is bool && (bool)required;
                if (p.ContainsKey("required") && !(required is bool)) throw new ArgumentException("required 必须为布尔值");
                p.TryGetValue("default", out def);
                string type = Text(p, "type", null);
                if (p.ContainsKey("default") && (def == null || (type == "number" ? !(def is int || def is long || def is decimal || def is double) : type == "boolean" ? !(def is bool) : !(def is string)))) throw new ArgumentException("default 类型错误");
                Text(p, "description", "");
                parameters.Add(new ParameterSpec(Text(p, "key", null), Text(p, "label", null), type, isRequired, def, Strings(p, "options")));
            }
            return new ToolSpec(Text(obj, "id", null), Text(obj, "name", null), Text(obj, "version", null), Text(obj, "description", ""), Text(entry, "command", null), Text(entry, "cwd", "."), Strings(entry, "args"), parameters, capabilities);
        }
    }
}
