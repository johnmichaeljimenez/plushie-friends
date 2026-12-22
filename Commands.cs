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

    public override void OnEnter()
    {
        base.OnEnter();
        PFVM.BlobsManager.SpawnBlob(new(x, y), radius, type, renderDataID);
    }
}

public class UpdateBlobsManager : PFCommand
{
    [CommandParameter] private float rangeMin = -500f;
    [CommandParameter] private float rangeMax = 500f;
    [CommandParameter] private float height = 400f;

    public override void OnEnter()
    {
        base.OnEnter();

        var merge = PFVM.BlobsManager.Update(rangeMin, rangeMax, height);
        if (merge is not { } pair)
            return;

        var fired = VM.FireTrigger($"BLOB:MERGE {pair.R1} {pair.R2}", Instruction);
        foreach (var instruction in fired)
        {
            if (!instruction.IsRunning)
                continue;

            VM.RunInline(instruction, 0f);
        }
    }
}

public class MergeBlobs : PFCommand
{
    [CommandParameter] private int r1;
    [CommandParameter] private int r2;

    public override void OnEnter()
    {
        base.OnEnter();
        PFVM.BlobsManager.MergeByRenderData(r1, r2);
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
