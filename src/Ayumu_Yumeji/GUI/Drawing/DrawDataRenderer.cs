using System.Numerics;
using Hexa.NET.ImGui;
using Hexa.NET.OpenGL;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class DrawDataRenderer : IDisposable
{
    private const int Sets = 3;

    private readonly GL _gl;
    private readonly uint _program, _nearest;
    private readonly int _textureUniform, _projectionUniform;
    private readonly uint[] _arrays = new uint[Sets], _vertexBuffers = new uint[Sets], _indexBuffers = new uint[Sets];
    private readonly long[] _vertexRoom = new long[Sets], _indexRoom = new long[Sets];
    private int _set;
    private bool _disposed;

    private byte[] _rows = [];

    private DrawDataRenderer(GL gl, uint program)
    {
        _gl = gl;
        _program = program;
        _textureUniform = gl.GetUniformLocation(program, "Texture");
        _projectionUniform = gl.GetUniformLocation(program, "ProjMtx");
        uint position = (uint)gl.GetAttribLocation(program, "Position");
        uint uv = (uint)gl.GetAttribLocation(program, "UV");
        uint color = (uint)gl.GetAttribLocation(program, "Color");
        for (int i = 0; i < Sets; i++)
        {
            _arrays[i] = gl.GenVertexArray();
            _vertexBuffers[i] = gl.GenBuffer();
            _indexBuffers[i] = gl.GenBuffer();
            gl.BindVertexArray(_arrays[i]);
            gl.BindBuffer(GLBufferTargetARB.ArrayBuffer, _vertexBuffers[i]);
            gl.BindBuffer(GLBufferTargetARB.ElementArrayBuffer, _indexBuffers[i]);
            gl.EnableVertexAttribArray(position);
            gl.EnableVertexAttribArray(uv);
            gl.EnableVertexAttribArray(color);
            gl.VertexAttribPointer(position, 2, GLVertexAttribPointerType.Float, false, sizeof(ImDrawVert), (void*)0);
            gl.VertexAttribPointer(uv, 2, GLVertexAttribPointerType.Float, false, sizeof(ImDrawVert), (void*)8);
            gl.VertexAttribPointer(color, 4, GLVertexAttribPointerType.UnsignedByte, true, sizeof(ImDrawVert), (void*)16);
        }
        gl.BindVertexArray(0);
        _nearest = gl.GenSampler();
        gl.SamplerParameteri(_nearest, GLSamplerParameterI.TextureMinFilter, (int)GLTextureMinFilter.Linear);
        gl.SamplerParameteri(_nearest, GLSamplerParameterI.TextureMagFilter, (int)GLTextureMagFilter.Nearest);
        gl.SamplerParameteri(_nearest, GLSamplerParameterI.TextureWrapS, (int)GLTextureWrapMode.ClampToEdge);
        gl.SamplerParameteri(_nearest, GLSamplerParameterI.TextureWrapT, (int)GLTextureWrapMode.ClampToEdge);
    }

    public static DrawDataRenderer? TryCreate(GL gl, Logger log)
    {
        int major = 0, minor = 0;
        gl.GetIntegerv(GLGetPName.MajorVersion, &major);
        gl.GetIntegerv(GLGetPName.MinorVersion, &minor);
        if (major * 10 + minor < 33)
        {
            log.LogDebug(DebugArea.Graphics, $"OpenGL {major}.{minor} is older than 3.3, so ImGui's own renderer draws the window.");
            return null;
        }
        uint program = Card.Link(gl, VertexShader, FragmentShader, log);
        if (program == 0) return null;
        var renderer = new DrawDataRenderer(gl, program);
        var io = ImGui.GetIO();
        io.BackendFlags |= ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures;
        int largest = 0;
        gl.GetIntegerv(GLGetPName.MaxTextureSize, &largest);
        var platform = ImGui.GetPlatformIO();
        platform.RendererTextureMaxWidth = platform.RendererTextureMaxHeight = largest;
        return renderer;
    }

    public void Render(ImDrawDataPtr data)
    {
        int width = (int)(data.DisplaySize.X * data.FramebufferScale.X);
        int height = (int)(data.DisplaySize.Y * data.FramebufferScale.Y);
        if (width <= 0 || height <= 0) return;

        var textures = data.Textures;
        for (int i = 0; i < textures.Size; i++)
            if (textures.Data[i].Status != ImTextureStatus.Ok) UpdateTexture(textures.Data[i]);

        int set = _set;
        _set = (_set + 1) % Sets;
        _gl.BindVertexArray(_arrays[set]);
        Upload(data, set);
        SetUp(data, width, height);

        var clipOffset = data.DisplayPos;
        var clipScale = data.FramebufferScale;
        long vertexBase = 0, indexBase = 0;
        for (int l = 0; l < data.CmdLists.Size; l++)
        {
            var list = data.CmdLists.Data[l];
            for (int c = 0; c < list.CmdBuffer.Size; c++)
            {
                var cmd = &list.CmdBuffer.Data[c];
                if (cmd->UserCallback != null)
                {
                    _gl.BindSampler(0, (nint)cmd->UserCallback == Sampling.PixelPointer ? _nearest : 0);
                    continue;
                }
                var clipMin = new Vector2((cmd->ClipRect.X - clipOffset.X) * clipScale.X, (cmd->ClipRect.Y - clipOffset.Y) * clipScale.Y);
                var clipMax = new Vector2((cmd->ClipRect.Z - clipOffset.X) * clipScale.X, (cmd->ClipRect.W - clipOffset.Y) * clipScale.Y);
                if (clipMax.X <= clipMin.X || clipMax.Y <= clipMin.Y) continue;
                // OpenGL counts rows from the bottom.
                _gl.Scissor((int)clipMin.X, (int)(height - clipMax.Y), (int)(clipMax.X - clipMin.X), (int)(clipMax.Y - clipMin.Y));
                _gl.BindTexture(GLTextureTarget.Texture2D, (uint)(ulong)ImGui.GetTexID(cmd).Handle);
                _gl.DrawElementsBaseVertex(GLPrimitiveType.Triangles, (int)cmd->ElemCount, GLDrawElementsType.UnsignedShort,
                                           (void*)((indexBase + cmd->IdxOffset) * sizeof(ushort)), (int)(vertexBase + cmd->VtxOffset));
            }
            vertexBase += list.VtxBuffer.Size;
            indexBase += list.IdxBuffer.Size;
        }
        _gl.BindVertexArray(0);
        _gl.BindSampler(0, 0);
        _gl.Disable(GLEnableCap.ScissorTest);
        _gl.Disable(GLEnableCap.Blend);
    }

    private void Upload(ImDrawDataPtr data, int set)
    {
        long vertexBytes = (long)data.TotalVtxCount * sizeof(ImDrawVert), indexBytes = (long)data.TotalIdxCount * sizeof(ushort);
        MakeRoom(GLBufferTargetARB.ArrayBuffer, _vertexBuffers[set], ref _vertexRoom[set], vertexBytes);
        MakeRoom(GLBufferTargetARB.ElementArrayBuffer, _indexBuffers[set], ref _indexRoom[set], indexBytes);
        long vertexAt = 0, indexAt = 0;
        for (int l = 0; l < data.CmdLists.Size; l++)
        {
            var list = data.CmdLists.Data[l];
            long vertices = (long)list.VtxBuffer.Size * sizeof(ImDrawVert), indices = (long)list.IdxBuffer.Size * sizeof(ushort);
            if (vertices > 0)
                _gl.BufferSubData(GLBufferTargetARB.ArrayBuffer, (nint)vertexAt, (nint)vertices, list.VtxBuffer.Data);
            if (indices > 0)
                _gl.BufferSubData(GLBufferTargetARB.ElementArrayBuffer, (nint)indexAt, (nint)indices, list.IdxBuffer.Data);
            vertexAt += vertices;
            indexAt += indices;
        }
    }

    private void MakeRoom(GLBufferTargetARB target, uint buffer, ref long room, long bytes)
    {
        _gl.BindBuffer(target, buffer);
        if (bytes <= room) return;
        room = Math.Max(64 * 1024, bytes + bytes / 2);
        _gl.BufferData(target, (nint)room, (void*)null, GLBufferUsageARB.StreamDraw);
    }

    private void SetUp(ImDrawDataPtr data, int width, int height)
    {
        _gl.Enable(GLEnableCap.Blend);
        _gl.BlendEquation(GLBlendEquationModeEXT.FuncAdd);
        _gl.BlendFuncSeparate(GLBlendingFactor.SrcAlpha, GLBlendingFactor.OneMinusSrcAlpha, GLBlendingFactor.One,
                              GLBlendingFactor.OneMinusSrcAlpha);
        _gl.Disable(GLEnableCap.CullFace);
        _gl.Disable(GLEnableCap.DepthTest);
        _gl.Disable(GLEnableCap.StencilTest);
        _gl.Enable(GLEnableCap.ScissorTest);
        _gl.Disable(GLEnableCap.PrimitiveRestart);
        _gl.PolygonMode(GLTriangleFace.FrontAndBack, GLPolygonMode.Fill);
        _gl.Viewport(0, 0, width, height);
        float l = data.DisplayPos.X, r = data.DisplayPos.X + data.DisplaySize.X;
        float t = data.DisplayPos.Y, b = data.DisplayPos.Y + data.DisplaySize.Y;
        float* projection = stackalloc float[16]
        {
            2f / (r - l), 0f, 0f, 0f,
            0f, 2f / (t - b), 0f, 0f,
            0f, 0f, -1f, 0f,
            (r + l) / (l - r), (t + b) / (b - t), 0f, 1f,
        };
        _gl.UseProgram(_program);
        _gl.Uniform1i(_textureUniform, 0);
        _gl.UniformMatrix4fv(_projectionUniform, 1, false, projection);
        _gl.BindSampler(0, 0);
        _gl.ActiveTexture(GLTextureUnit.Texture0);
    }

    private void UpdateTexture(ImTextureDataPtr texture)
    {
        if (texture.Status is ImTextureStatus.WantCreate or ImTextureStatus.WantUpdates)
        {
            _gl.PixelStorei(GLPixelStoreParameter.UnpackRowLength, 0);
            _gl.PixelStorei(GLPixelStoreParameter.UnpackAlignment, 1);
        }
        if (texture.Status == ImTextureStatus.WantCreate)
        {
            texture.SetTexID(new ImTextureID(Card.NewTexture(_gl, texture.Width, texture.Height, texture.GetPixels())));
            texture.SetStatus(ImTextureStatus.Ok);
        }
        else if (texture.Status == ImTextureStatus.WantUpdates)
        {
            _gl.BindTexture(GLTextureTarget.Texture2D, (uint)(ulong)texture.TexID.Handle);
            for (int i = 0; i < texture.Updates.Size; i++)
            {
                var rect = texture.Updates.Data[i];
                int pitch = rect.W * texture.BytesPerPixel;
                if (_rows.Length < rect.H * pitch) _rows = new byte[rect.H * pitch];
                fixed (byte* into = _rows)
                {
                    for (int y = 0; y < rect.H; y++)
                        Buffer.MemoryCopy(texture.GetPixelsAt(rect.X, rect.Y + y), into + y * pitch, pitch, pitch);
                    _gl.TexSubImage2D(GLTextureTarget.Texture2D, 0, rect.X, rect.Y, rect.W, rect.H, GLPixelFormat.Rgba,
                                      GLPixelType.UnsignedByte, into);
                }
            }
            texture.SetStatus(ImTextureStatus.Ok);
        }
        else if (texture.Status == ImTextureStatus.WantDestroy && texture.UnusedFrames > 0)
        {
            Destroy(texture);
        }
    }

    private void Destroy(ImTextureDataPtr texture)
    {
        _gl.DeleteTexture((uint)(ulong)texture.TexID.Handle);
        texture.SetTexID(new ImTextureID(0));
        texture.SetStatus(ImTextureStatus.Destroyed);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var textures = ImGui.GetPlatformIO().Textures;
        for (int i = 0; i < textures.Size; i++)
            if (textures.Data[i].RefCount == 1 && textures.Data[i].TexID.Handle != 0) Destroy(textures.Data[i]);
        for (int i = 0; i < Sets; i++)
        {
            _gl.DeleteVertexArray(_arrays[i]);
            _gl.DeleteBuffer(_vertexBuffers[i]);
            _gl.DeleteBuffer(_indexBuffers[i]);
        }
        _gl.DeleteSampler(_nearest);
        _gl.DeleteProgram(_program);
        var io = ImGui.GetIO();
        io.BackendFlags &= ~(ImGuiBackendFlags.RendererHasVtxOffset | ImGuiBackendFlags.RendererHasTextures);
    }
}
