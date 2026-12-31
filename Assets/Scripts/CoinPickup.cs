using UnityEngine;

/// <summary>
/// Pooled spinning coin. Moves in FixedUpdate and collects with a swept z-interval test.
/// Logical X/Y/Z is mapped through TrackCurve to follow the curved road and hills.
/// Collection compares logical lane X (no curve error, seq 640 #5).
/// </summary>
public class CoinPickup : MonoBehaviour
{
    [SerializeField] private float spinSpeed = 280f;
    [SerializeField] private float collectRadius = 0.5f;
    [SerializeField] private float despawnZ = -10f;

    private ObstacleSpawner owner;
    private bool active;
    private float logicalX;
    private float logicalY;
    private float logicalZ;

    public void SetPool(ObstacleSpawner spawner)
    {
        owner = spawner;
    }

    public void Activate(Vector3 logicalPosition)
    {
        logicalX = logicalPosition.x;
        logicalY = logicalPosition.y;
        logicalZ = logicalPosition.z;
        transform.position = TrackCurve.ToWorld(logicalX, logicalY, logicalZ);
        active = true;
        gameObject.SetActive(true);
    }

    public void Deactivate()
    {
        active = false;
        gameObject.SetActive(false);
    }

    private void Update()
    {
        if (!active || GameManager.Instance == null)
        {
            return;
        }

        if (GameManager.Instance.CurrentState == GameState.Playing)
        {
            transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        }
    }

    private void FixedUpdate()
    {
        if (!active)
        {
            return;
        }

        GameManager gm = GameManager.Instance;
        if (gm == null || gm.CurrentState != GameState.Playing)
        {
            return;
        }

        float prevZ = logicalZ;
        float newZ = prevZ - gm.WorldSpeed * Time.fixedDeltaTime;
        logicalZ = newZ;
        transform.position = TrackCurve.ToWorld(logicalX, logicalY, logicalZ);

        PlayerController player = gm.Player;
        if (player != null && !player.IsDead)
        {
            float sweptMin = newZ - collectRadius;
            float sweptMax = prevZ + collectRadius;
            bool zOverlap = sweptMin < player.Z + player.HalfDepth && sweptMax > player.Z - player.HalfDepth;
            if (zOverlap && Mathf.Abs(logicalX - player.LogicalX) < collectRadius + player.HalfWidth)
            {
                gm.CollectCoin(new Vector3(transform.position.x, transform.position.y, newZ));
                if (owner != null)
                {
                    owner.RecycleCoin(this);
                }
                return;
            }
        }

        if (newZ < despawnZ && owner != null)
        {
            owner.RecycleCoin(this);
        }
    }
}
