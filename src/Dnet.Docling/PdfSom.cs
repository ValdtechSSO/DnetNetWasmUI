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
            if (!path.Contains("[*]",StringComparison.Ordinal) && !path.Contains("..",StringComparison.Ordinal))
            {
                if (dataset ? bindings.GetValueOrDefault(path) != null : controls.ContainsKey(path)) yield return path;
                yield break;
            }
            IEnumerable<string> names = dataset ? bindings.Keys : controls.Keys;
            string[] pattern = path.Split('.');
            foreach (string name in names)
            {
                if (--work < 0) throw Invalid();
                if (dataset && bindings[name] == null) continue;
                if (Match(pattern,name.Split('.'))) yield return name;
            }
        }

        // A blank component between two dots consumes zero or more complete
        // SOM components. Retry from the latest descendant, never recursively.
        private bool Match(string[] pattern,string[] name)
        {
            int i = 0, j = 0, descendant = -1, restart = 0;
            while (j < name.Length)
            {
                if (--work < 0) throw Invalid();
                if (i < pattern.Length && pattern[i].Length == 0)
                {
                    descendant = ++i;
                    restart = j;
                }
                else if (i < pattern.Length && (pattern[i] == name[j] ||
                    pattern[i].EndsWith("[*]",StringComparison.Ordinal) &&
                    name[j].AsSpan().StartsWith(pattern[i].AsSpan(0,pattern[i].Length-2),StringComparison.Ordinal) &&
                    name[j].EndsWith(']') && int.TryParse(name[j].AsSpan(pattern[i].Length-2,name[j].Length-pattern[i].Length+1),out _)))
                {
                    i++;
                    j++;
                }
                else if (descendant >= 0) { i = descendant; j = ++restart; }
                else return false;
            }
            return i == pattern.Length;
        }
    }
}
