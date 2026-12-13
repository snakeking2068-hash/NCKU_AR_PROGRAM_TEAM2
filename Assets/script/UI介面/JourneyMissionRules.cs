using System;

public enum JourneyBird { None = 0, FairyPitta = 1, GreyHeron = 2, Spoonbill = 3 }

/// <summary>Pure mission/progress rules, independent of scenes and Unity objects.</summary>
public sealed class JourneyProgress
{
    public int Mask { get; private set; }
    public JourneyProgress(int saved) { Mask = saved & 7; }
    public int Count => (Mask & 1) + ((Mask >> 1) & 1) + ((Mask >> 2) & 1);
    public bool FreeCreationUnlocked => Mask == 7;
    public bool IsComplete(JourneyBird bird) => Valid(bird) && (Mask & (1 << ((int)bird - 1))) != 0;
    public void Complete(JourneyBird bird)
    {
        if (!Valid(bird)) throw new ArgumentOutOfRangeException(nameof(bird));
        Mask |= 1 << ((int)bird - 1);
    }
    private static bool Valid(JourneyBird bird) => bird >= JourneyBird.FairyPitta && bird <= JourneyBird.Spoonbill;
}

public sealed class JourneyMissionTracker
{
    private string previousPhase;
    private bool entered, inside, emerged;
    private float settled;
    public bool Completed { get; private set; }

    public bool Observe(string phase, float landscapeProgress, float deltaTime)
    {
        if (Completed) return true;
        if (phase == "Diving" && previousPhase != "Diving")
        { entered = true; inside = emerged = false; settled = 0f; }
        if (phase == "Inside" && entered) inside = true;
        if (phase == "Emerging" && inside) emerged = true;
        if (phase == "Returning" || phase == "OnCard")
        { entered = inside = emerged = false; }
        // Require both a complete portal journey and a sustained landscape result.
        if (phase == "OnStage" && entered && inside && emerged && landscapeProgress >= 0.9f)
            settled += Math.Max(0f, Math.Min(deltaTime, 0.1f));
        else settled = 0f;
        previousPhase = phase;
        Completed = settled >= 1.5f;
        return Completed;
    }
}
