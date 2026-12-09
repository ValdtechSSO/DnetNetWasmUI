using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: OptimizeShowcaseSite <site-directory>");
    return 1;
}

var siteDir = Path.GetFullPath(args[0]);
var indexPath = Path.Combine(siteDir, "index.html");
if (!File.Exists(indexPath))
{
    Console.Error.WriteLine($"index.html not found in '{siteDir}'.");
    return 1;
}

// 1. Remove build-only artifacts that the browser never downloads.
foreach (var ext in new[] { "*.dll", "*.pdb", "*.d.mts" })
{
    foreach (var file in Directory.EnumerateFiles(siteDir, ext, SearchOption.AllDirectories))
        File.Delete(file);
}

var htmlFiles = Directory.EnumerateFiles(siteDir, "*.html", SearchOption.AllDirectories)
    .ToDictionary(path => path, path => File.ReadAllText(path, Encoding.UTF8), StringComparer.Ordinal);
var indexHtml = htmlFiles[indexPath];

// 2. Bundle local theme + showcase CSS (everything after dnet-styles.css) into one content-hashed stylesheet.
var cssLinkRegex = new Regex(
    @"^[ \t]*<link rel=""stylesheet"" href=""((?!https?:)(?!/?css/bootstrap/)(?!/?_content/Dnet\.NetWasm/)[^""]+\.css)"" />\r?\n?",
    RegexOptions.Multiline | RegexOptions.CultureInvariant);

