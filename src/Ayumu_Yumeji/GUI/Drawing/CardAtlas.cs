using Hexa.NET.OpenGL;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe class CardAtlas : IDisposable
{
    public const int Width = 4096;
    public uint Name { get; private set; }
    private int _rows, _slots;

    public bool Sync(uint[] pixels, int slots)
    {
        var gl = CardTiles.Gl;
        int rows = pixels.Length / Width;
        if (rows > CardTiles.MostSide) return false;
        if (Name == 0 || rows != _rows)
        {
            if (Name != 0) gl.DeleteTexture(Name);
            Name = Card.NewTexture(gl, Width, rows);
            (_rows, _slots) = (rows, 0);
        }
        if (slots == _slots) return true;
        int first = _slots / 8, last = (slots + 7) / 8;
        gl.BindTexture(GLTextureTarget.Texture2D, Name);
        fixed (uint* data = &pixels[first * Width])
            gl.TexSubImage2D(GLTextureTarget.Texture2D, 0, 0, first, Width, last - first, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, data);
        _slots = slots;
        return true;
    }

    public void Dispose()
    {
        if (Name != 0) CardTiles.Delete(Name);
        Name = 0;
    }
}
