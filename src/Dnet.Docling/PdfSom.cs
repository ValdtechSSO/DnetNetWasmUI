namespace Dnet.Docling;

internal sealed partial class PdfReader
{
    private sealed partial class FormCalc
    {
        // Only expose dataset leaves bound to supported controls. Never
        // resolve a script through arbitrary XML, network or host objects.
        private readonly Dictionary<string,string?> bindings = [];

        internal void IndexBindings(Dictionary<string,string> paths)
        {
            foreach (var (field,path) in paths)
                if (!bindings.TryAdd("$record."+path,field)) bindings["$record."+path] = null;
        }

        private string FindPath(string scope,string path,bool exact,bool dataset)
        {
            if (dataset) return "$record."+path;
            while (true)
            {
                if (--work < 0) throw Invalid();
                string candidate = scope+path;
                if (exact || scope.Length == 0 || Matches(candidate).Any()) return candidate;
                scope = scope[..(scope.LastIndexOf('.',scope.Length-2)+1)];
            }
        }

        private IEnumerable<string> Matches(string path)
        {
            bool dataset = path.StartsWith("$record.",StringComparison.Ordinal);
            if (!path.Contains("[*]",StringComparison.Ordinal))
            {
                if (dataset ? bindings.GetValueOrDefault(path) != null : controls.ContainsKey(path)) yield return path;
                yield break;
            }
            IEnumerable<string> names = dataset ? bindings.Keys : controls.Keys;
            foreach (string name in names)
            {
                if (--work < 0) throw Invalid();
                if (Match(path,name)) yield return name;
            }
        }

        private static bool Match(string pattern,string name)
        {
            int i = 0, j = 0;
            while (i < pattern.Length && j < name.Length)
            {
                if (pattern[i] == '*')
                {
                    int start = j;
                    while (j < name.Length && char.IsAsciiDigit(name[j])) j++;
                    if (j == start) return false;
                }
                else if (pattern[i] != name[j++]) return false;
                i++;
            }
            return i == pattern.Length && j == name.Length;
        }
    }
}
