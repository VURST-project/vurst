using System;
using System.Runtime.InteropServices;

namespace Vurst
{
    internal static class VrmFilePicker
    {
        public static string Pick(string previousPath=null)
        {
            string directory=null;
            if(!string.IsNullOrEmpty(previousPath)){
                try{
                    var candidate=System.IO.Path.GetDirectoryName(previousPath);
                    if(System.IO.Directory.Exists(candidate))directory=candidate;
                }catch(ArgumentException){}
            }
#if UNITY_EDITOR
            return UnityEditor.EditorUtility.OpenFilePanel("Open VRM", directory??"", "vrm");
#elif UNITY_STANDALONE_WIN
            // Use explicit heap buffers: Mono's struct StringBuilder/string marshalling can overflow
            // the stack with a large Win32 file-name buffer.
            const int capacity=32768;
            IntPtr file=IntPtr.Zero,filter=IntPtr.Zero,title=IntPtr.Zero,initial=IntPtr.Zero;
            try
            {
                file=Marshal.AllocHGlobal(capacity*sizeof(char));
                Marshal.WriteInt16(file,0);
                filter=Marshal.StringToHGlobalUni("VRM avatars\0*.vrm\0\0");
                title=Marshal.StringToHGlobalUni("Open VRM");
                if(directory!=null)initial=Marshal.StringToHGlobalUni(directory);
                var data=new OpenFileName
                {
                    structSize=(uint)Marshal.SizeOf<OpenFileName>(),
                    owner=System.Diagnostics.Process.GetCurrentProcess().MainWindowHandle,
                    filter=filter,filterIndex=1,file=file,maxFile=capacity,title=title,initialDir=initial,
                    flags=0x00080000|0x00001000|0x00000800|0x00000008
                };
                if(GetOpenFileNameW(ref data))return Marshal.PtrToStringUni(file);
                uint error=CommDlgExtendedError();
                if(error!=0)throw new InvalidOperationException($"Windows file dialog error 0x{error:X}.");
                return null;
            }
            finally
            {
                if(file!=IntPtr.Zero)Marshal.FreeHGlobal(file);
                if(filter!=IntPtr.Zero)Marshal.FreeHGlobal(filter);
                if(title!=IntPtr.Zero)Marshal.FreeHGlobal(title);
                if(initial!=IntPtr.Zero)Marshal.FreeHGlobal(initial);
            }
#else
            return null;
#endif
        }
        internal static bool ValidateLayout()
        {
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return Marshal.SizeOf<OpenFileName>()==(IntPtr.Size==8?152:88);
#else
            return true;
#endif
        }
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [StructLayout(LayoutKind.Sequential)]
        struct OpenFileName
        {
            public uint structSize;
            public IntPtr owner,instance,filter,customFilter;
            public uint maxCustomFilter,filterIndex;
            public IntPtr file;
            public uint maxFile;
            public IntPtr fileTitle;
            public uint maxFileTitle;
            public IntPtr initialDir,title;
            public uint flags;
            public ushort fileOffset,fileExtension;
            public IntPtr defaultExtension,customData,hook,templateName,reserved;
            public uint reservedFlags,flagsEx;
        }
        [DllImport("comdlg32.dll",ExactSpelling=true,SetLastError=true)]
        [return:MarshalAs(UnmanagedType.Bool)]
        static extern bool GetOpenFileNameW(ref OpenFileName data);
        [DllImport("comdlg32.dll",ExactSpelling=true)]
        static extern uint CommDlgExtendedError();
#endif
    }
}
