using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Storefront;

// A small "online shop" workload: several request handlers that parse, validate, price, rank and render orders on the thread pool,
// a background report builder and a cache warmer. It exists to produce a realistic CPU trace with recognizable method names.
public static class Program
{
    public static async Task Main(string[] args)
    {
        var seconds = args.Length > 0 ? double.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture) : 4;
        var catalog = Catalog.Build(4000);
        var stop = Stopwatch.StartNew();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));

        var report = new Thread(() => ReportBuilder.Run(catalog, cts.Token)) { Name = "Report builder", IsBackground = true };
        report.Start();
        var warmer = Task.Run(() => CacheWarmer.Run(catalog, cts.Token));

        var handled = 0L;
        var workers = Enumerable.Range(0, Math.Max(2, Math.Min(6, Environment.ProcessorCount - 2))).Select(async w =>
        {
            var random = new Random(1000 + w);
            while (!cts.IsCancellationRequested)
            {
                var kind = random.Next(100);
                if (kind < 45) await RequestPipeline.HandleCheckout(catalog, random);
                else if (kind < 75) RequestPipeline.HandleSearch(catalog, random);
                else if (kind < 90) RequestPipeline.HandleRecommendations(catalog, random);
                else await RequestPipeline.HandleInvoice(catalog, random);
                Interlocked.Increment(ref handled);
            }
        }).Select(t => Task.Run(() => t)).ToArray();

        await Task.WhenAll(workers);
        await warmer;
        report.Join();
        Console.WriteLine($"handled {handled} requests in {stop.Elapsed.TotalSeconds:0.0}s");
    }
}

public sealed record Product(int Id, string Name, string Category, decimal Price, int Stock, string[] Tags, string Description);
public sealed record OrderLine(int ProductId, int Quantity);
public sealed record Order(Guid Id, string Customer, string Email, string Coupon, List<OrderLine> Lines, DateTime Placed);
public sealed record PricedOrder(Guid Id, decimal Subtotal, decimal Discount, decimal Tax, decimal Total, string Signature);

public static class Catalog
{
    private static readonly string[] Categories = ["audio", "books", "camping", "coffee", "games", "garden", "kitchen", "music", "office", "sport"];
    private static readonly string[] Words = ["amber", "brisk", "cedar", "delta", "ember", "flint", "grove", "harbor", "ivory", "jade", "kestrel", "lumen",
        "maple", "nimbus", "onyx", "prairie", "quartz", "river", "slate", "tundra", "umber", "violet", "willow", "zephyr"];

    public static Product[] Build(int count)
    {
        var random = new Random(7);
        var products = new Product[count];
        for (var i = 0; i < count; i++)
        {
            var name = Words[random.Next(Words.Length)] + " " + Words[random.Next(Words.Length)] + " " + (i % 97);
            var description = string.Join(' ', Enumerable.Range(0, 40).Select(_ => Words[random.Next(Words.Length)]));
            products[i] = new Product(i, name, Categories[random.Next(Categories.Length)], Math.Round((decimal)(random.NextDouble() * 400 + 3), 2),
                random.Next(0, 500), [Words[random.Next(Words.Length)], Words[random.Next(Words.Length)], Words[random.Next(Words.Length)]], description);
        }
        return products;
    }
}

public static class RequestPipeline
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };

    public static async Task HandleCheckout(Product[] catalog, Random random)
    {
        var body = OrderFactory.RandomOrderJson(catalog, random, Json);
        var order = JsonSerializer.Deserialize<Order>(body, Json)!;
        OrderValidator.Validate(order, catalog);
        var priced = PricingEngine.Price(order, catalog);
        await Task.Yield();
        var payload = JsonSerializer.SerializeToUtf8Bytes(priced, Json);
        ResponseCompressor.Compress(payload);
    }

    public static void HandleSearch(Product[] catalog, Random random)
    {
        var query = SearchIndex.RandomQuery(random);
        var hits = SearchIndex.Search(catalog, query);
        JsonSerializer.Serialize(hits.Take(25), Json);
    }

    public static void HandleRecommendations(Product[] catalog, Random random)
    {
        var seed = catalog[random.Next(catalog.Length)];
        var ranked = Recommender.Similar(catalog, seed, 12);
        JsonSerializer.Serialize(ranked, Json);
    }

    public static async Task HandleInvoice(Product[] catalog, Random random)
    {
        var body = OrderFactory.RandomOrderJson(catalog, random, Json);
        var order = JsonSerializer.Deserialize<Order>(body, Json)!;
        var priced = PricingEngine.Price(order, catalog);
        var html = InvoiceRenderer.Render(order, priced, catalog);
        await Task.Delay(1);
        ResponseCompressor.Compress(Encoding.UTF8.GetBytes(html));
    }
}

