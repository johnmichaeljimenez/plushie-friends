using System.Numerics;
using YesodScript.Runtime;

public class BlobsManager
{
    private const float DeltaTime = 1f / 60f;
    private const float Gravity = 1000f;
    private const float NormalImpulseFactor = 0.55f; // (1 + restitution) / 2 for equal masses
    private const float WallRestitution = 0.2f;
    private const float RestVelocity = 60f;
    private const float Friction = 0.1f;
    private const float AngularDamping = 0.98f;
    private const float GroundFriction = 0.9f;
    private const float MergeSlop = 1f;

    public readonly List<Blob> Blobs = new();
    private readonly List<Blob> _toRemove = new();

    public void Reset()
    {
        Blobs.Clear();
        _toRemove.Clear();
    }

    public (int R1, int R2, int Type)? Update(float rangeMin, float rangeMax, float height)
    {
        ApplyPendingRemovals();
        if (Blobs.Count == 0)
            return null;

        foreach (var blob in Blobs)
        {
            blob.Velocity.Y += Gravity * DeltaTime;
            blob.AngularVelocity *= AngularDamping;
            blob.Position += blob.Velocity * DeltaTime;
            blob.Angle += blob.AngularVelocity * DeltaTime;
        }

        // Circle-circle collisions (equal mass)
        for (var i = 0; i < Blobs.Count; i++)
        {
            var a = Blobs[i];
            for (var j = i + 1; j < Blobs.Count; j++)
                ResolveCollision(a, Blobs[j]);
        }

        foreach (var blob in Blobs)
        {
            Contain(blob, rangeMin, rangeMax, height);
            blob.RenderData.X = blob.Position.X;
            blob.RenderData.Y = blob.Position.Y;
        }

        for (var i = 0; i < Blobs.Count; i++)
        {
            var a = Blobs[i];
            for (var j = i + 1; j < Blobs.Count; j++)
            {
                var b = Blobs[j];
                if (a.Type != b.Type)
                    continue;

                var rsum = a.Radius + b.Radius + MergeSlop;
                if ((b.Position - a.Position).LengthSquared() <= rsum * rsum)
                    return (a.RenderData.ID, b.RenderData.ID, a.Type);
            }
        }

        return null;
    }

    private void ApplyPendingRemovals()
    {
        if (_toRemove.Count == 0)
            return;

        foreach (var blob in _toRemove)
            Blobs.Remove(blob);

        _toRemove.Clear();
    }

    private static void ResolveCollision(Blob a, Blob b)
    {
        var delta = b.Position - a.Position;
        var rsum = a.Radius + b.Radius;
        var d2 = delta.LengthSquared();
        if (d2 >= rsum * rsum)
            return;

        var dist = MathF.Sqrt(d2);
        Vector2 normal;
        if (dist > 0.001f)
        {
            normal = delta / dist;
        }
        else
        {
            normal = new Vector2(0f, 1f);
            dist = 1f;
        }

        // Separate overlap
        var overlap = rsum - dist;
        var correction = normal * (overlap * 0.5f);
        a.Position -= correction;
        b.Position += correction;

        // Normal impulse
        var rv = b.Velocity - a.Velocity;
        var vn = Vector2.Dot(rv, normal);
        if (vn < 0f)
        {
            var impulse = -vn * NormalImpulseFactor;
            var impulseVec = normal * impulse;
            a.Velocity -= impulseVec;
            b.Velocity += impulseVec;
        }

        // Tangential friction and angular response
        var tangent = new Vector2(-normal.Y, normal.X);
        var vt = Vector2.Dot(rv, tangent) - (a.AngularVelocity * a.Radius + b.AngularVelocity * b.Radius);
        var frictionImpulse = vt * Friction;
        var frictionVec = tangent * frictionImpulse;
        a.Velocity += frictionVec;
        b.Velocity -= frictionVec;

        if (a.Radius > 0f)
            a.AngularVelocity += 2f * frictionImpulse / a.Radius;
        if (b.Radius > 0f)
            b.AngularVelocity += 2f * frictionImpulse / b.Radius;
    }

    private static void Contain(Blob blob, float rangeMin, float rangeMax, float height)
    {
        var radius = blob.Radius;
        var pos = blob.Position;
        var vel = blob.Velocity;

        if (pos.X - radius < rangeMin)
        {
            pos.X = rangeMin + radius;
            if (vel.X < 0f)
            {
                var speed = -vel.X;
                vel.X = speed >= RestVelocity ? speed * WallRestitution : 0f;
            }
        }

        if (pos.X + radius > rangeMax)
        {
            pos.X = rangeMax - radius;
            if (vel.X > 0f)
                vel.X = vel.X >= RestVelocity ? -vel.X * WallRestitution : 0f;
        }

        if (pos.Y - radius < 0f)
        {
            pos.Y = radius;
            if (vel.Y < 0f)
            {
                var speed = -vel.Y;
                vel.Y = speed >= RestVelocity ? speed * WallRestitution : 0f;
            }
        }

        if (pos.Y + radius > height)
        {
            pos.Y = height - radius;
            if (vel.Y > 0f)
                vel.Y = vel.Y >= RestVelocity ? -vel.Y * WallRestitution : 0f;

            vel.X *= GroundFriction;
            blob.AngularVelocity = radius > 0f ? vel.X / radius : 0f;
        }

        blob.Position = pos;
        blob.Velocity = vel;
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

        a.Position = (a.Position + b.Position) * 0.5f;
        a.Velocity = (a.Velocity + b.Velocity) * 0.5f;
        a.Angle = (a.Angle + b.Angle) * 0.5f;
        a.AngularVelocity = (a.AngularVelocity + b.AngularVelocity) * 0.5f;

        a.Type += 1;
        if (newRadius > 0f)
            a.Radius = newRadius;
        a.RenderData.X = a.Position.X;
        a.RenderData.Y = a.Position.Y;

        Renderer.Instance.RemoveRenderData(r2);
        Blobs.RemoveAt(bIndex);
        _toRemove.Remove(b);
        return true;
    }

    public Blob SpawnBlob(Vector2 position, float radius, int type, int renderDataID)
    {
        var blob = new Blob(position, radius, type, Renderer.Instance.GetRenderData(renderDataID));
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
    public Vector2 Velocity;
    public float Radius;
    public float Angle;
    public float AngularVelocity;
    public int Type;
    public RenderData RenderData;

    public Blob(Vector2 position, float radius, int type, RenderData renderData)
    {
        Position = position;
        Radius = radius;
        RenderData = renderData;
        Type = type;
    }
}
