using UnityEngine;

/// <summary>
/// 3D track curvature shared by every moving/static object so the road bends left/right (X)
/// and rolls uphill/downhill (Y) as a single coherent world.
/// Logical space: +Z forward along the track, X = lane offset from the road centre, Y = height above road.
/// World position = logical + (CurveX(distance + z), CurveY(distance + z), 0), where distance is the
/// player's travelled distance. Because the phase moves with the player, the curves flow past as Kiki runs.
/// </summary>
public static class TrackCurve
{
    /// <summary>Used only by edit-mode screenshot capture when GameManager.Instance is not running.</summary>
    public static float DebugPhase;

    public static float Phase
    {
        get { return GameManager.Instance != null ? GameManager.Instance.Travelled : DebugPhase; }
    }

    /// <summary>Left/right bend offset in metres (sum of two sine waves for natural S-curves).</summary>
    public static float OffsetXAt(float logicalZ, float phase)
    {
        float d = phase + logicalZ;
        return 4.8f * Mathf.Sin(d * 0.032f) + 2.6f * Mathf.Sin(d * 0.062f + 1.1f);
    }

    /// <summary>Uphill/downhill height offset in metres.</summary>
    public static float OffsetYAt(float logicalZ, float phase)
    {
        float d = phase + logicalZ;
        return 1.8f * Mathf.Sin(d * 0.032f + 0.5f) + 0.8f * Mathf.Sin(d * 0.014f + 2.0f);
    }

    public static float OffsetX(float logicalZ)
    {
        return OffsetXAt(logicalZ, Phase);
    }

    public static float OffsetY(float logicalZ)
    {
        return OffsetYAt(logicalZ, Phase);
    }

    public static Vector3 ToWorld(float logicalX, float logicalY, float logicalZ)
    {
        return ToWorldAt(logicalX, logicalY, logicalZ, Phase);
    }

    public static Vector3 ToWorldAt(float logicalX, float logicalY, float logicalZ, float phase)
    {
        return new Vector3(
            logicalX + OffsetXAt(logicalZ, phase),
            logicalY + OffsetYAt(logicalZ, phase),
            logicalZ);
    }
}
