namespace Ayumu_Yumeji.GUI;

internal readonly record struct WorkProgress(int Done, int Total, string Label)
{
    public float Part => Total == 0 ? 1f : (float)Done / Total;
}
