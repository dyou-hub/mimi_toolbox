using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;

#if UPDATES_JSON
namespace MiniToolbox.Updates.Infrastructure
#else
namespace MiniToolbox.Infrastructure
#endif
{
    // Small strict JSON codec: no ASP.NET dependency, no type activation, bounded input/depth.
    public sealed class BoundedJson
    {
        public int MaxJsonLength = 1048576;
        public int RecursionLimit = 32;
        public object DeserializeObject(string text)
        {
            if (text == null || text.Length > MaxJsonLength) throw new ArgumentException("JSON 超过长度限制");
            var parser = new Parser(text, RecursionLimit); object value = parser.Value(0); parser.Space();
            if (!parser.End) throw new ArgumentException("JSON 尾部存在额外内容"); return value;
        }
        public string Serialize(object value)
        {
            var text = new StringBuilder(); Write(text, value, 0);
            if (text.Length > MaxJsonLength) throw new ArgumentException("JSON 超过长度限制"); return text.ToString();
        }
        private void Write(StringBuilder text, object value, int depth)
        {
            if (depth > RecursionLimit || text.Length > MaxJsonLength) throw new ArgumentException("JSON 超过深度或长度限制");
            if (value == null) { text.Append("null"); return; }
            if (value is string) { WriteString(text, (string)value); return; }
            if (value is bool) { text.Append((bool)value ? "true" : "false"); return; }
            if (value is int || value is long || value is decimal || value is double || value is float || value is short || value is byte)
            {
                if (value is double && (Double.IsNaN((double)value) || Double.IsInfinity((double)value))) throw new ArgumentException("非有限数值");
                if (value is float && (Single.IsNaN((float)value) || Single.IsInfinity((float)value))) throw new ArgumentException("非有限数值");
                text.Append(value is double ? ((double)value).ToString("R", CultureInfo.InvariantCulture) : Convert.ToString(value, CultureInfo.InvariantCulture)); return;
            }
            var dictionary = value as IDictionary;
            if (dictionary != null)
            {
                text.Append('{'); bool first = true;
                foreach (DictionaryEntry pair in dictionary)
                {
                    if (!(pair.Key is string)) throw new ArgumentException("JSON key 必须为文本");
                    if (!first) text.Append(','); first = false; WriteString(text, (string)pair.Key); text.Append(':'); Write(text, pair.Value, depth + 1);
                }
                text.Append('}'); return;
            }
            var sequence = value as IEnumerable;
            if (sequence != null)
            {
                text.Append('['); bool first = true;
                foreach (object item in sequence) { if (!first) text.Append(','); first = false; Write(text, item, depth + 1); }
                text.Append(']'); return;
            }
            text.Append('{'); bool initial = true;
            foreach (var property in value.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            {
                if (!property.CanRead || property.GetIndexParameters().Length != 0) continue;
                if (!initial) text.Append(','); initial = false;
                WriteString(text, property.Name); text.Append(':'); Write(text, property.GetValue(value, null), depth + 1);
            }
            text.Append('}');
        }
        private static void WriteString(StringBuilder text, string value)
        {
            text.Append('"');
            foreach (char c in value)
            {
                switch (c)
                {
                    case '"': text.Append("\\\""); break;
                    case '\\': text.Append("\\\\"); break;
                    case '\n': text.Append("\\n"); break;
                    case '\r': text.Append("\\r"); break;
                    case '\t': text.Append("\\t"); break;
                    default: if (c < 32) text.Append("\\u" + ((int)c).ToString("x4")); else text.Append(c); break;
                }
            }
            text.Append('"');
        }
        private sealed class Parser
        {
            private readonly string text; private readonly int limit; private int position;
            public bool End { get { return position >= text.Length; } }
            public Parser(string text, int limit) { this.text = text; this.limit = limit; }
            public void Space() { while (!End && (text[position] == ' ' || text[position] == '\r' || text[position] == '\n' || text[position] == '\t')) position++; }
            private Exception Error() { return new ArgumentException("无效 JSON，位置 " + position); }
            private bool Take(char c) { if (!End && text[position] == c) { position++; return true; } return false; }
            private void Need(char c) { if (!Take(c)) throw Error(); }
            public object Value(int depth)
            {
                if (depth > limit) throw Error(); Space(); if (End) throw Error(); char c = text[position];
                if (c == '"') return String();
                if (Take('{'))
                {
                    var result = new Dictionary<string, object>(); Space(); if (Take('}')) return result;
                    do
                    {
                        Space(); string key = String(); Space(); Need(':'); object value = Value(depth + 1);
                        if (result.ContainsKey(key)) throw new ArgumentException("JSON key 重复：" + key); result.Add(key, value); Space();
                        if (Take('}')) return result; Need(',');
                    } while (true);
                }
                if (Take('['))
                {
                    var result = new List<object>(); Space(); if (Take(']')) return result.ToArray();
                    do { result.Add(Value(depth + 1)); Space(); if (Take(']')) return result.ToArray(); Need(','); } while (true);
                }
                if (c == 't') { Literal("true"); return true; }
                if (c == 'f') { Literal("false"); return false; }
                if (c == 'n') { Literal("null"); return null; }
                return Number();
            }
            private void Literal(string value) { if (position + value.Length > text.Length || text.Substring(position, value.Length) != value) throw Error(); position += value.Length; }
            private string String()
            {
                Need('"'); var value = new StringBuilder();
                while (!End)
                {
                    char c = text[position++]; if (c == '"') return value.ToString(); if (c < 32) throw Error();
                    if (c != '\\') { value.Append(c); continue; }
                    if (End) throw Error(); c = text[position++];
                    switch (c)
                    {
                        case '"': case '\\': case '/': value.Append(c); break;
                        case 'b': value.Append('\b'); break; case 'f': value.Append('\f'); break;
                        case 'n': value.Append('\n'); break; case 'r': value.Append('\r'); break; case 't': value.Append('\t'); break;
                        case 'u':
                            if (position + 4 > text.Length) throw Error(); int code;
                            if (!Int32.TryParse(text.Substring(position, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code)) throw Error();
                            value.Append((char)code); position += 4; break;
                        default: throw Error();
                    }
                }
                throw Error();
            }
            private object Number()
            {
                int start = position; Take('-');
                if (!Take('0')) { if (End || text[position] < '1' || text[position] > '9') throw Error(); while (!End && Char.IsDigit(text[position]) && text[position] <= '9') position++; }
                if (Take('.')) { int p = position; while (!End && text[position] >= '0' && text[position] <= '9') position++; if (p == position) throw Error(); }
                if (Take('e') || Take('E')) { if (!Take('+')) Take('-'); int p = position; while (!End && text[position] >= '0' && text[position] <= '9') position++; if (p == position) throw Error(); }
                string raw = text.Substring(start, position - start); long integer; decimal number; double floating;
                if (Int64.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out integer)) return integer >= Int32.MinValue && integer <= Int32.MaxValue ? (object)(int)integer : integer;
                if (Decimal.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && number != 0) return number;
                if (!Double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out floating) || Double.IsNaN(floating) || Double.IsInfinity(floating)) throw Error();
                return floating;
            }
        }
    }
}
