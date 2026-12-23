namespace Ayumu_Yumeji.GUI;

internal sealed unsafe partial class DrawDataRenderer
{
    private const string VertexShader = $$"""
        {{Platform.ShaderVersion}}
        uniform mat4 ProjMtx;
        in vec2 Position;
        in vec2 UV;
        in vec4 Color;
        out vec2 Frag_UV;
        out vec4 Frag_Color;
        void main()
        {
            Frag_UV = UV;
            Frag_Color = Color;
            gl_Position = ProjMtx * vec4(Position.xy,0,1);
        }
        """;

    private const string FragmentShader = $$"""
        {{Platform.ShaderVersion}}
        uniform sampler2D Texture;
        in vec2 Frag_UV;
        in vec4 Frag_Color;
        out vec4 Out_Color;
        void main()
        {
            Out_Color = Frag_Color * texture(Texture, Frag_UV.st);
        }
        """;
}
