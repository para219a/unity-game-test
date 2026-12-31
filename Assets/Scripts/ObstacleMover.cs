using UnityEngine;

/// <summary>
/// Pooled obstacle. Moves in FixedUpdate (review #3) and performs a swept z-interval
/// collision test against the player's z-span, so fast obstacles can never tunnel through.
/// Its logical lane X/Z is mapped to world space through TrackCurve so it follows the curved road.
/// Collision compares logical lane X (curve error free, seq 640 #5) and respects the jump height.
/// Passing an obstacle without a hit charges the fever gauge (seq 645 #9).
/// </summary>
public class ObstacleMover : MonoBehaviour
{
    [SerializeField] private float halfWidth = 0.55f;
    [SerializeField] private float halfDepth = 0.45f;
    [SerializeField] private float height = 1.12f;

    private float despawnZ = -10f;
    private ObstacleSpawner owner;
    private bool active;
    private float logicalX;
    private float logicalY;
    private float logicalZ;
    private bool hitPlayer;
    private bool passedPlayer;

    public int PoolIndex { get; private set; }
    public float HalfWidth => halfWidth;
    public float Height => height;

    public void SetPool(ObstacleSpawner spawner, int poolIndex)
    {
        owner = spawner;
        PoolIndex = poolIndex;
    }

    public void Activate(Vector3 logicalPosition, float recycleZ)
    {
        despawnZ = recycleZ;
        logicalX = logicalPosition.x;
        logicalY = logicalPosition.y;
        logicalZ = logicalPosition.z;
        hitPlayer = false;
        passedPlayer = false;
        transform.position = TrackCurve.ToWorld(logicalX, logicalY, logicalZ);
        active = true;
        gameObject.SetActive(true);
    }

    public void Deactivate()
    {
        active = false;
        gameObject.SetActive(false);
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
            if (!hitPlayer)
            {
                // Swept interval of the moving box is [newZ - halfDepth, prevZ + halfDepth].
                float sweptMin = newZ - halfDepth;
                float sweptMax = prevZ + halfDepth;
                bool zOverlap = sweptMin < player.Z + player.HalfDepth && sweptMax > player.Z - player.HalfDepth;
                if (zOverlap && Mathf.Abs(logicalX - player.LogicalX) < halfWidth + player.HalfWidth)
                {
                    if (player.TryHitObstacle(logicalX, halfWidth, newZ, halfDepth, height))
                    {
                        hitPlayer = true;
                    }
                }
            }
            if (!passedPlayer && !hitPlayer && prevZ > 0f && newZ <= 0f)
            {
                passedPlayer = true;
                gm.NotifyObstaclePassed();
            }
        }

        if (newZ < despawnZ && owner != null)
        {
            owner.RecycleObstacle(this);
        }
    }
}
