// Writes docs/api: one Markdown file per namespace of each package assembly, with every public type and member, its
// signature and the summary of its XML documentation, plus an index.
//   dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release [-- --check]
// Build the libraries in Release first (dotnet build DnetNetWasm.slnx -c Release).
using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Xml.Linq;

// Inspect the exact DLL shipped in a package without loading it or building other libraries.
if (args is ["--contract", var assembly, var output])
{
    var model = AssemblyModel.Read(assembly, []);
    using var writer = new StreamWriter(output) { NewLine = "\n" };
    foreach (var type in model.Types.OrderBy(t => t.Namespace, StringComparer.Ordinal).ThenBy(t => t.DisplayName, StringComparer.Ordinal))
    {
        writer.WriteLine($"{type.Namespace} {type.Declaration}");
        foreach (var member in type.Members.OrderBy(m => m.Signature, StringComparer.Ordinal))
            writer.WriteLine("    " + member.Signature);
    }
    return 0;
}

var root = FindRoot();
var check = args.Contains("--check");
var assemblies = new (string Name, string Path, string Note)[]
{
    ("Dnet.Pdf", "src/Dnet.Pdf/bin/Release/net10.0/Dnet.Pdf.dll",
        "Managed PDF editing and writing for .NET and NetWasm."),
    ("Dnet.Pdf.Jint", "src/Dnet.Pdf.Jint/bin/Release/net10.0/Dnet.Pdf.Jint.dll",
        "Opt-in managed ECMAScript interpreter for reviewed PDF form actions."),
    ("Dnet.Pdf.Rendering", "src/Dnet.Pdf.Rendering/bin/Release/net10.0/Dnet.Pdf.Rendering.dll",
        "Managed PDF rendering and scan processing for .NET and NetWasm."),
    ("Dnet.Docling", "src/Dnet.Docling/bin/Release/net10.0/Dnet.Docling.dll",
        "Local document conversion and chunking for .NET and NetWasm (proof of concept)."),
    ("Dnet.Docling.Rendering", "src/Dnet.Docling.Rendering/bin/Release/net10.0/Dnet.Docling.Rendering.dll",
        "Managed page rendering for .NET and NetWasm."),
    ("Dnet.Image", "src/Dnet.Image/bin/Release/net10.0/Dnet.Image.dll",
        "Managed RGBA image processing, encoding, animation and metadata for .NET and NetWasm."),
    ("Dnet.Image.Advanced", "src/Dnet.Image.Advanced/bin/Release/net10.0/Dnet.Image.Advanced.dll",
        "RGBA8 and RGBA16 restoration, feature detection, adaptive equalization, morphology, image comparison and streaming."),
    ("Dnet.Image.Drawing", "src/Dnet.Image.Drawing/bin/Release/net10.0/Dnet.Image.Drawing.dll",
        "RGBA8 and RGBA16 vector paths, brushes, clipping, transforms, shadows and layer compositing."),
    ("Dnet.Image.Typography", "src/Dnet.Image.Typography/bin/Release/net10.0/Dnet.Image.Typography.dll",
        "Variable TrueType fonts, colour glyphs, bidirectional text, Arabic joining, OpenType ligatures, positioning and styled RGBA8 and RGBA16 paragraphs."),
    ("Dnet.Image.ModernFormats", "src/Dnet.Image.ModernFormats/bin/Release/net10.0/Dnet.Image.ModernFormats.dll",
        "Managed AVIF, HEIC, JPEG XL, WebP and 16-bit PNG, APNG and TIFF codecs with RGBA16 channels, greyscale, noise, text, effects, filters, colour, compositing, transforms, convolution, photo adjustments, floating-point HDR editing and tone mapping, animation and metadata."),
    ("Dnet.Image.ColorManagement", "src/Dnet.Image.ColorManagement/bin/Release/net10.0/Dnet.Image.ColorManagement.dll",
        "ICC matrix and multidimensional LUT conversion for RGB, grayscale and CMYK, profiled JPEG decoding and tagged export."),
    ("Dnet.Image.Animation", "src/Dnet.Image.Animation/bin/Release/net10.0/Dnet.Image.Animation.dll",
        "Keyframed scene transforms and Lottie shape playback."),
    ("Dnet.Image.Scene", "src/Dnet.Image.Scene/bin/Release/net10.0/Dnet.Image.Scene.dll",
        "Serializable drawing recordings with transformed paths, clips, gradients, text, images and incremental layer rendering."),
    ("Dnet.Image.Vector", "src/Dnet.Image.Vector/bin/Release/net10.0/Dnet.Image.Vector.dll",
        "Static SVG with compound selectors, text spans, patterns, gradients, masks, filter graphs, Bézier operations and scene interchange."),
    ("Dnet.Image.Pdf", "src/Dnet.Image.Pdf/bin/Release/net10.0/Dnet.Image.Pdf.dll",
        "Multipage PDF export of vector scenes, selectable Unicode text, embedded glyph subsets, gradients, images, links and metadata."),
    ("Dnet.Image.Gpu", "src/Dnet.Image.Gpu/bin/Release/net10.0-netwasm/Dnet.Image.Gpu.dll",
        "Resident WebGPU surfaces, texture caching, RGB lookup, morphology, regional readback, bicubic resizing, blend modes and compute filters for NetWasm."),
    ("Dnet.Image.Gpu.Native", "src/Dnet.Image.Gpu.Native/bin/Release/net10.0/Dnet.Image.Gpu.Native.dll",
        "Desktop Metal, Vulkan and Direct3D 12 compute with resident RGBA8 surfaces, explicit adapter selection and managed fallback."),
    ("DnetIndexedDb.NetWasm", "src/DnetIndexedDb.NetWasm/bin/Release/net10.0-netwasm/DnetIndexedDb.NetWasm.dll",
        "Typed IndexedDB connections, object stores, secondary indexes and schema upgrades for NetWasm."),
    ("Dnet.NetWasm", "src/Dnet.NetWasm/bin/Release/net10.0/Dnet.NetWasm.dll",
        "The `net10.0` build. The `netstandard2.1` build has the same API without the date and time pickers and the grid's components (ADR-0011, ADR-0013)."),
    ("Dnet.NetWasm.ImageEditor", "src/Dnet.NetWasm.ImageEditor/bin/Release/net10.0-netwasm/Dnet.NetWasm.ImageEditor.dll",
        "The image editor's browser side (`net10.0-netwasm`, ADR-0014)."),
};

