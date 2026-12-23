using System.Numerics;
using YesodScript.Runtime;
using AetherVector2 = nkast.Aether.Physics2D.Common.Vector2;
using AetherWorld = nkast.Aether.Physics2D.Dynamics.World;
using AetherBody = nkast.Aether.Physics2D.Dynamics.Body;
using AetherFixture = nkast.Aether.Physics2D.Dynamics.Fixture;
using AetherBodyType = nkast.Aether.Physics2D.Dynamics.BodyType;

public class BlobsManager
{
    private const float PixelsPerMeter = 64f;
    private const float DeltaTime = 1f / 60f;
    private const float Gravity = 9.81f;
    private const float BlobDensity = 1f;
    private const float BlobFriction = 0.6f;
    private const float BlobRestitution = 0.1f;
    private const float WallFriction = 0.8f;
    private const float WallRestitution = 0f;
    private const float BlobLinearDamping = 0.1f;
    private const float BlobAngularDamping = 2f;

    public readonly List<Blob> Blobs = new();
    private readonly List<Blob> _toRemove = new();
    private readonly Dictionary<AetherBody, Blob> _bodyToBlob = new();

    private readonly AetherWorld _world;
    private AetherBody? _boundsBody;
    private float _rangeMin;
    private float _rangeMax;
    private float _height;
    private bool _hasBounds;

    public BlobsManager()
    {
        _world = new AetherWorld(new AetherVector2(0f, Gravity));
    }

    public void Reset()
    {
        foreach (var blob in Blobs)
        {
            if (blob.PhysicsBody != null)
            {
                _world.Remove(blob.PhysicsBody);
                blob.PhysicsBody = null;
                blob.PhysicsFixture = null;
            }
        }

        Blobs.Clear();
        _toRemove.Clear();
        _bodyToBlob.Clear();
    }

    public (int R1, int R2, int Type)? Update(float rangeMin, float rangeMax, float height)
    {
        ApplyPendingRemovals();
        EnsureBounds(rangeMin, rangeMax, height);
        if (Blobs.Count == 0)
            return null;

        _world.Step(DeltaTime);

        foreach (var blob in Blobs)
            SyncBlob(blob);

        return FindMergePair();
    }

    private void ApplyPendingRemovals()
    {
        if (_toRemove.Count == 0)
            return;

        foreach (var blob in _toRemove)
        {
            if (blob.PhysicsBody != null)
            {
                _world.Remove(blob.PhysicsBody);
                _bodyToBlob.Remove(blob.PhysicsBody);
                blob.PhysicsBody = null;
                blob.PhysicsFixture = null;
            }

            Blobs.Remove(blob);
        }

        _toRemove.Clear();
    }

    private void EnsureBounds(float rangeMin, float rangeMax, float height)
    {
        if (_hasBounds &&
            _boundsBody != null &&
            MathF.Abs(_rangeMin - rangeMin) < 0.001f &&
            MathF.Abs(_rangeMax - rangeMax) < 0.001f &&
            MathF.Abs(_height - height) < 0.001f)
        {
            return;
        }

        if (_boundsBody != null)
            _world.Remove(_boundsBody);

        _rangeMin = rangeMin;
        _rangeMax = rangeMax;
        _height = height;

        var minX = rangeMin / PixelsPerMeter;
        var maxX = rangeMax / PixelsPerMeter;
        var bottom = height / PixelsPerMeter;
        var wallTop = -height / PixelsPerMeter;
        var wallBottom = height * 1.5f / PixelsPerMeter;

        _boundsBody = _world.CreateBody(AetherVector2.Zero, 0f, AetherBodyType.Static);
        AddWall(new AetherVector2(minX, bottom), new AetherVector2(maxX, bottom));
        AddWall(new AetherVector2(minX, wallTop), new AetherVector2(minX, wallBottom));
        AddWall(new AetherVector2(maxX, wallTop), new AetherVector2(maxX, wallBottom));
        _hasBounds = true;
    }

    private void AddWall(AetherVector2 start, AetherVector2 end)
    {
        var fixture = _boundsBody!.CreateEdge(start, end);
        fixture.Friction = WallFriction;
        fixture.Restitution = WallRestitution;
    }

    private void SyncBlob(Blob blob)
    {
        var body = blob.PhysicsBody;
        if (body == null)
            return;

        blob.Position = ToPixels(body.Position);
        blob.Velocity = ToPixels(body.LinearVelocity);
        blob.Angle = body.Rotation;
        blob.AngularVelocity = body.AngularVelocity;
        blob.RenderData.X = blob.Position.X;
        blob.RenderData.Y = blob.Position.Y;
        blob.RenderData.Rotation = body.Rotation * (180f / MathF.PI);
    }

