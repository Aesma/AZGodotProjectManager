using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AZGodotHeaderTool;

internal sealed unsafe class Processors : IDisposable
{

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeAnnotation
    {
        public nint Name, Arguments;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeDeclaration
    {
        public Kind Kind;
        public nint Name, QualifiedName, Type;
        public NativeAnnotation* Annotations;
        public nuint Count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeResult
    {
        public nint Context;
        public delegate* unmanaged[Cdecl]<nint, void> Reflect;
        public delegate* unmanaged[Cdecl]<nint, nint, nint, void> Metadata;
    }

    private sealed class Result(Declaration decl)
    {
        public Declaration Declaration = decl;
        public bool Reflect;
        public string? Error;
    }

    private readonly List<(nint Library, nint Function)> plugins = [];

    public Processors(IEnumerable<string> paths)
    {
        try
        {
            foreach (string path in paths.Distinct(StringComparer.Ordinal))
            {
                if (!NativeLibrary.TryLoad(path, out var library))
                {
                    throw new InvalidOperationException($"Could not load host reflection processor '{path}'.");
                }
                var found = NativeLibrary.TryGetExport(library, "azreflect_process", out var function);
                plugins.Add((library, function));
                if (!found)
                {
                    throw new InvalidOperationException($"{path}: missing C export azreflect_process.");
                }
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        foreach (var p in plugins)
        {
            NativeLibrary.Free(p.Library);
        }
        plugins.Clear();
    }

    public bool Process(Declaration decl)
    {
        if (plugins.Count == 0)
        {
            return false;
        }
        var strings = new List<nint>();
        var state = new Result(decl);
        var handle = GCHandle.Alloc(state);
        try
        {
            var annotations = decl.Annotations.Select(a => new NativeAnnotation
            {
                Name = Utf8(a.Name),
                Arguments = Utf8(a.Arguments)
            }).ToArray();
            fixed (NativeAnnotation* first = annotations)
            {
                var native = new NativeDeclaration
                {
                    Kind = decl.Kind,
                    Name = Utf8(decl.Name),
                    QualifiedName = Utf8(decl.QualifiedName),
                    Type = Utf8(decl.Type),
                    Annotations = first,
                    Count = (nuint)annotations.Length
                };
                var result = new NativeResult
                {
                    Context = GCHandle.ToIntPtr(handle),
                    Reflect = &Reflect,
                    Metadata = &Metadata
                };
                foreach (var p in plugins)
                {
                    ((delegate* unmanaged[Cdecl]<NativeDeclaration*, NativeResult*, void>)p.Function)(&native, &result);
                }
            }
            if (state.Error != null)
            {
                throw new InvalidOperationException($"{decl.Location}: {state.Error}");
            }
            return state.Reflect;
        }
        finally
        {
            handle.Free();
            foreach (var p in strings)
            {
                Marshal.FreeCoTaskMem(p);
            }
        }
        nint Utf8(string s)
        {
            var ptr = Marshal.StringToCoTaskMemUTF8(s);
            strings.Add(ptr);
            return ptr;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Reflect(nint context) => ((Result)GCHandle.FromIntPtr(context).Target!).Reflect = true;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void Metadata(nint context, nint k, nint v)
    {
        var state = (Result)GCHandle.FromIntPtr(context).Target!;
        string? key = Marshal.PtrToStringUTF8(k), value = Marshal.PtrToStringUTF8(v);
        if (string.IsNullOrEmpty(key) || value == null)
        {
            state.Error = "invalid processor metadata";
            return;
        }
        var metadata = state.Declaration.Metadata;
        if (metadata.TryGetValue(key, out string? prior) && value != prior)
        {
            state.Error = $"conflicting processor metadata '{key}' on {state.Declaration.QualifiedName}";
        }
        else
        {
            metadata[key] = value;
        }
    }
}
