using YesodScript.Runtime;

public abstract class PFCommand : GameCommand
{
    protected PFVM PFVM => (PFVM)GameVM;
}

public class SpawnBlob : PFCommand
{

}

public class DespawnBlob : PFCommand
{

}