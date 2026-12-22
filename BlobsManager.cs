using System.Numerics;

public class BlobsManager
{
    public readonly List<Blob> Blobs = new();
    private readonly List<Blob> _toRemove = new();

    public void Reset()
    {
        Blobs.Clear();
        _toRemove.Clear();
    }

    public void Update()
    {
        if (_toRemove.Count == 0)
            return;

        foreach (var blob in _toRemove)
        {
            Blobs.Remove(blob);
        }

        _toRemove.Clear();
    }

    public Blob SpawnBlob(Vector2 position, float radius)
    {
        var blob = new Blob(position, radius);
        Blobs.Add(blob);
        return blob;
    }

    public void RemoveBlob(Blob blob)
    {
        _toRemove.Add(blob);
    }
}

public class Blob
{
    public Vector2 Position;
    public float Radius;
    public float Angle;

    public Blob(Vector2 position, float radius)
    {
        Position = position;
        Radius = radius;
    }
}