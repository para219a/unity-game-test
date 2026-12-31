using UnityEngine;

/// <summary>
/// Keeps a scenery root at its logical track position while applying the shared TrackCurve
/// bend/slope offset every frame (trees, fence segments, flowers, bushes, windmill, castle).
/// </summary>
public class CurveFollower : MonoBehaviour
{
    [SerializeField] private Vector3 logicalPosition;
    [SerializeField] private bool snapYawToCurve = false;

    public void SetLogicalPosition(Vector3 position, bool followCurveYaw = false)
    {
        logicalPosition = position;
        snapYawToCurve = followCurveYaw;
    }

    private void Start()
    {
        ApplyNow();
    }

    private void LateUpdate()
    {
        ApplyNow();
    }

    /// <summary>Also called by the in-editor screenshot capture after changing TrackCurve.DebugPhase.</summary>
    public void ApplyNow()
    {
        if (GameManager.Instance == null && TrackCurve.DebugPhase == 0f)
        {
            transform.position = logicalPosition;
            return;
        }

        float phase = TrackCurve.Phase;
        transform.position = new Vector3(
            logicalPosition.x + TrackCurve.OffsetXAt(logicalPosition.z, phase),
            logicalPosition.y + TrackCurve.OffsetYAt(logicalPosition.z, phase),
            logicalPosition.z);

        if (snapYawToCurve)
        {
            // Small yaw toward the curve derivative so the castle/windmill face the road direction.
            float dx = TrackCurve.OffsetXAt(logicalPosition.z + 0.5f, phase) - TrackCurve.OffsetXAt(logicalPosition.z - 0.5f, phase);
            transform.rotation = Quaternion.Euler(0f, -Mathf.Atan(dx) * Mathf.Rad2Deg, 0f);
        }
    }
}
