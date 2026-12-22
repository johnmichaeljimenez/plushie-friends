using YesodScript.Runtime;

public class PFVM : GameVM
{
    public BlobsManager BlobsManager { get; private set; }

    public PFVM(int randomSeed, ISaveStorage? saveStorage) : base(randomSeed, saveStorage)
    {
        BlobsManager = new();
    }

    public static new PFVM Create(ISaveStorage? saveStorage) => new(Environment.TickCount, saveStorage);
}