var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
var index = new StringBuilder();
index.AppendLine("# API reference");
index.AppendLine();
index.AppendLine("Generated by `tools/Dnet.NetWasm.ApiReference` from the Release assemblies and their XML documentation: every public type and");
index.AppendLine("member, with the summary of its documentation. The XML files in the packages carry the full remarks. `Dnet.NetWasm.Themes`");
index.AppendLine("has no types: it only ships stylesheets. Do not edit these files; regenerate them.");
foreach (var (name, path, note) in assemblies)
{
    var full = Path.Combine(root, path);
    if (!File.Exists(full)) throw new FileNotFoundException($"Build the libraries in Release first: {path} is missing.");
    // Every package's XML is loaded, so inheritdoc resolves across assemblies (ImageEditorBrowser implements Dnet.NetWasm's interface).
    var model = AssemblyModel.Read(full, assemblies.Select(a => Path.ChangeExtension(Path.Combine(root, a.Path), ".xml")).Where(File.Exists).ToArray());
    index.AppendLine();
    index.AppendLine($"## {name}");
    index.AppendLine();
    index.AppendLine(note);
    index.AppendLine();
    foreach (var group in model.Types.GroupBy(t => t.Namespace).OrderBy(g => g.Key, StringComparer.Ordinal))
    {
        var file = $"{name}/{group.Key}.md";
        index.AppendLine($"- [{group.Key}]({file}) ({group.Count()} types)");
        files[file] = model.RenderNamespace(name, group.Key, group.OrderBy(t => t.DisplayName, StringComparer.Ordinal).ToList());
    }
}

files["README.md"] = index.ToString();
var outputDir = Path.Combine(root, "docs", "api");
var stale = new List<string>();
foreach (var (relative, content) in files)
{
    var target = Path.Combine(outputDir, relative);
    if (check)
    {
        if (!File.Exists(target) || File.ReadAllText(target) != content) stale.Add(relative);
        continue;
    }

    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
    File.WriteAllText(target, content);
}

var existing = Directory.Exists(outputDir)
    ? Directory.GetFiles(outputDir, "*.md", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(outputDir, f).Replace('\\', '/')).ToList()
    : new List<string>();
foreach (var extra in existing.Where(f => !files.ContainsKey(f)))
{
    if (check) stale.Add(extra + " (no longer generated)");
    else File.Delete(Path.Combine(outputDir, extra));
}

if (check)
{
    if (stale.Count > 0)
    {
        Console.Error.WriteLine("docs/api is stale. Run: dotnet run --project tools/Dnet.NetWasm.ApiReference -c Release");
        foreach (var file in stale) Console.Error.WriteLine("  " + file);
        return 1;
    }

    Console.WriteLine($"docs/api is current ({files.Count} files).");
    return 0;
}

Console.WriteLine($"Wrote {files.Count} files to docs/api.");
return 0;

static string FindRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "DnetNetWasm.slnx"))) dir = dir.Parent;
    return dir?.FullName ?? throw new InvalidOperationException("DnetNetWasm.slnx not found above the tool.");
}

sealed record TypeEntry(string Namespace, string DisplayName, string Declaration, string? Summary, bool Obsolete, List<MemberEntry> Members);

sealed record MemberEntry(int Order, string Name, string Signature, string? Summary, bool Obsolete);

