using System.Runtime.InteropServices;

namespace AZGodotHeaderTool;

// The stable libclang C ABI. Detailed preprocessing cursors and declaration cursors
// in the same translation unit use the same byte offsets, including on Windows.
internal static class Clang
{
    const string Lib = "azreflect-libclang";
    const CallingConvention C = CallingConvention.Cdecl;

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Cursor
    {
        public readonly int Kind, XData;
        readonly nint a, b, c;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Location
    {
        readonly nint a, b;
        readonly uint data;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Range
    {
        readonly nint a, b;
        readonly uint start, end;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct Type
    {
        readonly int kind;
        readonly nint a, b;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly struct StringRef
    {
        readonly nint data;
        readonly uint flags;
    }

    [UnmanagedFunctionPointer(C)]
    internal delegate uint Visitor(Cursor cursor, Cursor parent, nint data);

    [UnmanagedFunctionPointer(C)]
    internal delegate void Inclusion(nint file, nint stack, uint depth, nint data);

    public static void Load(string? path)
    {
        string[] names = OperatingSystem.IsWindows() ? ["libclang.dll"]
            : OperatingSystem.IsMacOS() ? ["libclang.dylib"] : ["libclang.so", "libclang.so.1"];
        string? install = Environment.GetEnvironmentVariable("LLVMInstallDir");
        var candidates = names.Select(n => Path.Combine(AppContext.BaseDirectory, n)).Concat(names);
        if (!string.IsNullOrEmpty(install))
        {
            candidates = candidates.Concat(
                names.Select(n => Path.Combine(install, OperatingSystem.IsWindows() ? "bin" : "lib", n)));
        }
        foreach (string candidate in string.IsNullOrEmpty(path) ? candidates : [path])
        {
            if (NativeLibrary.TryLoad(candidate, out var handle))
            {
                NativeLibrary.SetDllImportResolver(typeof(Clang).Assembly,
                    (name, _, _) => name == Lib ? handle : 0);
                return;
            }
        }
        throw new InvalidOperationException(
            $"Cannot load {path ?? names[0]}. Set AZREFLECT_LIBCLANG to the host LLVM libclang library.");
    }

    public static string Text(StringRef text)
    {
        try
        {
            return Marshal.PtrToStringUTF8(clang_getCString(text)) ?? "";
        }
        finally
        {
            clang_disposeString(text);
        }
    }

    public static uint Offset(Location location)
    {
        clang_getExpansionLocation(location, out _, out _, out _, out uint offset);
        return offset;
    }

    [DllImport(Lib, CallingConvention = C)]
    internal static extern nint clang_createIndex(int excludePch, int displayDiagnostics);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern void clang_disposeIndex(nint index);

    [StructLayout(LayoutKind.Sequential)]
    private struct UnsavedFile
    {
        public nint Filename, Contents;
        public CULong Length;
    }

    public static unsafe int Parse(nint index, string header, string[] arguments, byte[]? contents, out nint unit)
    {
        var pointers = arguments.Select(Marshal.StringToCoTaskMemUTF8).ToArray();
        var filename = Marshal.StringToCoTaskMemUTF8(header);
        try
        {
            fixed (byte* data = contents)
            {
                var file = new UnsavedFile
                {
                    Filename = filename,
                    Contents = (nint)data,
                    Length = new CULong((nuint)(contents?.Length ?? 0))
                };
                return clang_parseTranslationUnit2(
                    index,
                    header,
                    pointers,
                    pointers.Length,
                    (nint)(&file),
                    contents == null ? 0u : 1u,
                    1 /* DetailedPreprocessingRecord */ | 64 /* SkipFunctionBodies */,
                    out unit);
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(filename);
            foreach (nint p in pointers)
            {
                Marshal.FreeCoTaskMem(p);
            }
        }
    }

    [DllImport(Lib, CallingConvention = C)]
    private static extern int clang_parseTranslationUnit2(
        nint index,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string file,
        nint[] args,
        int count,
        nint unsaved,
        uint unsavedCount,
        uint options,
        out nint unit);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern void clang_disposeTranslationUnit(nint unit);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Cursor clang_getTranslationUnitCursor(nint unit);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_visitChildren(Cursor parent, Visitor visitor, nint data);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Location clang_getCursorLocation(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern nint clang_getFile(nint unit, [MarshalAs(UnmanagedType.LPUTF8Str)] string path);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Range clang_getCursorExtent(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Location clang_getRangeStart(Range range);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Location clang_getRangeEnd(Range range);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern void clang_getExpansionLocation(
        Location location,
        out nint file,
        out uint line,
        out uint column,
        out uint offset);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern StringRef clang_getCursorSpelling(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Cursor clang_getCursorSemanticParent(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Type clang_getCursorType(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern StringRef clang_getTypeSpelling(Type type);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Type clang_getCursorResultType(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern int clang_Cursor_getNumArguments(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern Cursor clang_Cursor_getArgument(Cursor cursor, uint index);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_isCursorDefinition(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_CXXMethod_isStatic(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_Cursor_isBitField(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_isConstQualifiedType(Type type);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern int clang_getCXXAccessSpecifier(Cursor cursor);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_getNumDiagnostics(nint unit);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern nint clang_getDiagnostic(nint unit, uint index);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_getDiagnosticSeverity(nint diagnostic);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern uint clang_defaultDiagnosticDisplayOptions();

    [DllImport(Lib, CallingConvention = C)]
    internal static extern StringRef clang_formatDiagnostic(nint diagnostic, uint flags);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern void clang_disposeDiagnostic(nint diagnostic);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern void clang_getInclusions(nint unit, Inclusion visitor, nint data);

    [DllImport(Lib, CallingConvention = C)]
    internal static extern StringRef clang_getFileName(nint file);

    [DllImport(Lib, CallingConvention = C)]
    private static extern nint clang_getCString(StringRef text);

    [DllImport(Lib, CallingConvention = C)]
    private static extern void clang_disposeString(StringRef text);
}