public static class OrderFactory
{
    public static string RandomOrderJson(Product[] catalog, Random random, JsonSerializerOptions json)
    {
        var lines = new List<OrderLine>();
        for (var i = random.Next(3, 28); i > 0; i--) lines.Add(new OrderLine(random.Next(catalog.Length), random.Next(1, 6)));
        var name = "customer" + random.Next(100_000);
        var order = new Order(Guid.NewGuid(), name, name + "@example.com", random.Next(4) == 0 ? "SPRING-" + random.Next(10, 40) : "", lines, DateTime.UtcNow);
        return JsonSerializer.Serialize(order, json);
    }
}

public static partial class OrderValidator
{
    [GeneratedRegex(@"^[a-z0-9._%+-]+@[a-z0-9.-]+\.[a-z]{2,}$", RegexOptions.IgnoreCase)]
    private static partial Regex Email();

    [GeneratedRegex(@"^(?<name>[A-Z]+)-(?<percent>\d{1,2})$")]
    private static partial Regex Coupon();

    public static void Validate(Order order, Product[] catalog)
    {
        if (!Email().IsMatch(order.Email)) throw new InvalidOperationException("email");
        if (order.Coupon.Length > 0 && !Coupon().IsMatch(order.Coupon)) throw new InvalidOperationException("coupon");
        CheckStock(order, catalog);
        DetectDuplicates(order);
    }

    private static void CheckStock(Order order, Product[] catalog)
    {
        foreach (var line in order.Lines)
            if (catalog[line.ProductId].Stock < 0 || line.Quantity <= 0) throw new InvalidOperationException("stock");
    }

    private static void DetectDuplicates(Order order)
    {
        var seen = new HashSet<int>();
        var merged = order.Lines.GroupBy(l => l.ProductId).Select(g => new OrderLine(g.Key, g.Sum(l => l.Quantity))).ToList();
        foreach (var line in merged) seen.Add(line.ProductId);
    }
}

public static class PricingEngine
{
    public static PricedOrder Price(Order order, Product[] catalog)
    {
        var subtotal = 0m;
        foreach (var line in order.Lines) subtotal += LinePrice(catalog[line.ProductId], line.Quantity);
        var discount = ApplyCoupon(order.Coupon, subtotal) + VolumeDiscount(order, catalog);
        var tax = TaxCalculator.Compute(order, catalog, subtotal - discount);
        var total = Math.Round(subtotal - discount + tax, 2);
        return new PricedOrder(order.Id, subtotal, discount, tax, total, Sign(order, total));
    }

    private static decimal LinePrice(Product product, int quantity)
    {
        var price = product.Price * quantity;
        if (quantity >= 4) price *= 0.95m;
        return decimal.Round(price, 2, MidpointRounding.ToEven);
    }

    private static decimal ApplyCoupon(string coupon, decimal subtotal)
    {
        if (coupon.Length == 0) return 0;
        var percent = int.Parse(coupon.AsSpan(coupon.IndexOf('-') + 1));
        return Math.Round(subtotal * percent / 100m, 2);
    }

    private static decimal VolumeDiscount(Order order, Product[] catalog)
    {
        var byCategory = new Dictionary<string, decimal>();
        foreach (var line in order.Lines)
        {
            var product = catalog[line.ProductId];
            byCategory[product.Category] = byCategory.GetValueOrDefault(product.Category) + product.Price * line.Quantity;
        }
        return byCategory.Values.Where(v => v > 600).Sum(v => v * 0.03m);
    }

    private static string Sign(Order order, decimal total)
    {
        var data = Encoding.UTF8.GetBytes(order.Id.ToString("N") + "|" + order.Customer + "|" + total.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var hash = data;
        for (var i = 0; i < 40; i++) hash = SHA256.HashData(hash);
        return Convert.ToHexString(hash);
    }
}

public static class TaxCalculator
{
    public static decimal Compute(Order order, Product[] catalog, decimal taxable)
    {
        var rate = 0m;
        var units = 0;
        foreach (var line in order.Lines)
        {
            rate += RateFor(catalog[line.ProductId].Category) * line.Quantity;
            units += line.Quantity;
        }
        return Math.Round(taxable * (rate / Math.Max(1, units)), 2);
    }

    private static decimal RateFor(string category) => category switch
    {
        "books" => 0.04m, "coffee" or "kitchen" => 0.10m, "garden" or "camping" => 0.12m, _ => 0.21m,
    };
}

public static class SearchIndex
{
    private static readonly string[] Terms = ["amber", "cedar", "ember", "grove", "jade", "lumen", "onyx", "river", "slate", "violet", "zeph", "ma", "qu"];

    public static string RandomQuery(Random random) => Terms[random.Next(Terms.Length)] + " " + Terms[random.Next(Terms.Length)];

