using System;
using UnityEngine;

/// <summary>Independent 11-bird V formations and scale-safe layout units.</summary>
internal static class SpoonbillFormationLayout
{
    internal const int BirdsPerTeam = 11;

    internal static float CompactGap(float worldSize, int intervals, float initialScale)
    {
        return Math.Max(0.001f,worldSize)/Math.Max(1,intervals)/Math.Max(0.00001f,initialScale);
    }

    internal static float RequiredGap(float authoredLocalGap, float worldWingSpan,
        float initialScale, float wingMultiplier)
    {
        return Math.Max(0.05f,Math.Max(authoredLocalGap,
            Math.Max(0.001f,worldWingSpan)*Math.Max(1.1f,wingMultiplier)/Math.Max(0.00001f,initialScale)));
    }

    internal static float TeamArc(float leaderArc, float loopLength, int team, int teams)
    {
        float length=Math.Max(0.001f,loopLength);
        return ((leaderArc+length*team/Math.Max(1,teams))%length+length)%length;
    }

    internal static Vector3 Slot(Vector3 center, Vector3 heading, int slot, float frontGap, float sideGap)
    {
        double magnitude=Math.Sqrt(heading.x*heading.x+heading.z*heading.z);
        float x=magnitude>0.00001?heading.x/(float)magnitude:0;
        float z=magnitude>0.00001?heading.z/(float)magnitude:1;
        if(slot==0)return center;
        int row=(slot+1)/2, side=slot%2==1?-1:1;
        return new Vector3(center.x-x*row*frontGap+z*side*row*sideGap,
            center.y,center.z-z*row*frontGap-x*side*row*sideGap);
    }

    internal static Vector3 Scale(Vector3 initial, Vector3 current, float portalAreaScale)
    {
        float ratio=Math.Max(0.001f,Math.Min(1,portalAreaScale/0.24f));
        float compression=ratio*ratio;
        return new Vector3(Math.Abs(initial.x)/Math.Max(0.00001f,Math.Abs(current.x))*compression,
            Math.Abs(initial.y)/Math.Max(0.00001f,Math.Abs(current.y))*compression,
            Math.Abs(initial.z)/Math.Max(0.00001f,Math.Abs(current.z))*compression);
    }
}
