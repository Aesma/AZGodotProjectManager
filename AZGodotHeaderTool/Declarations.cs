using System.Text;
using System.Text.RegularExpressions;
using static AZGodotHeaderTool.Clang;

namespace AZGodotHeaderTool;

internal enum Kind
{
    Class,
    Struct,
    Field,
    Method
}

internal sealed record Annotation(string Name, string Arguments, int Start, int End, string Location);
internal sealed record Parameter(string Name, string Type);
internal sealed record Declaration(Kind Kind, string Name, string QualifiedName, string Type,
    List<Annotation> Annotations, string Location)
{
    public List<Declaration> Members { get; } = [];
    public List<Parameter> Parameters { get; } = [];
    public SortedDictionary<string, string> Metadata { get; } = new(StringComparer.Ordinal);
    public string Inspector { get; set; } = "Hidden";
    public bool Transient { get; set; }
    public bool NativeObject { get; set; }
    public string ResultType { get; set; } = "";
}

internal static class HeaderParser
{
    private sealed record Node(Cursor Cursor, int Start, int End, string Name, string Parent, string Location);
    private static readonly Dictionary<string, int> BuiltIns = new()
    {
        ["GD_CLASS"] = 4,
        ["GD_STRUCT"] = 2,
        ["GD_PROPERTY"] = 6,
        ["GD_FUNCTION"] = 21
    };
    private static readonly Regex Trivia = new(@"\G(?:\s+|/\*[\s\S]*?\*/|//[^\n]*|\\\r?\n)*");

    public static List<Declaration> Parse(
        string header,
        string[] arguments,
        byte[]? contents,
        Processors processors,
        SortedSet<string> includes)
    {
        nint index = clang_createIndex(0, 0);
        nint unit = 0;
        try
        {
            int error = Clang.Parse(index, header, arguments, contents, out unit);
            if (error != 0)
            {
                throw new InvalidOperationException(
                    $"{header}: Clang could not parse the translation unit (error {error}).");
            }
            var errors = new List<string>();
            for (uint i = 0; i < clang_getNumDiagnostics(unit); i++)
            {
                var diagnostic = clang_getDiagnostic(unit, i);
                if (clang_getDiagnosticSeverity(diagnostic) >= 3)
                {
                    errors.Add(Text(clang_formatDiagnostic(diagnostic, clang_defaultDiagnosticDisplayOptions())));
                }
                clang_disposeDiagnostic(diagnostic);
            }
            if (errors.Count != 0)
            {
                throw new InvalidOperationException(string.Join(Environment.NewLine, errors));
            }
            clang_getInclusions(unit, (file, _, _, _) => includes.Add(Text(clang_getFileName(file))), 0);
            return ReadUnit(header, unit, processors);
        }
        finally
        {
            if (unit != 0)
            {
                clang_disposeTranslationUnit(unit);
            }
            clang_disposeIndex(index);
        }
    }