    private (int R1, int R2, int Type)? FindMergePair()
    {
        var head = _world.ContactList;
        if (head == null)
            return null;

        for (var contact = head.Next; contact != null && !ReferenceEquals(contact, head); contact = contact.Next)
        {
            if (!contact.Enabled || !contact.IsTouching)
                continue;

            var fixtureA = contact.FixtureA;
            var fixtureB = contact.FixtureB;
            if (fixtureA == null || fixtureB == null)
                continue;

            if (!_bodyToBlob.TryGetValue(fixtureA.Body, out var a) ||
                !_bodyToBlob.TryGetValue(fixtureB.Body, out var b))
            {
                continue;
            }

            if (a.Type != b.Type)
                continue;

            return (a.RenderData.ID, b.RenderData.ID, a.Type);
        }

        return null;
    }

    public bool MergeByRenderData(int r1, int r2, float newRadius = 0f)
    {
        if (r1 == r2)
            return false;

        var aIndex = Blobs.FindIndex(b => b.RenderData.ID == r1);
        var bIndex = Blobs.FindIndex(b => b.RenderData.ID == r2);
        if (aIndex < 0 || bIndex < 0)
            return false;

        var a = Blobs[aIndex];
        var b = Blobs[bIndex];
        var bodyA = a.PhysicsBody;
        var bodyB = b.PhysicsBody;
        if (bodyA == null || bodyB == null)
            return false;

        var newPosition = (a.Position + b.Position) * 0.5f;
        var newVelocity = (a.Velocity + b.Velocity) * 0.5f;
        var newAngle = (a.Angle + b.Angle) * 0.5f;
        var newAngularVelocity = (a.AngularVelocity + b.AngularVelocity) * 0.5f;

        _world.Remove(bodyB);
        _bodyToBlob.Remove(bodyB);
        b.PhysicsBody = null;
        b.PhysicsFixture = null;

        a.Type += 1;
        if (newRadius > 0f)
            ReplaceRadius(a, newRadius);

        bodyA.SetTransform(ToMeters(newPosition), newAngle);
        bodyA.LinearVelocity = ToMeters(newVelocity);
        bodyA.AngularVelocity = newAngularVelocity;
        bodyA.Awake = true;

        a.Position = newPosition;
        a.Velocity = newVelocity;
        a.Angle = newAngle;
        a.AngularVelocity = newAngularVelocity;
        a.RenderData.X = newPosition.X;
        a.RenderData.Y = newPosition.Y;
        a.RenderData.Rotation = newAngle * (180f / MathF.PI);

        Renderer.Instance.RemoveRenderData(r2);
        Blobs.RemoveAt(bIndex);
        _toRemove.Remove(b);
        return true;
    }

    private static void ReplaceRadius(Blob blob, float newRadius)
    {
        var body = blob.PhysicsBody!;
        var oldFixture = blob.PhysicsFixture;
        if (oldFixture != null)
            body.Remove(oldFixture);

        var fixture = body.CreateCircle(newRadius / PixelsPerMeter, BlobDensity);
        fixture.Friction = BlobFriction;
        fixture.Restitution = BlobRestitution;

        blob.PhysicsFixture = fixture;
        blob.Radius = newRadius;
        body.ResetMassData();
        body.Awake = true;
    }

    public bool HasBlobAbove(float y)
    {
        foreach (var blob in Blobs)
        {
            if (blob.Position.Y < y)
                return true;
        }

        return false;
    }

    public Blob SpawnBlob(Vector2 position, float radius, int type, int renderDataID)
    {
        var renderData = Renderer.Instance.GetRenderData(renderDataID);
        var blob = new Blob(position, radius, type, renderData);

        var body = _world.CreateBody(ToMeters(position), 0f, AetherBodyType.Dynamic);
        body.SleepingAllowed = true;
        body.LinearDamping = BlobLinearDamping;
        body.AngularDamping = BlobAngularDamping;

        var fixture = body.CreateCircle(radius / PixelsPerMeter, BlobDensity);
        fixture.Friction = BlobFriction;
        fixture.Restitution = BlobRestitution;
        body.ResetMassData();

        blob.PhysicsBody = body;
        blob.PhysicsFixture = fixture;
        _bodyToBlob[body] = blob;
        Blobs.Add(blob);
        return blob;
    }

    public void RemoveBlob(Blob blob)
    {
        _toRemove.Add(blob);
    }

    private static AetherVector2 ToMeters(Vector2 value) =>
        new(value.X / PixelsPerMeter, value.Y / PixelsPerMeter);

    private static Vector2 ToPixels(AetherVector2 value) =>
        new(value.X * PixelsPerMeter, value.Y * PixelsPerMeter);
}

public class Blob
{
    public Vector2 Position;
    public Vector2 Velocity;
    public float Radius;
    public float Angle;
    public float AngularVelocity;
    public int Type;
    public RenderData RenderData;

    internal AetherBody? PhysicsBody;
    internal AetherFixture? PhysicsFixture;

    public Blob(Vector2 position, float radius, int type, RenderData renderData)
    {
        Position = position;
        Radius = radius;
        RenderData = renderData;
        Type = type;
    }
}