sealed class GenericContext(ImmutableArray<string> typeParameters, ImmutableArray<string> methodParameters)
{
    public ImmutableArray<string> TypeParameters { get; } = typeParameters;
    public ImmutableArray<string> MethodParameters { get; } = methodParameters;
}

sealed class AssemblyModel
{
    private readonly MetadataReader reader;
    private readonly Dictionary<string, XElement> docs;
    private readonly DisplayProvider display;
    private readonly DocIdProvider docIds = new();
    private List<string> inheritedFrom = new();
    private bool sealedType;

    private AssemblyModel(MetadataReader reader, Dictionary<string, XElement> docs)
    {
        this.reader = reader;
        this.docs = docs;
        display = new DisplayProvider();
    }

    public List<TypeEntry> Types { get; } = new();

    public static AssemblyModel Read(string assemblyPath, string[] xmlPaths)
    {
        var bytes = File.ReadAllBytes(assemblyPath);
        var pe = new PEReader(ImmutableArray.Create(bytes));
        var docs = new Dictionary<string, XElement>(StringComparer.Ordinal);
        foreach (var xmlPath in xmlPaths)
        {
            foreach (var member in XDocument.Load(xmlPath).Descendants("member"))
            {
                docs.TryAdd((string)member.Attribute("name")!, member);
            }
        }

        var model = new AssemblyModel(pe.GetMetadataReader(), docs);
        model.Collect();
        return model;
    }

    private void Collect()
    {
        foreach (var handle in reader.TypeDefinitions)
        {
            var type = reader.GetTypeDefinition(handle);
            if (!IsVisible(type)) continue;
            var name = reader.GetString(type.Name);
            if (name.Contains('<') || name == "<Module>") continue;
            if (HasAttribute(type.GetCustomAttributes(), "CompilerGeneratedAttribute")) continue;
            Types.Add(Describe(handle, type));
        }
    }

    private bool IsVisible(TypeDefinition type)
    {
        var visibility = type.Attributes & TypeAttributes.VisibilityMask;
        if (visibility == TypeAttributes.Public) return true;
        if (visibility != TypeAttributes.NestedPublic && visibility != TypeAttributes.NestedFamily && visibility != TypeAttributes.NestedFamORAssem) return false;
        return IsVisible(reader.GetTypeDefinition(type.GetDeclaringType()));
    }

    private string Namespace(TypeDefinition type)
    {
        while (type.GetDeclaringType() is { IsNil: false } parent) type = reader.GetTypeDefinition(parent);
        return reader.GetString(type.Namespace);
    }

    private ImmutableArray<string> TypeParameters(TypeDefinition type) =>
        type.GetGenericParameters().Select(p => reader.GetString(reader.GetGenericParameter(p).Name)).ToImmutableArray();

    private string SimpleName(TypeDefinition type)
    {
        var name = StripArity(reader.GetString(type.Name));
        var parameters = type.GetGenericParameters();
        if (type.GetDeclaringType() is { IsNil: false } parent)
        {
            // Nested types repeat their parent's type parameters first; show only their own.
            var own = parameters.Count - reader.GetTypeDefinition(parent).GetGenericParameters().Count;
            var names = parameters.Skip(parameters.Count - own).Select(p => reader.GetString(reader.GetGenericParameter(p).Name)).ToList();
            return SimpleName(reader.GetTypeDefinition(parent)) + "." + name + (names.Count > 0 ? "<" + string.Join(", ", names) + ">" : "");
        }

        return parameters.Count > 0 ? name + "<" + string.Join(", ", TypeParameters(type)) + ">" : name;
    }