    public static List<Product> Search(Product[] catalog, string query)
    {
        var terms = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var scored = new List<(Product Product, double Score)>();
        foreach (var product in catalog)
        {
            var score = Score(product, terms);
            if (score > 0) scored.Add((product, score));
        }
        scored.Sort((a, b) => b.Score.CompareTo(a.Score));
        return scored.Take(50).Select(s => s.Product).ToList();
    }

    private static double Score(Product product, string[] terms)
    {
        var score = 0.0;
        foreach (var term in terms)
        {
            if (product.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) score += 5;
            score += CountOccurrences(product.Description, term) * 0.7;
            foreach (var tag in product.Tags) if (tag.StartsWith(term, StringComparison.Ordinal)) score += 2;
        }
        return score;
    }

    private static int CountOccurrences(string text, string term)
    {
        var count = 0;
        for (var at = text.IndexOf(term, StringComparison.Ordinal); at >= 0; at = text.IndexOf(term, at + term.Length, StringComparison.Ordinal)) count++;
        return count;
    }
}

public static class Recommender
{
    public static List<Product> Similar(Product[] catalog, Product seed, int count)
    {
        Span<float> seedVector = stackalloc float[64];
        Span<float> vector = stackalloc float[64];
        Vectorize(seed, seedVector);
        var ranked = new List<(Product Product, double Distance)>(catalog.Length);
        foreach (var product in catalog)
        {
            if (product.Id == seed.Id) continue;
            vector.Clear();
            Vectorize(product, vector);
            ranked.Add((product, Cosine(seedVector, vector)));
        }
        ranked.Sort((a, b) => b.Distance.CompareTo(a.Distance));
        return ranked.Take(count).Select(p => p.Product).ToList();
    }

    private static void Vectorize(Product product, Span<float> vector)
    {
        var description = product.Description.AsSpan();
        foreach (var range in description.Split(' ')) vector[(int)((uint)string.GetHashCode(description[range]) % 64)] += 1f;
        foreach (var tag in product.Tags) vector[(int)((uint)tag.GetHashCode() % 64)] += 3f;
    }

    private static double Cosine(ReadOnlySpan<float> a, ReadOnlySpan<float> b)
    {
        double dot = 0, na = 0, nb = 0;
        for (var i = 0; i < a.Length; i++) { dot += a[i] * b[i]; na += a[i] * a[i]; nb += b[i] * b[i]; }
        return dot / (Math.Sqrt(na) * Math.Sqrt(nb) + 1e-9);
    }
}

public static class InvoiceRenderer
{
    public static string Render(Order order, PricedOrder priced, Product[] catalog)
    {
        var html = new StringBuilder(4096);
        html.Append("<html><body><h1>Invoice ").Append(order.Id).Append("</h1><table>");
        foreach (var line in order.Lines.OrderBy(l => catalog[l.ProductId].Name, StringComparer.OrdinalIgnoreCase))
        {
            var product = catalog[line.ProductId];
            html.Append("<tr><td>").Append(Escape(product.Name)).Append("</td><td>").Append(line.Quantity).Append("</td><td>")
                .Append((product.Price * line.Quantity).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).Append("</td></tr>");
        }
        html.Append("</table><p>Total ").Append(priced.Total).Append("</p><small>").Append(priced.Signature).Append("</small></body></html>");
        return html.ToString();
    }

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}

public static class ResponseCompressor
{
    public static byte[] Compress(byte[] payload)
    {
        using var output = new MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest)) gzip.Write(payload);
        return output.ToArray();
    }
}

public static class ReportBuilder
{
    public static void Run(Product[] catalog, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var byCategory = catalog.GroupBy(p => p.Category)
                .Select(g => new { Category = g.Key, Value = g.Sum(p => p.Price * p.Stock), Top = g.OrderByDescending(p => p.Price).Take(5).ToArray() })
                .OrderByDescending(g => g.Value).ToList();
            var text = new StringBuilder();
            foreach (var row in byCategory) text.Append(row.Category).Append(':').Append(row.Value).Append(';').Append(Median(row.Top.Select(p => p.Price))).AppendLine();
            Checksum(text.ToString());
            Thread.Sleep(15);
        }
    }

    private static decimal Median(IEnumerable<decimal> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
    }

    private static string Checksum(string text) => Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(text)));
}

public static class CacheWarmer
{
    private static readonly ConcurrentDictionary<string, string[]> Cache = new();

    public static void Run(Product[] catalog, CancellationToken stop)
    {
        var random = new Random(99);
        while (!stop.IsCancellationRequested)
        {
            var product = catalog[random.Next(catalog.Length)];
            Cache[product.Name] = Tokenize(product.Description);
            if (Cache.Count > 2000) Cache.Clear();
            Thread.SpinWait(20_000);
        }
    }

    private static string[] Tokenize(string text) => text.Split(' ').Select(w => w.ToUpperInvariant()).Distinct().OrderBy(w => w, StringComparer.Ordinal).ToArray();
}
