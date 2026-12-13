using System;

/// <summary>A short tracking loss must not toggle content off and on every frame.</summary>
internal sealed class JourneyTrackingHold
{
    private bool seen;
    private float lostFor;
    internal bool Visible { get; private set; }

    internal void Observe(bool tracking, float deltaTime, float graceSeconds)
    {
        if (tracking) { seen = true; lostFor = 0f; }
        else lostFor += Math.Max(0f, deltaTime);
        Visible = seen && (tracking || lostFor < Math.Max(0f, graceSeconds));
    }
}
