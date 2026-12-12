using System.Globalization;
using System.Text;
using Dnet.Docling;

// Expand the original Adobe text files independently of the generator. Check
// every inherited code too, since an override can change a parent's result.
if (args.Length != 1) throw new ArgumentException("Supply the parent directory of the two Adobe checkouts.");
var cache = new PdfCMap.Cache();
int maps = 0, codes = 0, strings = 0;
foreach (var folder in new[] { "Adobe-Japan1-7","Adobe-GB1-6","Adobe-CNS1-7","Adobe-Korea1-2","Adobe-KR-9" })
{
    string dir = Path.Combine(args[0],"cmap-resources",folder,"CMap");
    foreach (string file in Directory.EnumerateFiles(dir))
    {
        string name = Path.GetFileName(file);
        var map = cache.Named("/"+name) ?? throw new InvalidDataException("Missing CMap "+name);
        var expected = new Dictionary<string,int>();
        Expand(file,expected,0);
        foreach (var (hex,cid) in expected)
        {
            string token = Encoding.Latin1.GetString(Convert.FromHexString(hex));
            int cursor = 0;
            long code = map.Next(token,ref cursor);
            int found = map.Lookup(code,out _);
            if (found != cid || cursor != token.Length)
                throw new InvalidDataException($"{name} <{hex}> expected CID {cid}, got {found} in {cursor} bytes.");
            codes++;
        }
        maps++;
    }

    string collection = folder.Split('-')[1];
    string path = Path.Combine(args[0],"mapping-resources-pdf","pdf2unicode","Adobe-"+collection+"-UCS2");
    var values = cache.ToUnicode(collection) ?? throw new InvalidDataException("Missing collection "+collection);
    foreach (var (first,last,_,target) in Entries(path,"bf"))
    {
        var chars = Encoding.BigEndianUnicode.GetChars(Convert.FromHexString(target));
        for (long i = first; i <= last; i++)
        {
            if (values[i] != new string(chars)) throw new InvalidDataException($"{collection} CID {i} differs.");
            chars[^1]++;
            strings++;
        }
    }
}
Console.WriteLine($"{maps} CMaps, {codes} source codes and {strings} CID strings matched.");
return maps == 180 && codes == 2569574 && strings == 113496 ? 0 : 1;

static void Expand(string path,Dictionary<string,int> values,int depth)
{
    if (depth > 8) throw new InvalidDataException("Invalid inheritance.");
    foreach (string line in File.ReadLines(path))
    {
        if (!line.EndsWith(" usecmap",StringComparison.Ordinal)) continue;
        string parent = line[1..].Split(' ')[0];
        if (parent != Path.GetFileName(parent)) throw new InvalidDataException();
        Expand(Path.Combine(Path.GetDirectoryName(path)!,parent),values,depth+1);
    }
    foreach (var (first,last,width,target) in Entries(path,"cid"))
    {
        int cid = int.Parse(target,CultureInfo.InvariantCulture);
        string format = "X"+width;
        for (long i = first; i <= last; i++) values[i.ToString(format,CultureInfo.InvariantCulture)] = cid++;
    }
}

static IEnumerable<(long First,long Last,int Width,string Target)> Entries(string path,string kind)
{
    string single = " begin"+kind+"char", range = " begin"+kind+"range";
    bool active = false;
    foreach (string line in File.ReadLines(path))
    {
        if (line.EndsWith(single,StringComparison.Ordinal) || line.EndsWith(range,StringComparison.Ordinal))
            active = true;
        else if (line.StartsWith("end",StringComparison.Ordinal)) active = false;
        else if (active)
        {
            string[] fields = line.Split([' ','\t','<','>'],StringSplitOptions.RemoveEmptyEntries);
            long start = Convert.ToInt64(fields[0],16);
            long end = fields.Length == 2 ? start : Convert.ToInt64(fields[1],16);
            if (end < start || end-start > 65535) throw new InvalidDataException();
            yield return (start,end,fields[0].Length,fields[^1]);
        }
    }
}
