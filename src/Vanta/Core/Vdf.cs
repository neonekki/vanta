using System.IO;
using System.Text;

namespace Vanta.Core;

public sealed class VdfNode : VdfEntry
{
    public string Name { get; set; }
    public List<VdfEntry> Entries { get; } = new();

    public VdfNode(string name) => Name = name;

    public VdfNode? Node(string key) =>
        Entries.OfType<VdfNode>().FirstOrDefault(n => n.Name.Equals(key, StringComparison.OrdinalIgnoreCase));

    public VdfNode Ensure(string key)
    {
        var node = Node(key);
        if (node is not null) return node;
        node = new VdfNode(key);
        Entries.Add(node);
        return node;
    }

    public string? Value(string key) =>
        Entries.OfType<VdfValue>().FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Value;

    public void Set(string key, string value)
    {
        var entry = Entries.OfType<VdfValue>().FirstOrDefault(v => v.Key.Equals(key, StringComparison.OrdinalIgnoreCase));
        if (entry is not null) entry.Value = value;
        else Entries.Add(new VdfValue(key, value));
    }
}

public sealed class VdfValue : VdfEntry
{
    public string Key { get; set; }
    public string Value { get; set; }
    public VdfValue(string key, string value) { Key = key; Value = value; }
}

public class VdfEntry
{
}

public static class Vdf
{
    public static VdfNode Parse(string text)
    {
        var parser = new Parser(text);
        var name = parser.ReadToken();
        if (name is null) throw new InvalidDataException("The VDF file is empty.");
        parser.SkipSpace();
        parser.Expect('{');
        var root = new VdfNode(name);
        ParseBody(parser, root);
        return root;
    }

    private static void ParseBody(Parser p, VdfNode node)
    {
        while (true)
        {
            p.SkipSpace();
            if (p.End) return;
            if (p.Peek == '}')
            {
                p.Read();
                return;
            }
            var key = p.ReadToken() ?? throw new InvalidDataException("A key was expected.");
            p.SkipSpace();
            if (p.Peek == '{')
            {
                p.Read();
                var child = new VdfNode(key);
                ParseBody(p, child);
                node.Entries.Add(child);
            }
            else
            {
                var value = p.ReadToken();
                if (value is null) throw new InvalidDataException("A value was expected for " + key + ".");
                node.Entries.Add(new VdfValue(key, value));
            }
        }
    }

    public static string Write(VdfNode root)
    {
        var sb = new StringBuilder();
        WriteNode(sb, root, 0);
        return sb.ToString();
    }

    private static void WriteNode(StringBuilder sb, VdfNode node, int depth)
    {
        var indent = new string('\t', depth);
        sb.Append(indent).Append('"').Append(Escape(node.Name)).Append('"').Append('\n');
        sb.Append(indent).Append('{').Append('\n');
        foreach (var entry in node.Entries)
        {
            switch (entry)
            {
                case VdfValue value:
                    sb.Append(indent).Append('\t').Append('"').Append(Escape(value.Key)).Append('"')
                      .Append('\t').Append('\t').Append('"').Append(Escape(value.Value)).Append('"').Append('\n');
                    break;
                case VdfNode child:
                    WriteNode(sb, child, depth + 1);
                    break;
            }
        }
        sb.Append(indent).Append('}').Append('\n');
    }

    private static string Escape(string text) => text.Replace("\\", "\\\\").Replace("\"", "\\\"");

    private sealed class Parser
    {
        private readonly string _text;
        private int _index;
        public Parser(string text) => _text = text;
        public bool End => _index >= _text.Length;
        public char Peek => _text[_index];

        public void Read() => _index++;

        public void Expect(char c)
        {
            SkipSpace();
            if (End || _text[_index] != c) throw new InvalidDataException("Expected '" + c + "'.");
            _index++;
        }

        public void SkipSpace()
        {
            while (!End)
            {
                var c = _text[_index];
                if (char.IsWhiteSpace(c)) { _index++; continue; }
                if (c == '/' && _index + 1 < _text.Length && _text[_index + 1] == '/')
                {
                    while (!End && _text[_index] != '\n') _index++;
                    continue;
                }
                break;
            }
        }

        public string? ReadToken()
        {
            SkipSpace();
            if (End) return null;
            if (_text[_index] == '"')
            {
                _index++;
                var sb = new StringBuilder();
                while (!End)
                {
                    var c = _text[_index++];
                    if (c == '\\' && !End)
                    {
                        var next = _text[_index++];
                        sb.Append(next switch { 'n' => '\n', 't' => '\t', _ => next });
                    }
                    else if (c == '"') break;
                    else sb.Append(c);
                }
                return sb.ToString();
            }
            var start = _index;
            while (!End)
            {
                var c = _text[_index];
                if (char.IsWhiteSpace(c) || c == '{' || c == '}') break;
                _index++;
            }
            return _index > start ? _text[start.._index] : null;
        }
    }
}
