using System;
using UnityEngine;

/// <summary>Local separation/alignment/cohesion around softly guided squad slots.</summary>
internal static class SpoonbillBoids
{
    internal struct Settings
    {
        internal float MaxOffset, NeighborRadius, SeparationDistance;
        internal float SeparationWeight, AlignmentWeight, CohesionWeight, FormationWeight;
    }

    internal static void Step(int index, Vector3[] positions, Vector3[] velocities,
        Vector3 slotVelocity, Vector3 offset, Vector3 relativeVelocity,
        float time, float noisePhase, float speedBias, float dt, Settings settings,
        out Vector3 nextOffset, out Vector3 nextRelativeVelocity)
    {
        if(dt<=0 || settings.MaxOffset<=0)
        { nextOffset=settings.MaxOffset<=0?new Vector3():offset; nextRelativeVelocity=new Vector3();return; }
        float amplitude=Math.Max(.0001f,settings.MaxOffset);
        float near=Math.Max(.001f,settings.NeighborRadius), separation=Math.Max(.001f,settings.SeparationDistance);
        Vector3 avoid=new Vector3(),averagePosition=new Vector3(),averageVelocity=new Vector3();
        int neighbors=0,team=index/SpoonbillFormationLayout.BirdsPerTeam;
        for(int j=0;j<positions.Length;j++)
        {
            if(j==index)continue;
            Vector3 away=positions[index]-positions[j];
            float distance=Length(away);
            // Other squads repel when close, but never merge into this squad.
            if(distance<separation)
            {
                Vector3 direction=distance>.00001f?away/distance:new Vector3(index<j?-1:1,0,0);
                avoid+=direction*(1-distance/separation);
            }
            if(j/SpoonbillFormationLayout.BirdsPerTeam!=team || distance>near)continue;
            averagePosition+=positions[j];averageVelocity+=velocities[j];neighbors++;
        }
        float spring=.6f+Math.Max(0,settings.FormationWeight)*.5f;
        Vector3 force=-offset*spring-relativeVelocity*(2*(float)Math.Sqrt(spring)*.85f);
        force+=Limit(avoid,1)*amplitude*spring*Math.Max(0,settings.SeparationWeight);
        if(neighbors>0)
        {
            force+=(averageVelocity/neighbors-velocities[index])*Math.Max(0,settings.AlignmentWeight)*.8f;
            force+=(averagePosition/neighbors-positions[index])*Math.Max(0,settings.CohesionWeight)*spring;
        }
        // Smooth independent variation, rather than frame-to-frame random jumps.
        Vector3 noise=new Vector3(
            (float)(Math.Sin(time*.71+noisePhase)+.35*Math.Sin(time*1.17+noisePhase*1.7))/1.35f,
            (float)Math.Sin(time*.53+noisePhase*1.3)*.35f,
            (float)(Math.Sin(time*.61+noisePhase*.9)+.35*Math.Sin(time*1.03+noisePhase*1.9))/1.35f);
        force+=noise*amplitude*spring*.65f;
        force+=slotVelocity*speedBias*spring;
        float radius=Length(offset);
        if(radius>amplitude*.7f)
        {
            float edge=(radius/amplitude-.7f)/.3f;
            force-=offset/radius*(amplitude*spring*edge*edge*4);
        }
        force=Limit(force,amplitude*12);
        float relativeSpeed=Math.Min(amplitude*1.8f,Math.Max(.001f,Length(slotVelocity)*.45f));
        nextRelativeVelocity=Limit(relativeVelocity+force*dt,relativeSpeed);
        nextOffset=offset+nextRelativeVelocity*dt;
        float nextRadius=Length(nextOffset);
        if(nextRadius>amplitude)
        {
            Vector3 normal=nextOffset/nextRadius;
            nextOffset=normal*amplitude;
            float outward=Dot(nextRelativeVelocity,normal);
            if(outward>0)nextRelativeVelocity-=normal*outward;
        }
    }

    internal static float Length(Vector3 v) => (float)Math.Sqrt(v.x*v.x+v.y*v.y+v.z*v.z);
    private static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    private static Vector3 Limit(Vector3 v,float maximum)
    { float length=Length(v);return length>maximum?v*(maximum/length):v; }
}
