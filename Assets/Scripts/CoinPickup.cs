using UnityEngine;

/// <summary>
/// Pooled spinning coin. Moves in FixedUpdate and collects with a swept z-interval test.
/// </summary>
public class CoinPickup : MonoBehaviour
{
    [SerializeField] private float spinSpeed = 280f;
    [SerializeField] private float collectRadius = 0.5f;
    [SerializeField] private float despawnZ = -10f;

    private ObstacleSpawner owner;
    private bool active;

    public void SetPool(ObstacleSpawner spawner)
    {
        owner = spawner;
    }

    public void Activate(Vector3 position)
    {
        transform.position = position;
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

        float prevZ = transform.position.z;
        float newZ = prevZ - gm.CurrentSpeed * Time.fixedDeltaTime;

        Vector3 position = transform.position;
        position.z = newZ;
        transform.position = position;

        PlayerController player = gm.Player;
        if (player != null && !player.IsDead)
        {
            float sweptMin = newZ - collectRadius;
            float sweptMax = prevZ + collectRadius;
            bool zOverlap = sweptMin < player.Z + player.HalfDepth && sweptMax > player.Z - player.HalfDepth;
            if (zOverlap && Mathf.Abs(position.x - player.X) < collectRadius + player.HalfWidth)
            {
                gm.CollectCoin(new Vector3(position.x, position.y, newZ));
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
