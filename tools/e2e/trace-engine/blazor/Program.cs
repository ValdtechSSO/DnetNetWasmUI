using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

// A Blazor WebAssembly application with no components: the least Blazor needs to start. The page then asks the runtime for
// TraceEngine.Blazor.Exports (see wwwroot/index.html) and calls the engine from JavaScript, as the trace viewer's worker does.
await WebAssemblyHostBuilder.CreateDefault(args).Build().RunAsync();
