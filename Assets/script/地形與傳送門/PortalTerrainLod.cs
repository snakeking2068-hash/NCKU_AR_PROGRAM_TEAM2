using System;

/// <summary>Evenly retain paper heights, including the lowest and highest layers.</summary>
internal static class PortalTerrainLod
{
    internal static int[] SampleIndices(int count, int budget)
    {
        if (count <= 0) return new int[0];
        int kept = Math.Min(count, Math.Max(2, budget));
        var indices = new int[kept];
        if (kept == 1) return indices;
        for (int i = 0; i < kept; i++)
            indices[i] = (i * (count - 1) + (kept - 1) / 2) / (kept - 1);
        return indices;
    }
}