    private string DocTypeName(TypeDefinition type)
    {
        var name = reader.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } parent) return DocTypeName(reader.GetTypeDefinition(parent)) + "." + name;
        var ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    private TypeEntry Describe(TypeDefinitionHandle handle, TypeDefinition type)
    {
        var context = new GenericContext(TypeParameters(type), ImmutableArray<string>.Empty);
        var docName = DocTypeName(type);
        var baseName = type.BaseType.IsNil ? null : display.Name(reader, type.BaseType, context);
        var isInterface = (type.Attributes & TypeAttributes.Interface) != 0;
        var isEnum = baseName == "Enum";
        var isStruct = baseName == "ValueType";
        var isDelegate = baseName == "MulticastDelegate";
        var isStatic = (type.Attributes & (TypeAttributes.Abstract | TypeAttributes.Sealed)) == (TypeAttributes.Abstract | TypeAttributes.Sealed) && !isInterface;
        var isRecord = type.GetMethods().Any(m => reader.GetString(reader.GetMethodDefinition(m).Name) == "<Clone>$");
        // Protected members of a sealed type cannot be reached from outside; inheritdoc resolves through the type's interfaces and base.
        sealedType = (type.Attributes & TypeAttributes.Sealed) != 0;
        inheritedFrom = type.GetInterfaceImplementations().Select(i => DocName(reader.GetInterfaceImplementation(i).Interface)).ToList();
        if (!type.BaseType.IsNil) inheritedFrom.Add(DocName(type.BaseType));
        var members = new List<MemberEntry>();
        string declaration;

        if (isDelegate)
        {
            var invoke = type.GetMethods().Select(reader.GetMethodDefinition).First(m => reader.GetString(m.Name) == "Invoke");
            var signature = invoke.DecodeSignature(display, context);
            declaration = $"public delegate {signature.ReturnType} {SimpleName(type)}({Parameters(invoke, signature, false)})";
        }
        else
        {
            var kind = isInterface ? "interface" : isEnum ? "enum" : isStruct ? (isRecord ? "record struct" : "struct") : isRecord ? "record" : "class";
            var modifiers = isStatic ? "static " : !isInterface && !isEnum && !isStruct && (type.Attributes & TypeAttributes.Sealed) != 0 ? "sealed "
                : !isInterface && (type.Attributes & TypeAttributes.Abstract) != 0 ? "abstract " : "";
            var bases = new List<string>();
            if (baseName is not null && baseName is not ("Object" or "ValueType" or "Enum")) bases.Add(baseName);
            foreach (var implementation in type.GetInterfaceImplementations())
            {
                var interfaceName = display.Name(reader, reader.GetInterfaceImplementation(implementation).Interface, context);
                if (!interfaceName.StartsWith("IEquatable<", StringComparison.Ordinal) || !isRecord) bases.Add(interfaceName);
            }

            if (isEnum)
            {
                var underlying = type.GetFields().Select(reader.GetFieldDefinition).First(f => reader.GetString(f.Name) == "value__").DecodeSignature(display, context);
                bases = underlying == "int" ? new List<string>() : new List<string> { underlying };
            }

            declaration = $"public {modifiers}{kind} {SimpleName(type)}" + (bases.Count > 0 ? " : " + string.Join(", ", bases) : "");
            CollectMembers(type, context, docName, isEnum, isInterface, members);
        }

        return new TypeEntry(Namespace(type), SimpleName(type), declaration, Summary("T:" + docName),
            HasAttribute(type.GetCustomAttributes(), "ObsoleteAttribute"), members);
    }

    private void CollectMembers(TypeDefinition type, GenericContext context, string docName, bool isEnum, bool isInterface, List<MemberEntry> members)
    {
        foreach (var fieldHandle in type.GetFields())
        {
            var field = reader.GetFieldDefinition(fieldHandle);
            var name = reader.GetString(field.Name);
            if (name == "value__" || name.Contains('<')) continue;
            var access = field.Attributes & FieldAttributes.FieldAccessMask;
            if (access is not FieldAttributes.Public && (sealedType || access is not (FieldAttributes.Family or FieldAttributes.FamORAssem))) continue;
            string signature;
            if (isEnum)
            {
                signature = name + " = " + Constant(field.GetDefaultValue());
            }
            else
            {
                var fieldType = field.DecodeSignature(display, context);
                var modifiers = (field.Attributes & FieldAttributes.Literal) != 0 ? "const "
                    : ((field.Attributes & FieldAttributes.Static) != 0 ? "static " : "") + ((field.Attributes & FieldAttributes.InitOnly) != 0 ? "readonly " : "");
                signature = Access(access == FieldAttributes.Public) + modifiers + fieldType + " " + name
                    + ((field.Attributes & FieldAttributes.Literal) != 0 ? " = " + Constant(field.GetDefaultValue()) : "");
            }

            members.Add(new MemberEntry(isEnum ? 0 : 4, name, signature, Summary("F:" + docName + "." + name), HasAttribute(field.GetCustomAttributes(), "ObsoleteAttribute")));
        }

        var accessors = new HashSet<MethodDefinitionHandle>();
        foreach (var propertyHandle in type.GetProperties())
        {
            var property = reader.GetPropertyDefinition(propertyHandle);
            var name = reader.GetString(property.Name);
            var methods = property.GetAccessors();
            if (!methods.Getter.IsNil) accessors.Add(methods.Getter);
            if (!methods.Setter.IsNil) accessors.Add(methods.Setter);
            var getter = methods.Getter.IsNil ? (MethodDefinition?)null : reader.GetMethodDefinition(methods.Getter);
            var setter = methods.Setter.IsNil ? (MethodDefinition?)null : reader.GetMethodDefinition(methods.Setter);
            var getVisible = getter is { } g && (isInterface || IsVisibleMember(g.Attributes));
            var setVisible = setter is { } s && (isInterface || IsVisibleMember(s.Attributes));
            if (!getVisible && !setVisible) continue;
            if (name.Contains('<') || HasAttribute(property.GetCustomAttributes(), "CompilerGeneratedAttribute")) continue;
            var signature = property.DecodeSignature(display, context);
            var accessorMethod = getVisible ? getter!.Value : setter!.Value;
            var isStatic = (accessorMethod.Attributes & MethodAttributes.Static) != 0;
            var parameters = signature.ParameterTypes;
            var docParameters = property.DecodeSignature(docIds, null).ParameterTypes;
            var init = setVisible && setter!.Value.DecodeSignature(display, context).ReturnType.Contains("§init", StringComparison.Ordinal);
            var accessorText = (getVisible ? "get; " : "") + (setVisible ? (init ? "init; " : "set; ") : "");
            var title = parameters.Length > 0 ? "this[" + string.Join(", ", parameters) + "]" : name;
            var text = (isInterface ? "" : Access(IsPublic(accessorMethod.Attributes)) + (isStatic ? "static " : "") + Virtuality(accessorMethod.Attributes))
                + signature.ReturnType + " " + title + " { " + accessorText + "}";
            var id = "P:" + docName + "." + name + (docParameters.Length > 0 ? "(" + string.Join(",", docParameters) + ")" : "");
            members.Add(new MemberEntry(1, title, text, Summary(id), HasAttribute(property.GetCustomAttributes(), "ObsoleteAttribute")));
        }

        foreach (var eventHandle in type.GetEvents())
        {
            var @event = reader.GetEventDefinition(eventHandle);
            var add = @event.GetAccessors().Adder;
            if (!add.IsNil) accessors.Add(add);
            if (!@event.GetAccessors().Remover.IsNil) accessors.Add(@event.GetAccessors().Remover);
            var adder = reader.GetMethodDefinition(add);
            if (!isInterface && !IsVisibleMember(adder.Attributes)) continue;
            var name = reader.GetString(@event.Name);
            var eventType = display.Name(reader, @event.Type, context);
            var text = (isInterface ? "" : Access(IsPublic(adder.Attributes)) + ((adder.Attributes & MethodAttributes.Static) != 0 ? "static " : "")) + "event " + eventType + " " + name;
            members.Add(new MemberEntry(3, name, text, Summary("E:" + docName + "." + name), HasAttribute(@event.GetCustomAttributes(), "ObsoleteAttribute")));
        }

        foreach (var methodHandle in type.GetMethods())
        {
            if (accessors.Contains(methodHandle)) continue;
            var method = reader.GetMethodDefinition(methodHandle);
            var name = reader.GetString(method.Name);
            if (name.Contains('<') || name == ".cctor") continue;
            if (!isInterface && !IsVisibleMember(method.Attributes)) continue;
            if (HasAttribute(method.GetCustomAttributes(), "CompilerGeneratedAttribute")) continue;
            // Explicit interface implementations are private; operators other than conversions are rare here and kept.
            var methodParameters = method.GetGenericParameters().Select(p => reader.GetString(reader.GetGenericParameter(p).Name)).ToImmutableArray();
            var methodContext = new GenericContext(context.TypeParameters, methodParameters);
            var signature = method.DecodeSignature(display, methodContext);
            var docSignature = method.DecodeSignature(docIds, null);
            var isConstructor = name == ".ctor";
            var isStatic = (method.Attributes & MethodAttributes.Static) != 0;
            var extension = HasAttribute(method.GetCustomAttributes(), "ExtensionAttribute");
            var generic = methodParameters.Length > 0 ? "<" + string.Join(", ", methodParameters) + ">" : "";
            var title = isConstructor ? StripArity(reader.GetString(type.Name)) : name.StartsWith("op_", StringComparison.Ordinal) ? "operator " + name[3..] : name;
            var modifiers = isInterface ? (isStatic ? "static " : "") : Access(IsPublic(method.Attributes)) + (isStatic ? "static " : "") + (isConstructor ? "" : Virtuality(method.Attributes));
            var text = modifiers + (isConstructor ? "" : signature.ReturnType + " ") + title + generic + "(" + Parameters(method, signature, extension) + ")";
            var docMember = isConstructor ? "#ctor" : name;
            var id = "M:" + docName + "." + docMember + (methodParameters.Length > 0 ? "``" + methodParameters.Length : "")
                + (docSignature.ParameterTypes.Length > 0 ? "(" + string.Join(",", docSignature.ParameterTypes) + ")" : "")
                + (name is "op_Implicit" or "op_Explicit" ? "~" + docSignature.ReturnType : "");
            members.Add(new MemberEntry(isConstructor ? 0 : 2, title, text, Summary(id), HasAttribute(method.GetCustomAttributes(), "ObsoleteAttribute")));
        }
    }

    private string Parameters(MethodDefinition method, MethodSignature<string> signature, bool extension)
    {
        var parts = new string[signature.ParameterTypes.Length];
        var names = new string[parts.Length];
        var details = new Parameter?[parts.Length];
        foreach (var handle in method.GetParameters())
        {
            var parameter = reader.GetParameter(handle);
            if (parameter.SequenceNumber == 0 || parameter.SequenceNumber > parts.Length) continue;
            names[parameter.SequenceNumber - 1] = reader.GetString(parameter.Name);
            details[parameter.SequenceNumber - 1] = parameter;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var type = signature.ParameterTypes[i];
            var prefix = i == 0 && extension ? "this " : "";
            if (details[i] is { } parameter)
            {
                if (type.StartsWith("ref ", StringComparison.Ordinal))
                {
                    type = type[4..];
                    prefix += (parameter.Attributes & ParameterAttributes.Out) != 0 ? "out " : HasAttribute(parameter.GetCustomAttributes(), "IsReadOnlyAttribute") ? "in " : "ref ";
                }

                if (HasAttribute(parameter.GetCustomAttributes(), "ParamArrayAttribute")) prefix += "params ";
                var text = prefix + type + " " + names[i];
                if ((parameter.Attributes & ParameterAttributes.HasDefault) != 0) text += " = " + Constant(parameter.GetDefaultValue());
                parts[i] = text;
            }
            else
            {
                parts[i] = prefix + type;
            }
        }

        return string.Join(", ", parts);
    }

    private string Constant(ConstantHandle handle)
    {
        if (handle.IsNil) return "default";
        var constant = reader.GetConstant(handle);
        var blob = reader.GetBlobReader(constant.Value);
        return constant.TypeCode switch
        {
            ConstantTypeCode.NullReference => "null",
            ConstantTypeCode.Boolean => blob.ReadBoolean() ? "true" : "false",
            ConstantTypeCode.Char => "'" + blob.ReadChar() + "'",
            ConstantTypeCode.String => "\"" + blob.ReadUTF16(blob.Length) + "\"",
            ConstantTypeCode.SByte => blob.ReadSByte().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.Byte => blob.ReadByte().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.Int16 => blob.ReadInt16().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.UInt16 => blob.ReadUInt16().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.Int32 => blob.ReadInt32().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.UInt32 => blob.ReadUInt32().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.Int64 => blob.ReadInt64().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.UInt64 => blob.ReadUInt64().ToString(CultureInfo.InvariantCulture),
            ConstantTypeCode.Single => blob.ReadSingle().ToString("R", CultureInfo.InvariantCulture),
            ConstantTypeCode.Double => blob.ReadDouble().ToString("R", CultureInfo.InvariantCulture),
            _ => "default",
        };
    }

    private bool IsVisibleMember(MethodAttributes attributes) =>
        (attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Public
        || (!sealedType && (attributes & MethodAttributes.MemberAccessMask) is MethodAttributes.Family or MethodAttributes.FamORAssem);

    // The documentation id of a referenced type, without its generic arguments (Outer`1 → Outer`1).
    private string DocName(EntityHandle handle)
    {
        var name = handle.Kind switch
        {
            HandleKind.TypeDefinition => docIds.GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, 0),
            HandleKind.TypeReference => docIds.GetTypeFromReference(reader, (TypeReferenceHandle)handle, 0),
            HandleKind.TypeSpecification => reader.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(new GenericNameProvider(docIds), null),
            _ => "",
        };
        return name;
    }

    private static bool IsPublic(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public;

    private static string Access(bool isPublic) => isPublic ? "public " : "protected ";

    private static string Virtuality(MethodAttributes attributes)
    {
        if ((attributes & MethodAttributes.Abstract) != 0) return "abstract ";
        if ((attributes & MethodAttributes.Virtual) == 0 || (attributes & MethodAttributes.Final) != 0) return "";
        return (attributes & MethodAttributes.NewSlot) != 0 ? "virtual " : "override ";
    }

    private bool HasAttribute(CustomAttributeHandleCollection attributes, string name)
    {
        foreach (var handle in attributes)
        {
            var attribute = reader.GetCustomAttribute(handle);
            string? typeName = null;
            if (attribute.Constructor.Kind == HandleKind.MemberReference)
            {
                var parent = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor).Parent;
                if (parent.Kind == HandleKind.TypeReference) typeName = reader.GetString(reader.GetTypeReference((TypeReferenceHandle)parent).Name);
            }
            else if (attribute.Constructor.Kind == HandleKind.MethodDefinition)
            {
                typeName = reader.GetString(reader.GetTypeDefinition(reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor).GetDeclaringType()).Name);
            }

            if (typeName == name) return true;
        }

        return false;
    }

    private string? Summary(string id)
    {
        if (!docs.TryGetValue(id, out var member)) return null;
        var summary = member.Element("summary");
        if (summary is null)
        {
            if (member.Element("inheritdoc") is null) return null;
            // "P:Type.Member(…)" → the same member on an interface or the base type.
            var kind = id[..2];
            var rest = id[2..];
            var paren = rest.IndexOf('(');
            var head = paren < 0 ? rest : rest[..paren];
            var memberName = head[(head.LastIndexOf('.') + 1)..] + (paren < 0 ? "" : rest[paren..]);
            foreach (var source in inheritedFrom)
            {
                var inherited = Summary(kind + source + "." + memberName);
                if (inherited is not null) return inherited;
            }

            return null;
        }

        var text = new StringBuilder();
        Append(summary, text);
        return string.Join(" ", text.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static void Append(XElement element, StringBuilder text)
    {
        foreach (var node in element.Nodes())
        {
            switch (node)
            {
                case XText t:
                    text.Append(t.Value);
                    break;
                case XElement e when e.Name == "see" || e.Name == "seealso":
                    var target = (string?)e.Attribute("cref") ?? (string?)e.Attribute("langword") ?? (string?)e.Attribute("href") ?? "";
                    var shown = e.Value.Length > 0 ? e.Value : ShortName(target);
                    text.Append('`').Append(shown).Append('`');
                    break;
                case XElement e when e.Name == "paramref" || e.Name == "typeparamref":
                    text.Append('`').Append((string?)e.Attribute("name")).Append('`');
                    break;
                case XElement e when e.Name == "c":
                    text.Append('`').Append(e.Value).Append('`');
                    break;
                case XElement e:
                    text.Append(' ');
                    Append(e, text);
                    text.Append(' ');
                    break;
            }
        }
    }

    private static string ShortName(string cref)
    {
        var name = cref.Length > 2 && cref[1] == ':' ? cref[2..] : cref;
        var paren = name.IndexOf('(');
        if (paren >= 0) name = name[..paren];
        var parts = name.Split('.');
        var last = parts[^1];
        if (parts.Length > 1 && cref.StartsWith("T:", StringComparison.Ordinal) is false && char.IsUpper(parts[^2][0]) && cref.Length > 1 && cref[1] == ':')
        {
            last = StripArity(parts[^2]) + "." + last;
        }

        return StripArity(last).Replace("#ctor", "constructor", StringComparison.Ordinal);
    }

    private static string StripArity(string name)
    {
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }

    public string RenderNamespace(string assembly, string ns, List<TypeEntry> types)
    {
        var text = new StringBuilder();
        text.AppendLine($"# {ns}");
        text.AppendLine();
        text.AppendLine($"Assembly `{assembly}`. [Index](../README.md)");
        foreach (var type in types)
        {
            text.AppendLine();
            text.AppendLine($"## {type.DisplayName}");
            text.AppendLine();
            text.AppendLine("```csharp");
            if (type.Obsolete) text.AppendLine("[Obsolete]");
            text.AppendLine(type.Declaration);
            text.AppendLine("```");
            if (type.Summary is not null)
            {
                text.AppendLine();
                text.AppendLine(type.Summary);
            }

            if (type.Members.Count == 0) continue;
            text.AppendLine();
            foreach (var member in type.Members.OrderBy(m => m.Order).ThenBy(m => m.Name, StringComparer.Ordinal).ThenBy(m => m.Signature, StringComparer.Ordinal))
            {
                var line = "- `" + member.Signature.Replace("`", "", StringComparison.Ordinal) + "`" + (member.Obsolete ? " *(obsolete)*" : "");
                if (member.Summary is not null) line += ": " + member.Summary;
                text.AppendLine(line);
            }
        }

        return text.ToString();
    }
}

// C# display names, without namespaces.
sealed class DisplayProvider : ISignatureTypeProvider<string, GenericContext>
{
    public string Name(MetadataReader reader, EntityHandle handle, GenericContext context) => handle.Kind switch
    {
        HandleKind.TypeDefinition => GetTypeFromDefinition(reader, (TypeDefinitionHandle)handle, 0),
        HandleKind.TypeReference => GetTypeFromReference(reader, (TypeReferenceHandle)handle, 0),
        HandleKind.TypeSpecification => GetTypeFromSpecification(reader, context, (TypeSpecificationHandle)handle, 0),
        _ => "?",
    };

    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
    {
        PrimitiveTypeCode.Boolean => "bool",
        PrimitiveTypeCode.Byte => "byte",
        PrimitiveTypeCode.SByte => "sbyte",
        PrimitiveTypeCode.Char => "char",
        PrimitiveTypeCode.Int16 => "short",
        PrimitiveTypeCode.UInt16 => "ushort",
        PrimitiveTypeCode.Int32 => "int",
        PrimitiveTypeCode.UInt32 => "uint",
        PrimitiveTypeCode.Int64 => "long",
        PrimitiveTypeCode.UInt64 => "ulong",
        PrimitiveTypeCode.Single => "float",
        PrimitiveTypeCode.Double => "double",
        PrimitiveTypeCode.String => "string",
        PrimitiveTypeCode.Object => "object",
        PrimitiveTypeCode.Void => "void",
        PrimitiveTypeCode.IntPtr => "nint",
        PrimitiveTypeCode.UIntPtr => "nuint",
        _ => typeCode.ToString(),
    };

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = Strip(reader.GetString(type.Name));
        return type.GetDeclaringType() is { IsNil: false } parent ? GetTypeFromDefinition(reader, parent, 0) + "." + name : name;
    }

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeReference(handle);
        var name = Strip(reader.GetString(type.Name));
        return type.ResolutionScope.Kind == HandleKind.TypeReference
            ? GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) + "." + name
            : name switch { "Decimal" when reader.GetString(type.Namespace) == "System" => "decimal", _ => name };
    }

    public string GetTypeFromSpecification(MetadataReader reader, GenericContext genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
        reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

    public string GetByReferenceType(string elementType) => "ref " + elementType;

    public string GetPointerType(string elementType) => elementType + "*";

    public string GetPinnedType(string elementType) => elementType;

    public string GetFunctionPointerType(MethodSignature<string> signature) => "delegate*<" + string.Join(", ", signature.ParameterTypes.Append(signature.ReturnType)) + ">";

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
    {
        if (genericType == "Nullable" && typeArguments.Length == 1) return typeArguments[0] + "?";
        if (genericType == "ValueTuple") return "(" + string.Join(", ", typeArguments) + ")";
        // A nested type of a generic type carries its parent's arguments first: Outer<T>.Inner shows as Outer.Inner<T>.
        return genericType + "<" + string.Join(", ", typeArguments) + ">";
    }

    public string GetGenericMethodParameter(GenericContext genericContext, int index) => genericContext.MethodParameters[index];

    public string GetGenericTypeParameter(GenericContext genericContext, int index) => genericContext.TypeParameters[index];

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) =>
        modifier == "IsExternalInit" ? unmodifiedType + "§init" : unmodifiedType;

    private static string Strip(string name)
    {
        var tick = name.IndexOf('`');
        return tick < 0 ? name : name[..tick];
    }
}

