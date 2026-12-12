using System;

namespace TraceViewer.Engine;

/// <summary>
/// Lets the engine's Exports.cs compile here as it is. That file marks its methods with NetWasm's <c>[JSExport("name")]</c>; .NET's
/// own <c>JSExportAttribute</c> takes no name. Inside the engine's namespace this attribute is found before the one that file
/// imports with <c>using</c>, so the methods compile as plain static methods and <see cref="TraceEngine.Blazor.Exports"/> exports them.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class JSExportAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