    private static List<Declaration> ReadUnit(string header, nint unit, Processors processors)
    {
        // Latin1 maps byte offsets to string indices one-to-one. Decode slices as UTF-8 for the ABI.
        byte[] bytes = File.ReadAllBytes(header);
        var source = Encoding.Latin1.GetString(bytes);
        var nodes = new List<Node>();
        var macros = new List<Annotation>();
        var mainFile = clang_getFile(unit, header);
        clang_visitChildren(clang_getTranslationUnitCursor(unit), (cursor, _, _) =>
        {
            var location = clang_getCursorLocation(cursor);
            clang_getExpansionLocation(location, out var file, out uint line, out uint col, out _);
            if (file != mainFile)
            {
                return 1;
            }
            var range = clang_getCursorExtent(cursor);
            int start = (int)Offset(clang_getRangeStart(range)), end = (int)Offset(clang_getRangeEnd(range));
            string name = Text(clang_getCursorSpelling(cursor));
            string where = $"{header}({line},{col})";
            if (cursor.Kind == 502 && end > start && end <= bytes.Length)
            {
                string invocation = Encoding.UTF8.GetString(bytes, start, end - start);
                int open = invocation.IndexOf('(');
                if (open >= 0 && invocation.EndsWith(')'))
                {
                    macros.Add(new(name, invocation[(open + 1)..^1], start, end, where));
                }
            }
            else if (cursor.Kind is >= 1 and <= 39)
            {
                nodes.Add(new(cursor, start, end, name, Qualified(clang_getCursorSemanticParent(cursor)), where));
            }
            return cursor.Kind is 2 or 4 or 22 or 23 or 31 or 32 ? 2u : 1u;
        }, 0);

        var byStart = macros.DistinctBy(m => m.Start).ToDictionary(m => m.Start);
        var attached = new Dictionary<Node, List<Annotation>>();
        var byOffset = nodes.GroupBy(n => n.Start).ToDictionary(g => g.Key, g => g.First());
        foreach (var macro in macros)
        {
            if (macro.Name is "GD_GENERATED_BODY" or "GDCLASS")
            {
                continue;
            }
            int next = SkipTrivia(macro.End);
            while (byStart.TryGetValue(next, out var following) && following.End > next &&
                   following.Name is not ("GDCLASS" or "GD_GENERATED_BODY"))
            {
                next = SkipTrivia(following.End);
            }
            if (!byOffset.TryGetValue(next, out var node) ||
                (BuiltIns.TryGetValue(macro.Name, out int expected) && node.Cursor.Kind != expected))
            {
                if (BuiltIns.ContainsKey(macro.Name))
                {
                    throw new InvalidOperationException(
                        $"{macro.Location}: {macro.Name} requires a {Expected(macro.Name)} declaration immediately after the marker.");
                }
                continue;
            }
            if (!attached.TryGetValue(node, out var list))
            {
                attached[node] = list = [];
            }
            list.Add(macro);
        }

        var result = new List<Declaration>();
        var types = new Dictionary<string, Declaration>();
        var bodies = macros.Where(m => m.Name == "GD_GENERATED_BODY").ToDictionary(m => m.Start);
        foreach (var (node, annotations) in attached.OrderBy(p => p.Key.Start))
        {
            var c = node.Cursor;
            if (c.Kind is not (2 or 4 or 6 or 21))
            {
                continue;
            }
            var kind = c.Kind switch
            {
                2 => Kind.Struct,
                4 => Kind.Class,
                6 => Kind.Field,
                _ => Kind.Method
            };
            string qualified = node.Parent.Length == 0 ? node.Name : node.Parent + "::" + node.Name;
            var decl = new Declaration(kind, node.Name, qualified, Text(clang_getTypeSpelling(clang_getCursorType(c))),
                annotations, annotations[0].Location);
            bool reflected = processors.Process(decl) | annotations.Any(a => BuiltIns.ContainsKey(a.Name));
            if (!reflected)
            {
                continue;
            }
            if (kind is Kind.Struct or Kind.Class)
            {
                if (clang_isCursorDefinition(c) == 0 || node.Name.Length == 0)
                {
                    throw new InvalidOperationException(
                        $"{decl.Location}: a named class or struct definition is required.");
                }
                var body = nodes
                    .Where(n => n.Parent == qualified && n.Name == "gd_register_reflection" && bodies.ContainsKey(n.Start))
                    .ToArray();
                if (body.Length != 1 || clang_getCXXAccessSpecifier(body[0].Cursor) != 1)
                {
                    throw new InvalidOperationException(
                        $"{decl.Location}: {qualified} requires exactly one public GD_GENERATED_BODY().");
                }
                bodies.Remove(body[0].Start);
                decl.NativeObject = nodes.Any(n => n.Parent == qualified && n.Name == "get_class_static");
                result.Add(decl);
                types.Add(qualified, decl);
                continue;
            }
            if (!types.TryGetValue(node.Parent, out var owner))
            {
                throw new InvalidOperationException(
                    $"{decl.Location}: {node.Name} requires an enclosing reflected class or struct.");
            }
            if (owner.Members.Any(m => m.Name == node.Name))
            {
                throw new InvalidOperationException(
                    $"{decl.Location}: duplicate reflected name {qualified}. Godot requires distinct names.");
            }
            if (kind == Kind.Field)
            {
                if (clang_Cursor_isBitField(c) != 0 || clang_isConstQualifiedType(clang_getCursorType(c)) != 0)
                {
                    throw new InvalidOperationException(
                        $"{decl.Location}: {qualified} requires an addressable, writable field.");
                }
                var options = annotations
                    .Where(a => a.Name == "GD_PROPERTY")
                    .SelectMany(a => Options.Split(a.Arguments));
                foreach (string option in options)
                {
                    if (option == "Transient")
                    {
                        decl.Transient = true;
                    }
                    if (option is not ("EditDefaultsOnly" or "EditAnywhere" or "VisibleDefaultsOnly" or "VisibleAnywhere"))
                    {
                        continue;
                    }
                    if (decl.Inspector != "Hidden")
                    {
                        throw new InvalidOperationException($"{decl.Location}: choose only one Inspector mode.");
                    }
                    decl.Inspector = option;
                }
            }
            else
            {
                if (clang_CXXMethod_isStatic(c) != 0)
                {
                    throw new InvalidOperationException($"{decl.Location}: {qualified} must be an instance method.");
                }
                decl.ResultType = Text(clang_getTypeSpelling(clang_getCursorResultType(c)));
                for (uint i = 0; i < clang_Cursor_getNumArguments(c); i++)
                {
                    Cursor arg = clang_Cursor_getArgument(c, i);
                    string name = Text(clang_getCursorSpelling(arg));
                    decl.Parameters.Add(new(
                        name.Length == 0 ? $"arg{i}" : name,
                        Text(clang_getTypeSpelling(clang_getCursorType(arg)))));
                }
            }
            owner.Members.Add(decl);
        }
        if (bodies.Count != 0)
        {
            throw new InvalidOperationException(
                $"{bodies.First().Value.Location}: GD_GENERATED_BODY() requires a reflected type.");
        }
        return result;

        int SkipTrivia(int pos) => pos + Trivia.Match(source, pos).Length;
    }