// The type names of XML documentation ids (ECMA-334 annex D).
sealed class DocIdProvider : ISignatureTypeProvider<string, object?>
{
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => "System." + typeCode switch
    {
        PrimitiveTypeCode.IntPtr => "IntPtr",
        PrimitiveTypeCode.UIntPtr => "UIntPtr",
        _ => typeCode.ToString(),
    };

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeDefinition(handle);
        var name = reader.GetString(type.Name);
        if (type.GetDeclaringType() is { IsNil: false } parent) return GetTypeFromDefinition(reader, parent, 0) + "." + name;
        var ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
    {
        var type = reader.GetTypeReference(handle);
        var name = reader.GetString(type.Name);
        if (type.ResolutionScope.Kind == HandleKind.TypeReference) return GetTypeFromReference(reader, (TypeReferenceHandle)type.ResolutionScope, 0) + "." + name;
        var ns = reader.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
        reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

    public string GetSZArrayType(string elementType) => elementType + "[]";

    public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + string.Join(",", Enumerable.Repeat("0:", shape.Rank)) + "]";

    public string GetByReferenceType(string elementType) => elementType + "@";

    public string GetPointerType(string elementType) => elementType + "*";

    public string GetPinnedType(string elementType) => elementType;

    public string GetFunctionPointerType(MethodSignature<string> signature) => "function";

    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments)
    {
        // Each generic segment loses its arity and takes its share of the arguments: Outer`1.Inner`1 → Outer{A}.Inner{B}.
        var segments = genericType.Split('.');
        var result = new List<string>();
        var next = 0;
        foreach (var segment in segments)
        {
            var tick = segment.IndexOf('`');
            if (tick < 0)
            {
                result.Add(segment);
                continue;
            }

            var count = int.Parse(segment[(tick + 1)..], CultureInfo.InvariantCulture);
            result.Add(segment[..tick] + "{" + string.Join(",", typeArguments.Skip(next).Take(count)) + "}");
            next += count;
        }

        return string.Join(".", result);
    }

