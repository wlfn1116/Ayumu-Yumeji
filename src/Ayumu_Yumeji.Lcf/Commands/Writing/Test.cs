namespace Ayumu_Yumeji.Lcf;

public readonly record struct Test(int Kind, int Id, int A = 0, int B = 0, int C = 0)
{
    private const int OfSwitch = 0, OfVariable = 1, OfItem = 4, OfFacing = 6, OfActionKey = 8;
    private const int Equal = 0, OrMore = 1, OrLess = 2, More = 3, Less = 4, NotEqual = 5;

    public static Test On(int id) => new(OfSwitch, id);

    public static Test Off(int id) => new(OfSwitch, id, 1);

    public static Test Is(int variable, int value) => new(OfVariable, variable, 0, value, Equal);

    public static Test AtLeast(int variable, int value) => new(OfVariable, variable, 0, value, OrMore);

    public static Test AtMost(int variable, int value) => new(OfVariable, variable, 0, value, OrLess);

    public static Test Above(int variable, Operand value) => new(OfVariable, variable, value.Kind, value.X, More);

    public static Test Below(int variable, int value) => new(OfVariable, variable, 0, value, Less);

    public static Test Differs(int variable, int other) => new(OfVariable, variable, 1, other, NotEqual);

    public static Test Has(int item) => new(OfItem, item);

    public static Test Faces(int ev, int direction) => new(OfFacing, ev, direction);

    public static Test Pressed => new(OfActionKey, 0);

    public static Test? Of(EventCommand command) =>
        command.Code == Cmd.Branch ? new Test(command.Arg(0), command.Arg(1), command.Arg(2), command.Arg(3), command.Arg(4)) : null;

    public int OnSwitch => Kind == OfSwitch && A == 0 ? Id : 0;

    public int OffSwitch => Kind == OfSwitch && A == 1 ? Id : 0;

    public (int Variable, int Value)? Exactly => Kind == OfVariable && A == 0 && C == Equal ? (Id, B) : null;

    public (int Variable, int Value)? Least => Kind == OfVariable && A == 0 && C == OrMore ? (Id, B) : null;

    public (int Variable, int Value)? Most => Kind == OfVariable && A == 0 && C == OrLess ? (Id, B) : null;

    public int Variable => Kind == OfVariable ? Id : 0;

    internal int Under => Kind == OfVariable && A == 0 && C == Less ? B : 0;

    public int DiffersFrom => Kind == OfVariable && A == 1 && C == NotEqual ? B : 0;

    public int Item => Kind == OfItem && A == 0 ? Id : 0;

    public int Turned => Kind == OfFacing ? Id : 0;

    public int[] Args(bool otherwise) => [Kind, Id, A, B, C, otherwise ? 1 : 0];
}
