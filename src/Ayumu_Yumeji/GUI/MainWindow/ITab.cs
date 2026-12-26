namespace Ayumu_Yumeji.GUI;

internal interface ITab
{
    string Title { get; }
    void Draw();
    void Frame() { }
    bool Available => true;
    int Unsaved => 0;
    IEnumerable<string> UnsavedFiles => [];
    IEnumerable<string> WhyUnsaved => [];
    void SaveAll() { }
    void Discard() { }
    void ForgetGame() { }
    void Dispose() { }
}
