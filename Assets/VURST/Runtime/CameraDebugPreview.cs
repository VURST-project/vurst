using System;
using UnityEngine;
using Vurst.PluginSdk;

namespace Vurst
{
    /// <summary>Transient UI-only image. Never rendered to the avatar target or saved.</summary>
    public sealed class CameraDebugPreview : IDisposable
    {
        Texture2D _texture;
        byte[] _pixels;
        long _sequence=-1;
        public Texture2D Texture=>_texture;
        public static void Dimensions(CameraFrame frame,out int width,out int height)
        {
            bool swap=frame.RotationDegrees==90||frame.RotationDegrees==270;
            width=swap?frame.Height:frame.Width;height=swap?frame.Width:frame.Height;
        }
        /// <summary>Same upright orientation as the MediaPipe adapter, but rows are bottom-up for Texture2D.</summary>
        public static void CopyUpright(CameraFrame frame,byte[] rgba)
        {
            Dimensions(frame,out int ow,out int oh);
            if(rgba==null||rgba.Length!=checked(ow*oh*4))throw new ArgumentException("Invalid preview buffer.");
            var source=frame.Rgba;
            int w=frame.Width,h=frame.Height;
            for(int y=0;y<h;y++)
            for(int x=0;x<w;x++)
            {
                int sy=frame.VerticallyMirrored?y:h-1-y,dx=x,dy=y;
                switch(frame.RotationDegrees)
                {
                    case 90:dx=h-1-y;dy=x;break;
                    case 180:dx=w-1-x;dy=h-1-y;break;
                    case 270:dx=y;dy=w-1-x;break;
                }
                int a=(sy*w+x)*4,b=((oh-1-dy)*ow+dx)*4;
                rgba[b]=source[a];rgba[b+1]=source[a+1];rgba[b+2]=source[a+2];rgba[b+3]=255;
            }
        }
        public void UpdateFrame(CameraFrame frame)
        {
            if(frame==null||frame.Sequence==_sequence)return;
            Dimensions(frame,out int width,out int height);
            if(!_texture||_texture.width!=width||_texture.height!=height)
            {
                Clear();
                _texture=new Texture2D(width,height,TextureFormat.RGBA32,false){name="Local camera diagnostic preview"};
                _pixels=new byte[checked(width*height*4)];
            }
            CopyUpright(frame,_pixels);
            _texture.LoadRawTextureData(_pixels);_texture.Apply(false,false);
            _sequence=frame.Sequence;
        }
        public void Clear()
        {
            if(_texture)UnityEngine.Object.Destroy(_texture);
            _texture=null;_pixels=null;_sequence=-1;
        }
        public void Dispose()=>Clear();
    }
}