    private static string Qualified(Cursor cursor)
    {
        var names = new Stack<string>();
        while (cursor.Kind is 2 or 4 or 22 or 31 or 32)
        {
            names.Push(Text(clang_getCursorSpelling(cursor)));
            cursor = clang_getCursorSemanticParent(cursor);
        }
        return string.Join("::", names);
    }

    private static string Expected(string marker) => marker switch
    {
        "GD_PROPERTY" => "field",
        "GD_FUNCTION" => "member function",
        "GD_STRUCT" => "struct",
        _ => "class"
    };
}

internal static class Options
{
    // Commas inside macro arguments, strings or comments belong to the external processor.
    private static readonly Regex Tokens = new("""/\*[\s\S]*?\*/|//[^\n]*|"(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|[(){}\[\],]|[^/"'(){}\[\],]+|.""");
    public static IEnumerable<string> Split(string text)
    {
        var token = new StringBuilder();
        int depth = 0;
        foreach (Match m in Tokens.Matches(text))
        {
            if (m.Value.StartsWith("/*") || m.Value.StartsWith("//"))
            {
                token.Append(' ');
                continue;
            }
            if (m.Value == "," && depth == 0)
            {
                yield return token.ToString().Trim();
                token.Clear();
                continue;
            }
            if (m.Value is "(" or "{" or "[")
            {
                depth++;
            }
            if (m.Value is ")" or "}" or "]")
            {
                depth--;
            }
            token.Append(m.Value);
        }
        if (token.Length > 0)
        {
            yield return token.ToString().Trim();
        }
    }
}
