using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Vurst
{
    internal static class VrmFilePicker
    {
        public static string Pick()
        {
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanel("Open VRM", "", "vrm");
#elif UNITY_STANDALONE_WIN
            var data = new OpenFileName
            {
                structSize = Marshal.SizeOf<OpenFileName>(),
                owner = System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle,
                filter = "VRM avatars\\0*.vrm\\0\\0",
                file = new StringBuilder(32768),
                maxFile = 32768,
                title = "Open VRM",
                flags = 0x00080000 | 0x00001000 | 0x00000800 | 0x00000008
            };
            return GetOpenFileName(ref data) ? data.file.ToString() : null;
#else
            return null;
#endif
        }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct OpenFileName
        {
            public int structSize;
            public IntPtr owner, instance;
            public string filter, customFilter;
            public int maxCustomFilter, filterIndex;
            public StringBuilder file;
            public int maxFile;
            public string fileTitle;
            public int maxFileTitle;
            public string initialDir, title;
            public int flags;
            public short fileOffset, fileExtension;
            public string defaultExtension;
            public IntPtr customData, hook;
            public string templateName;
            public IntPtr reserved;
            public int reservedFlags, flagsEx;
        }
        [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetOpenFileName(ref OpenFileName data);
#endif
    }
}