    public string GetGenericMethodParameter(object? genericContext, int index) => "``" + index.ToString(CultureInfo.InvariantCulture);

    public string GetGenericTypeParameter(object? genericContext, int index) => "`" + index.ToString(CultureInfo.InvariantCulture);

    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
}

// A generic instantiation reduced to its generic type's documentation id (IFoo{System.String} → IFoo`1).
sealed class GenericNameProvider(DocIdProvider inner) : ISignatureTypeProvider<string, object?>
{
    public string GetPrimitiveType(PrimitiveTypeCode typeCode) => inner.GetPrimitiveType(typeCode);
    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => inner.GetTypeFromDefinition(reader, handle, rawTypeKind);
    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => inner.GetTypeFromReference(reader, handle, rawTypeKind);
    public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
        reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);
    public string GetSZArrayType(string elementType) => elementType + "[]";
    public string GetArrayType(string elementType, ArrayShape shape) => elementType;
    public string GetByReferenceType(string elementType) => elementType;
    public string GetPointerType(string elementType) => elementType;
    public string GetPinnedType(string elementType) => elementType;
    public string GetFunctionPointerType(MethodSignature<string> signature) => "function";
    public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType;
    public string GetGenericMethodParameter(object? genericContext, int index) => "``" + index.ToString(CultureInfo.InvariantCulture);
    public string GetGenericTypeParameter(object? genericContext, int index) => "`" + index.ToString(CultureInfo.InvariantCulture);
    public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;
}
