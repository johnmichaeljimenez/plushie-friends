using YesodScript.Engine.Core;
using YesodScript.Runtime;

public abstract class PFCommand : GameCommand
{
    protected PFVM PFVM => (PFVM)GameVM;
}

public class SpawnBlob : PFCommand
{
    [CommandParameter] private float x;
    [CommandParameter] private float y;
    [CommandParameter] private float radius = 64;
    [CommandParameter] private int type = 0;
    [CommandParameter] private int renderDataID;
    [CommandParameter] private int outlineRenderDataID = 0;

    public override void OnEnter()
    {
        base.OnEnter();
        PFVM.BlobsManager.SpawnBlob(new(x, y), radius, type, renderDataID, outlineRenderDataID);
    }
}

public class UpdateBlobsManager : PFCommand
{
    [CommandParameter] private float rangeMin = -500f;
    [CommandParameter] private float rangeMax = 500f;
    [CommandParameter] private float height = 400f;

    private readonly List<Instruction> _waiting = new();

    public override void OnEnter()
    {
        base.OnEnter();
        _waiting.Clear();

        var merge = PFVM.BlobsManager.Update(rangeMin, rangeMax, height);
        if (merge is not { } pair)
            return;

        var fired = VM.FireTrigger($"BLOB:MERGE {pair.R1} {pair.R2} {pair.Type}", Instruction);
        foreach (var instruction in fired)
        {
            if (!instruction.IsRunning)
                continue;

            VM.RunInline(instruction, 0f);
            if (instruction.IsRunning)
                _waiting.Add(instruction);
        }
    }

    public override bool OnTick(float deltaTime)
    {
        foreach (var instruction in _waiting)
        {
            if (instruction.IsRunning)
                return false;
        }

        _waiting.Clear();
        return true;
    }
}

public class MergeBlobs : PFCommand
{
    [CommandParameter] private int r1;
    [CommandParameter] private int r2;
    [CommandParameter] private float radius = 0f;
    [CommandParameter] private int newType = -1;

    public override void OnEnter()
    {
        base.OnEnter();
        PFVM.BlobsManager.MergeByRenderData(r1, r2, radius, newType);
    }
}

public class ClearBlobs : PFCommand
{
    public override void OnEnter()
    {
        base.OnEnter();
        PFVM.BlobsManager.Reset();
    }
}

public class BlobOverflow : PFCommand
{
    [CommandParameter] private float y = -5f;
    [CommandParameter] private string outVar = "";

    public override void OnEnter()
    {
        base.OnEnter();
        var variable = VM.GetVar(outVar, Instruction)
            ?? throw new InvalidOperationException($"Var '{outVar}' not found.");

        variable.Value = PFVM.BlobsManager.HasBlobAbove(y);
    }
}

public class ShakeBox : PFCommand
{
    [CommandParameter] private string outVar = "";

    public override void OnEnter()
    {
        base.OnEnter();
        var shook = PFVM.BlobsManager.ShakeBox();

        if (!string.IsNullOrEmpty(outVar))
        {
            var variable = VM.GetVar(outVar, Instruction)
                ?? throw new InvalidOperationException($"Var '{outVar}' not found.");
            variable.Value = shook;
        }
    }
}
