using Hexa.NET.OpenGL;

using Ayumu_Yumeji.Core;

namespace Ayumu_Yumeji.GUI;

internal static unsafe class Card
{
    public static uint Link(GL gl, string vertexSource, string fragmentSource, Logger log)
    {
        uint vertex = Compile(gl, GLShaderType.VertexShader, vertexSource, log);
        uint fragment = Compile(gl, GLShaderType.FragmentShader, fragmentSource, log);
        if (vertex == 0 || fragment == 0)
        {
            if (vertex != 0) gl.DeleteShader(vertex);
            if (fragment != 0) gl.DeleteShader(fragment);
            return 0;
        }
        uint program = gl.CreateProgram();
        gl.AttachShader(program, vertex);
        gl.AttachShader(program, fragment);
        gl.LinkProgram(program);
        gl.DetachShader(program, vertex);
        gl.DetachShader(program, fragment);
        gl.DeleteShader(vertex);
        gl.DeleteShader(fragment);
        int linked = 0;
        gl.GetProgramiv(program, GLProgramPropertyARB.LinkStatus, &linked);
        if (linked != 0) return program;
        log.LogDebug(DebugArea.Graphics, "A window shader did not link: " + gl.GetProgramInfoLog(program));
        gl.DeleteProgram(program);
        return 0;
    }

    private static uint Compile(GL gl, GLShaderType type, string source, Logger log)
    {
        uint shader = gl.CreateShader(type);
        gl.ShaderSource(shader, source);
        gl.CompileShader(shader);
        int compiled = 0;
        gl.GetShaderiv(shader, GLShaderParameterName.CompileStatus, &compiled);
        if (compiled != 0) return shader;
        log.LogDebug(DebugArea.Graphics, $"A window {type} did not compile: " + gl.GetShaderInfoLog(shader));
        gl.DeleteShader(shader);
        return 0;
    }

    public static uint NewTexture(GL gl, int width, int height, void* pixels = null)
    {
        uint name = gl.GenTexture();
        gl.BindTexture(GLTextureTarget.Texture2D, name);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MinFilter, (int)GLTextureMinFilter.Linear);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.MagFilter, (int)GLTextureMagFilter.Linear);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapS, (int)GLTextureWrapMode.ClampToEdge);
        gl.TexParameteri(GLTextureTarget.Texture2D, GLTextureParameterName.WrapT, (int)GLTextureWrapMode.ClampToEdge);
        gl.TexImage2D(GLTextureTarget.Texture2D, 0, GLInternalFormat.Rgba8, width, height, 0, GLPixelFormat.Rgba, GLPixelType.UnsignedByte, pixels);
        return name;
    }
}
