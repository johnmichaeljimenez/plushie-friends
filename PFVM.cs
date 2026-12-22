using YesodScript.Runtime;

public class PFVM : GameVM
{
    public PFVM(int randomSeed, ISaveStorage? saveStorage) : base(randomSeed, saveStorage)
    {
        
    }

    public static new PFVM Create(ISaveStorage? saveStorage) => new(Environment.TickCount, saveStorage);
}
