using UnityEngine;

/// <summary>
/// Pooled obstacle. Moves in FixedUpdate (review #3) and performs a swept z-interval
/// collision test against the player's z-span, so fast obstacles can never tunnel through.
/// </summary>
public class ObstacleMover : MonoBehaviour
{
    [SerializeField] private float halfWidth = 0.55f;
    [SerializeField] private float halfDepth = 0.45f;

    private float despawnZ = -10f;
    private ObstacleSpawner owner;
    private bool active;

    public int PoolIndex { get; private set; }
    public float HalfWidth => halfWidth;

    public void SetPool(ObstacleSpawner spawner, int poolIndex)
    {
        owner = spawner;
        PoolIndex = poolIndex;
    }

    public void Activate(Vector3 position, float recycleZ)
    {
        despawnZ = recycleZ;
        transform.position = position;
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

        float prevZ = transform.position.z;
        float newZ = prevZ - gm.CurrentSpeed * Time.fixedDeltaTime;

        Vector3 position = transform.position;
        position.z = newZ;
        transform.position = position;

        PlayerController player = gm.Player;
        if (player != null && !player.IsDead)
        {
            // Swept interval of the moving box is [newZ - halfDepth, prevZ + halfDepth].
            float sweptMin = newZ - halfDepth;
            float sweptMax = prevZ + halfDepth;
            bool zOverlap = sweptMin < player.Z + player.HalfDepth && sweptMax > player.Z - player.HalfDepth;
            if (zOverlap && Mathf.Abs(position.x - player.X) < halfWidth + player.HalfWidth)
            {
                player.TryHitObstacle(position.x, halfWidth, newZ, halfDepth);
            }
        }

        if (newZ < despawnZ && owner != null)
        {
            owner.RecycleObstacle(this);
        }
    }
}
