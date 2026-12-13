using System;
using UnityEngine;

/// <summary>Bounded cruise paths, independent of prefab/AR slot scale.</summary>
internal static class HeronCruisePath
{
    internal sealed class WanderState
    {
        internal float X, Z, Heading, Elapsed, TargetX, TargetZ, RetargetIn;
        internal readonly float NoisePhase;
        internal readonly System.Random Random;
        internal int BoundaryCorrections, TargetChanges;

        internal WanderState(int seed)
        {
            Random = new System.Random(seed);
            float phase = (float)(Random.NextDouble() * Math.PI * 2);
            float radius = (float)Math.Sqrt(Random.NextDouble()) * 0.65f;
            X = (float)Math.Cos(phase) * radius; Z = (float)Math.Sin(phase) * radius;
            Heading = (float)(Random.NextDouble() * Math.PI * 2);
            NoisePhase = (float)(Random.NextDouble() * Math.PI * 2);
        }
    }

    internal static void Wander(WanderState s, float deltaTime, float radius, float speed,
        float turnDegrees, float speedVariation, float minTargetSeconds, float maxTargetSeconds)
    {
        if (deltaTime <= 0) return;
        radius = Math.Max(0.001f, radius); speed = Math.Max(0.001f, speed);
        speedVariation = Math.Max(0, Math.Min(0.3f, speedVariation));
        // Small substeps keep the turning clearance valid even on very small islands.
        int steps = Math.Max(1, (int)Math.Ceiling(speed * (1 + speedVariation) * deltaTime / (radius * 0.025f)));
        float dt = deltaTime / steps;
        for (int i = 0; i < steps; i++)
        {
            s.Elapsed += dt; s.RetargetIn -= dt;
            float tx = s.TargetX-s.X, tz = s.TargetZ-s.Z;
            if (s.RetargetIn <= 0 || tx*tx+tz*tz < 0.04f)
            {
                float phase = (float)(s.Random.NextDouble()*Math.PI*2);
                float r = 0.2f + (float)Math.Sqrt(s.Random.NextDouble())*0.45f;
                s.TargetX = (float)Math.Cos(phase)*r; s.TargetZ = (float)Math.Sin(phase)*r;
                float low = Math.Max(0.5f, Math.Min(minTargetSeconds,maxTargetSeconds));
                float high = Math.Max(low, Math.Max(minTargetSeconds,maxTargetSeconds));
                s.RetargetIn = low + (float)s.Random.NextDouble()*(high-low);
                s.TargetChanges++;
                tx = s.TargetX-s.X; tz = s.TargetZ-s.Z;
            }
            float distance = (float)Math.Sqrt(tx*tx+tz*tz);
            if (distance > 0.00001f) { tx/=distance; tz/=distance; }
            float edge = (float)Math.Sqrt(s.X*s.X+s.Z*s.Z);
            float pressure = Math.Max(0, Math.Min(1,(edge-0.6f)/0.25f));
            tx -= s.X*pressure*3; tz -= s.Z*pressure*3;
            float desired = (float)Math.Atan2(tz,tx);
            float delta = (float)Math.Atan2(Math.Sin(desired-s.Heading),Math.Cos(desired-s.Heading));
            float wave = 0.65f*(float)Math.Sin(s.Elapsed*0.7f+s.NoisePhase)
                + 0.35f*(float)Math.Sin(s.Elapsed*1.13f+s.NoisePhase*1.7f);
            float rate = speed*(1+speedVariation*wave)/radius;
            float maxTurn = Math.Max(turnDegrees*(float)Math.PI/180,rate*6)*dt;
            delta = Math.Max(-maxTurn,Math.Min(maxTurn,delta));
            float heading = s.Heading+delta*0.5f;
            s.X += (float)Math.Cos(heading)*rate*dt;
            s.Z += (float)Math.Sin(heading)*rate*dt;
            s.Heading = (s.Heading+delta) % ((float)Math.PI*2);
            float r2 = s.X*s.X+s.Z*s.Z;
            if (r2 > 0.99f*0.99f)
            {
                float correction = 0.99f/(float)Math.Sqrt(r2);
                s.X*=correction; s.Z*=correction; s.BoundaryCorrections++;
            }
        }
    }

    internal static Vector3 WanderPosition(WanderState s, float radius, float height,
        float heightVariation, Vector3 scale)
    {
        float wave = 0.65f*(float)Math.Sin(s.Elapsed*0.53f+s.NoisePhase)
            + 0.35f*(float)Math.Sin(s.Elapsed*0.87f+s.NoisePhase*1.3f);
        return LocalPosition(s.X*radius,Math.Max(0.001f,height+heightVariation*wave),s.Z*radius,scale);
    }

    internal static Vector3 LocalPosition(float x, float y, float z, Vector3 scale)
    {
        return new Vector3(x/Math.Max(0.00001f,Math.Abs(scale.x)),
            y/Math.Max(0.00001f,Math.Abs(scale.y)),z/Math.Max(0.00001f,Math.Abs(scale.z)));
    }

    internal static float Advance(float phase, float deltaTime, float speed, float radius)
    {
        float angle = phase + Math.Max(0f, deltaTime) * Math.Max(0.001f, speed) / Math.Max(0.001f, radius);
        return angle % ((float)Math.PI * 2f);
    }

    internal static Vector3 Position(float phase, float radius, float height, Vector3 scale)
    {
        return new Vector3(
            (float)Math.Cos(phase) * radius / Math.Max(0.00001f, Math.Abs(scale.x)),
            height / Math.Max(0.00001f, Math.Abs(scale.y)),
            (float)Math.Sin(phase) * radius / Math.Max(0.00001f, Math.Abs(scale.z)));
    }
}