var cssMatches = cssLinkRegex.Matches(indexHtml);
if (cssMatches.Count > 1)
{
    var bundled = new StringBuilder();
    var bundledPaths = new List<string>(cssMatches.Count);
    foreach (Match match in cssMatches)
    {
        var href = match.Groups[1].Value;
        var relPath = href.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.Combine(siteDir, relPath);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException($"Stylesheet referenced by index.html was not found: '{href}'.", fullPath);
        bundled.Append("/* ").Append(href).Append(" */\n");
        bundled.Append(File.ReadAllText(fullPath, Encoding.UTF8));
        bundled.Append('\n');
        bundledPaths.Add(fullPath);
    }

    var bundleBytes = Encoding.UTF8.GetBytes(bundled.ToString());
    var cssHash = ShortHash(bundleBytes);
    var bundleHref = $"css/showcase.{cssHash}.css";
    var bundleFile = Path.Combine(siteDir, "css", $"showcase.{cssHash}.css");
    Directory.CreateDirectory(Path.GetDirectoryName(bundleFile)!);
    File.WriteAllBytes(bundleFile, bundleBytes);

    foreach (var path in htmlFiles.Keys.ToArray())
    {
        var firstReplaced = false;
        htmlFiles[path] = cssLinkRegex.Replace(htmlFiles[path], _ =>
        {
            if (firstReplaced) return string.Empty;
            firstReplaced = true;
            return $"  <link rel=\"stylesheet\" href=\"{bundleHref}\" />\n";
        });
    }

    // Remove the unbundled showcase-only CSS files; keep _content/ package assets intact.
    var contentRoot = Path.Combine(siteDir, "_content") + Path.DirectorySeparatorChar;
    foreach (var path in bundledPaths)
    {
        if (!path.StartsWith(contentRoot, StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            File.Delete(path);
    }

    Console.WriteLine($"Bundled {cssMatches.Count} stylesheets -> {bundleHref} ({bundleBytes.Length:N0} B).");
}

// 3. Fingerprint browser/ by content, and fingerprint app.mjs so both are immutable-cacheable.
var browserDir = Path.Combine(siteDir, "browser");
var entryModulePath = Path.Combine(browserDir, "Dnet.NetWasm.Showcase.mjs");
var appModulePath = Path.Combine(siteDir, "app.mjs");
if (Directory.Exists(browserDir) && File.Exists(entryModulePath) && File.Exists(appModulePath))
{
    // A worker can change independently of the page's compiler fingerprint. The URL
    // names the whole immutable directory, including authored worker entry modules.
    using var directoryHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    foreach (var file in Directory.EnumerateFiles(browserDir, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
    {
        var relative = Path.GetRelativePath(browserDir, file).Replace(Path.DirectorySeparatorChar, '/');
        directoryHash.AppendData(Encoding.UTF8.GetBytes(relative + "\0"));
        using var stream = File.OpenRead(file);
        directoryHash.AppendData(SHA256.HashData(stream));
    }
    var fingerprint = Convert.ToHexStringLower(directoryHash.GetHashAndReset())[..12];

    var fingerprintedBrowserName = $"browser-{fingerprint}";
    var fingerprintedBrowserDir = Path.Combine(siteDir, fingerprintedBrowserName);
    if (Directory.Exists(fingerprintedBrowserDir))
        Directory.Delete(fingerprintedBrowserDir, recursive: true);
    Directory.Move(browserDir, fingerprintedBrowserDir);

    var appText = File.ReadAllText(appModulePath, Encoding.UTF8);
    var updatedAppText = appText.Replace("\"./browser/", $"\"./{fingerprintedBrowserName}/", StringComparison.Ordinal);
    if (updatedAppText == appText)
        throw new InvalidOperationException("app.mjs did not contain expected './browser/' import.");

    var appBytes = Encoding.UTF8.GetBytes(updatedAppText);
    var appHash = ShortHash(appBytes);
    var appHref = $"app.{appHash}.mjs";
    File.WriteAllBytes(Path.Combine(siteDir, appHref), appBytes);
    File.Delete(appModulePath);

    foreach (var path in htmlFiles.Keys.ToArray())
    {
        var updated = Regex.Replace(
            htmlFiles[path],
            @"href=""([^""]*/)?browser/",
            $"href=\"$1{fingerprintedBrowserName}/",
            RegexOptions.CultureInvariant);
        updated = Regex.Replace(
            updated,
            @"src=""([^""]*/)?app\.mjs""",
            $"src=\"$1{appHref}\"",
            RegexOptions.CultureInvariant);
        htmlFiles[path] = updated;
    }

    Console.WriteLine($"Fingerprinted browser/ -> {fingerprintedBrowserName}/ and app.mjs -> {appHref} ({htmlFiles.Count} HTML files updated).");
}

var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
foreach (var (path, content) in htmlFiles)
    File.WriteAllText(path, content, utf8NoBom);

// 4. Pre-compress text and Wasm assets with Brotli (quality 11) and Gzip (level 9) in parallel.
var compressibleExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    ".html", ".css", ".js", ".mjs", ".json", ".wasm", ".svg", ".type-symbols", ".tz-info",
};

var filesToCompress = Directory.EnumerateFiles(siteDir, "*", SearchOption.AllDirectories)
    .Where(path => compressibleExtensions.Contains(Path.GetExtension(path)) && new FileInfo(path).Length > 1024)
    .ToArray();

long totalRaw = 0, totalGzip = 0, totalBrotli = 0;
Parallel.ForEach(filesToCompress, path =>
{
    var raw = File.ReadAllBytes(path);
    var mtime = File.GetLastWriteTimeUtc(path);
    Interlocked.Add(ref totalRaw, raw.Length);

    var gzBytes = CompressGzip(raw);
    if (gzBytes.Length < raw.Length)
    {
        var gzPath = path + ".gz";
        File.WriteAllBytes(gzPath, gzBytes);
        File.SetLastWriteTimeUtc(gzPath, mtime);
        Interlocked.Add(ref totalGzip, gzBytes.Length);
    }
    else
    {
        Interlocked.Add(ref totalGzip, raw.Length);
    }

    var brBytes = CompressBrotli(raw);
    if (brBytes.Length < raw.Length)
    {
        var brPath = path + ".br";
        File.WriteAllBytes(brPath, brBytes);
        File.SetLastWriteTimeUtc(brPath, mtime);
        Interlocked.Add(ref totalBrotli, brBytes.Length);
    }
    else
    {
        Interlocked.Add(ref totalBrotli, raw.Length);
    }
});

Console.WriteLine($"Pre-compressed {filesToCompress.Length} files: raw {totalRaw:N0} B -> gzip {totalGzip:N0} B -> brotli {totalBrotli:N0} B.");
return 0;

static string ShortHash(byte[] bytes) =>
    Convert.ToHexStringLower(SHA256.HashData(bytes))[..12];

static byte[] CompressGzip(byte[] raw)
{
    using var output = new MemoryStream(raw.Length / 2);
    using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        gzip.Write(raw, 0, raw.Length);
    return output.ToArray();
}

static byte[] CompressBrotli(byte[] raw)
{
    var maxLength = BrotliEncoder.GetMaxCompressedLength(raw.Length);
    var buffer = new byte[maxLength];
    if (!BrotliEncoder.TryCompress(raw, buffer, out var written, quality: 11, window: 22))
        throw new InvalidOperationException("Brotli compression failed.");
    return buffer.AsSpan(0, written).ToArray();
}
