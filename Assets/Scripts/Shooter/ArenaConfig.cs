using UnityEngine;

/// <summary>
/// Shared arena dimensions and clamping helpers for the top-down shooter.
/// </summary>
public static class ArenaConfig
{
    public const float HalfWidth = 18f;
    public const float HalfDepth = 14f;
    public const float EntityY = 0.6f;

    public static void ClampToArena(Transform t, float margin = 0.6f)
    {
        Vector3 pos = t.position;
        pos.x = Mathf.Clamp(pos.x, -HalfWidth + margin, HalfWidth - margin);
        pos.z = Mathf.Clamp(pos.z, -HalfDepth + margin, HalfDepth - margin);
        pos.y = EntityY;
        t.position = pos;
    }

    public static bool IsOutsideArena(Vector3 pos, float margin = 1.5f)
    {
        return Mathf.Abs(pos.x) > HalfWidth + margin || Mathf.Abs(pos.z) > HalfDepth + margin;
    }
}
