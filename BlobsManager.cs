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
    private const float OutlinePadding = 2.5f;
    private const float FloorShakeAmplitudePixels = 25f;
    private const float FloorShakeExtensionPixels = 24f;
    private const int FloorShakeSegmentTicks = 5;
    private const int FloorShakeTotalTicks = FloorShakeSegmentTicks * 4;

    public readonly List<Blob> Blobs = new();
    private readonly List<Blob> _toRemove = new();
    private readonly Dictionary<AetherBody, Blob> _bodyToBlob = new();

    private readonly AetherWorld _world;
    private AetherBody? _boundsBody;
    private AetherBody? _floorBody;
    private AetherVector2 _floorBasePosition;
    private int _floorShakeTicksRemaining;
    private bool _floorShakeNeedsReset;
    private float _floorShakeVelocity;
    private float _rangeMin;
    private float _rangeMax;
    private float _height;
    private bool _hasBounds;
    private int _shakeDirection = 1;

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
        StopFloorShake();
    }

    public (int R1, int R2, int Type)? Update(float rangeMin, float rangeMax, float height)
    {
        ApplyPendingRemovals();
        EnsureBounds(rangeMin, rangeMax, height);
        if (Blobs.Count == 0)
            return null;

        UpdateFloorShake();
        _world.Step(DeltaTime);
        if (_floorShakeNeedsReset && _floorShakeTicksRemaining <= 0)
            StopFloorShake();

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

            if (blob.OutlineRenderData != null)
            {
                Renderer.Instance.RemoveRenderData(blob.OutlineRenderData.ID);
                blob.OutlineRenderData = null;
            }

            Blobs.Remove(blob);
        }

        _toRemove.Clear();
    }

    private void EnsureBounds(float rangeMin, float rangeMax, float height)
    {
        if (_hasBounds &&
            _boundsBody != null &&
            _floorBody != null &&
            MathF.Abs(_rangeMin - rangeMin) < 0.001f &&
            MathF.Abs(_rangeMax - rangeMax) < 0.001f &&
            MathF.Abs(_height - height) < 0.001f)
        {
            return;
        }

        if (_boundsBody != null)
            _world.Remove(_boundsBody);
        if (_floorBody != null)
            _world.Remove(_floorBody);

        _rangeMin = rangeMin;
        _rangeMax = rangeMax;
        _height = height;

        var minX = rangeMin / PixelsPerMeter;
        var maxX = rangeMax / PixelsPerMeter;
        var bottom = height / PixelsPerMeter;
        var wallTop = -height / PixelsPerMeter;
        var wallBottom = height * 1.5f / PixelsPerMeter;

        _boundsBody = _world.CreateBody(AetherVector2.Zero, 0f, AetherBodyType.Static);
        AddWall(new AetherVector2(minX, wallTop), new AetherVector2(minX, wallBottom));
        AddWall(new AetherVector2(maxX, wallTop), new AetherVector2(maxX, wallBottom));

        var extension = FloorShakeExtensionPixels / PixelsPerMeter;
        _floorBasePosition = new AetherVector2(0f, bottom);
        _floorBody = _world.CreateBody(_floorBasePosition, 0f, AetherBodyType.Kinematic);
        var floor = _floorBody.CreateEdge(
            new AetherVector2(minX - extension, 0f),
            new AetherVector2(maxX + extension, 0f));
        floor.Friction = WallFriction;
        floor.Restitution = WallRestitution;

        _floorShakeTicksRemaining = 0;
        _floorShakeNeedsReset = false;
        _floorShakeVelocity = 0f;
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
        SyncOutline(blob);
    }

    private static void SyncOutline(Blob blob)
    {
        var outline = blob.OutlineRenderData;
        if (outline == null)
            return;

        outline.X = blob.Position.X;
        outline.Y = blob.Position.Y;
        outline.Rotation = 0f;
    }

    private static void UpdateOutlineScale(Blob blob)
    {
        var outline = blob.OutlineRenderData;
        if (outline == null)
            return;

        var outlineSize = outline.Sprite.Dimensions;
        if (outlineSize.X <= 0f || outlineSize.Y <= 0f)
            return;

        var blobSize = blob.RenderData.Sprite.Dimensions;
        var visualRadiusX = blobSize.X * MathF.Abs(blob.RenderData.ScaleX) * 0.5f;
        var visualRadiusY = blobSize.Y * MathF.Abs(blob.RenderData.ScaleY) * 0.5f;
        var outlineRadiusX = MathF.Max(blob.Radius, visualRadiusX) + OutlinePadding;
        var outlineRadiusY = MathF.Max(blob.Radius, visualRadiusY) + OutlinePadding;

        outline.ScaleX = outlineRadiusX * 2f / outlineSize.X;
        outline.ScaleY = outlineRadiusY * 2f / outlineSize.Y;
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

    public bool MergeByRenderData(int r1, int r2, float newRadius = 0f) =>
        MergeByRenderData(r1, r2, newRadius, -1);

    public bool MergeByRenderData(int r1, int r2, float newRadius, int newType)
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

        var rOld = a.Radius;
        var rNew = newRadius > 0f ? newRadius : a.Radius;
        var inertiaRatio = MathF.Pow(rOld / rNew, 4);

        var newPosition = (a.Position + b.Position) * 0.5f;
        var newVelocity = (a.Velocity + b.Velocity) * 0.5f;
        var newAngle = a.Angle;

        //now it's more predictable and the blobs have more "torque" that they can climb up slightly higher larger blobs or make them spin to direction i want them to go by using only offset where to merge.
        //because i am not aiming for realism, but control and predictability so i can reverse a trash game
        //x2 is used since new blobs have way more greater radius
        var newAngularVelocity = (a.AngularVelocity + b.AngularVelocity) * inertiaRatio * 2;

        _world.Remove(bodyB);
        _bodyToBlob.Remove(bodyB);
        b.PhysicsBody = null;
        b.PhysicsFixture = null;

        if (b.OutlineRenderData != null)
        {
            Renderer.Instance.RemoveRenderData(b.OutlineRenderData.ID);
            b.OutlineRenderData = null;
        }

        a.Type = newType >= 0 ? newType : a.Type + 1;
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
        SyncOutline(a);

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
        UpdateOutlineScale(blob);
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

    public bool ShakeBox()
    {
        if (Blobs.Count == 0 || _floorBody == null || _floorShakeTicksRemaining > 0)
            return false;

        _shakeDirection = -_shakeDirection;
        var segmentTime = FloorShakeSegmentTicks * DeltaTime;
        _floorShakeVelocity = (FloorShakeAmplitudePixels / PixelsPerMeter) / segmentTime;
        _floorShakeTicksRemaining = FloorShakeTotalTicks;
        _floorShakeNeedsReset = true;

        _floorBody.Awake = true;
        foreach (var blob in Blobs)
        {
            if (blob.PhysicsBody != null)
                blob.PhysicsBody.Awake = true;
        }

        return true;
    }

    private void UpdateFloorShake()
    {
        if (_floorBody == null || _floorShakeTicksRemaining <= 0)
            return;

        var elapsed = FloorShakeTotalTicks - _floorShakeTicksRemaining;
        float direction;
        if (elapsed < FloorShakeSegmentTicks)
            direction = -_shakeDirection;
        else if (elapsed < FloorShakeSegmentTicks * 3)
            direction = _shakeDirection;
        else
            direction = -_shakeDirection;

        _floorBody.LinearVelocity = new AetherVector2(direction * _floorShakeVelocity, 0f);
        _floorBody.Awake = true;
        _floorShakeTicksRemaining--;
    }

    private void StopFloorShake()
    {
        _floorShakeTicksRemaining = 0;
        _floorShakeNeedsReset = false;
        _floorShakeVelocity = 0f;

        if (_floorBody == null)
            return;

        _floorBody.LinearVelocity = AetherVector2.Zero;
        _floorBody.SetTransform(_floorBasePosition, 0f);
        _floorBody.Awake = true;
    }

    public Blob SpawnBlob(Vector2 position, float radius, int type, int renderDataID) =>
        SpawnBlob(position, radius, type, renderDataID, 0);

    public Blob SpawnBlob(Vector2 position, float radius, int type, int renderDataID, int outlineRenderDataID)
    {
        var renderData = Renderer.Instance.GetRenderData(renderDataID);
        var blob = new Blob(position, radius, type, renderData);

        if (outlineRenderDataID != 0)
            blob.OutlineRenderData = Renderer.Instance.GetRenderData(outlineRenderDataID);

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
        UpdateOutlineScale(blob);
        SyncOutline(blob);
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
    public RenderData? OutlineRenderData;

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
