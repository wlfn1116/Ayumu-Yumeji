using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.OpenGL;
using Hexa.NET.SDL3;

using Ayumu_Yumeji.Lcf;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class AppWindow
{
    public void Grab(ScreenGrab.Ask ask) => GrabDrawing(Gl, _renderer, ask);

    private (int Width, int Height) PixelSize()
    {
        int width = 0, height = 0;
        SDL.GetWindowSizeInPixels(Handle, &width, &height);
        return (width, height);
    }

    private static void GrabDrawing(GL gl, DrawDataRenderer? renderer, ScreenGrab.Ask ask)
    {
        Vector2 whole = ask.Size * ask.Scale;
        int width = (int)whole.X, height = (int)whole.Y, target = 0;
        gl.GetIntegerv(GLGetPName.DrawFramebufferBinding, &target);
        uint framebuffer = gl.GenFramebuffer(), texture = Card.NewTexture(gl, width, height);
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, framebuffer);
        gl.FramebufferTexture2D(GLFramebufferTarget.Framebuffer, GLFramebufferAttachment.ColorAttachment0, GLTextureTarget.Texture2D, texture, 0);
        uint[] pixels = [];
        if (gl.CheckFramebufferStatus(GLFramebufferTarget.Framebuffer) == GLEnum.FramebufferComplete)
        {
            gl.ClearColor(0f, 0f, 0f, 0f);
            gl.Clear(GLClearBufferMask.ColorBufferBit);
            var data = ImGui.ImDrawData();
            (data.DisplayPos, data.DisplaySize, data.FramebufferScale, data.Valid) = (ask.Min, ask.Size, ask.Scale, true);
            data.Handle->Textures = ImGui.GetDrawData().Handle->Textures;
            data.AddDrawList(ask.Drawing);
            Render(renderer, data);
            pixels = Read(gl, width, height, opaque: !ask.Own);
            data.Destroy();
        }
        if (ask.Own) ask.Drawing.Destroy();
        gl.BindFramebuffer(GLFramebufferTarget.Framebuffer, (uint)target);
        gl.DeleteFramebuffer(framebuffer);
        gl.DeleteTexture(texture);
        if (pixels.Length == 0) ask.Done(pixels, 0, 0);
        else ask.Done(Array.ConvertAll(pixels, Picture.Unmultiplied), width, height);
    }

    private static uint[] Read(GL gl, int across, int down, bool opaque)
    {
        var pixels = new uint[across * down];
        fixed (uint* rows = pixels)
            gl.ReadPixels(0, 0, across, down, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, rows);
        // OpenGL returns rows bottom to top, and the window's alpha isn't the picture's.
        var flipped = new uint[pixels.Length];
        uint alpha = opaque ? 0xFF000000 : 0;
        for (int y = 0; y < down; y++)
            for (int x = 0; x < across; x++)
                flipped[y * across + x] = pixels[(down - 1 - y) * across + x] | alpha;
        return flipped;
    }

    public void SaveShot(string path)
    {
        var (width, height) = PixelSize();
        if (width <= 0 || height <= 0) return;
        try
        {
            PngWriter.Save(path, Read(Gl, width, height, opaque: true), width, height);
            log.Log($"Saved the window's picture to {path}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.LogError($"Could not save {path}: {ex.Message}");
        }
    }
}
