using System;
using System.Collections.Generic;
using System.IO;

namespace Vurst
{
    internal static class AvatarHistory
    {
        // Store references, not imported model bytes. A generous bound keeps settings and UI finite.
        internal const int Limit=128;
        static readonly StringComparer Comparer=Path.DirectorySeparatorChar=='\\'?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
        static string Key(string path)
        {
            if(string.IsNullOrWhiteSpace(path))return "";
            try{return Path.GetFullPath(path);}catch(ArgumentException){return path;}catch(NotSupportedException){return path;}
        }
        internal static bool Same(string a,string b)=>Comparer.Equals(Key(a),Key(b));
        internal static string FileName(string path)
        {
            try{return Path.GetFileName(path)??"";}catch(ArgumentException){return "";}
        }
        internal static string[] Normalize(string current,IEnumerable<string> history)
        {
            var seen=new HashSet<string>(Comparer);var result=new List<string>();
            void Add(string path)
            {
                if(result.Count>=Limit||string.IsNullOrWhiteSpace(path)||!FileName(path).EndsWith(".vrm",StringComparison.OrdinalIgnoreCase))return;
                if(seen.Add(Key(path)))result.Add(path);
            }
            Add(current);
            if(history!=null)foreach(var path in history)Add(path);
            return result.ToArray();
        }
    }
}
