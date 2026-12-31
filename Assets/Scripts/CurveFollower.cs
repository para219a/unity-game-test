using UnityEngine;

/// <summary>
/// Keeps a scenery root on the shared TrackCurve bend/slope (trees, fence segments, flowers, bushes,
/// windmill, castle). Near scenery (seq 640 #1) also scrolls toward the player at world speed and
/// recycles seamlessly; far scenery (castle, windmill) uses a slow parallax factor so the horizon
/// drifts gradually while the road rushes past.
/// </summary>
public class CurveFollower : MonoBehaviour
{
    private const float ReadyScrollSpeed = 4f;

    [SerializeField] private Vector3 logicalPosition;
    [SerializeField] private bool snapYawToCurve = false;
    [SerializeField] private bool scrollWithWorld = false;
    [SerializeField] private float scrollFactor = 1f;
    [SerializeField] private float recycleMinZ = -26f;
    [SerializeField] private float recycleSpan = 104f;

    public void SetLogicalPosition(Vector3 position, bool followCurveYaw = false)
    {
        logicalPosition = position;
        snapYawToCurve = followCurveYaw;
    }

    private void Start()
    {
        ApplyNow();
    }

    private void Update()
    {
        if (!scrollWithWorld)
        {
            return;
        }

        GameManager gm = GameManager.Instance;
        if (gm == null)
        {
            return;
        }

        float speed = 0f;
        if (gm.CurrentState == GameState.Playing)
        {
            speed = gm.WorldSpeed;
        }
        else if (gm.CurrentState == GameState.Ready)
        {
            speed = ReadyScrollSpeed;
        }
        if (speed <= 0f)
        {
            return;
        }

        logicalPosition.z -= speed * scrollFactor * Time.deltaTime;
        if (logicalPosition.z < recycleMinZ)
        {
            logicalPosition.z += Mathf.Max(1f, recycleSpan);
        }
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
