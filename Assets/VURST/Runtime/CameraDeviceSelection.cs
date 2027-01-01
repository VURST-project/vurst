using System;
using System.Collections.Generic;
using Vurst.PluginSdk;
namespace Vurst
{
    internal static class CameraDeviceSelection
    {
        public static bool SameList(IReadOnlyList<CameraDevice> previous,IReadOnlyList<CameraDevice> next)
        {
            if(previous==null||next==null||previous.Count!=next.Count)return false;
            for(int i=0;i<next.Count;i++)
                if(previous[i].Id!=next[i].Id||previous[i].DisplayName!=next[i].DisplayName)return false;
            return true;
        }
        public static int PreferredIndex(IReadOnlyList<CameraDevice> next,string selectedId)
        {
            if(next==null||next.Count==0)return -1;
            for(int i=0;i<next.Count;i++)if(string.Equals(next[i].Id,selectedId,StringComparison.Ordinal))return i;
            return 0;
        }
    }
}
