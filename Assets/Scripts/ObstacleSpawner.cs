using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Distance-based obstacle & coin spawner with an object pool (review #6: no per-spawn Instantiate/Destroy).
///
/// Difficulty model (no quadratic density):
///   speed   = Lerp(baseSpeed, maxSpeed, t)         (13 -> 24 m/s)
///   spacing = Lerp(baseSpacing, minSpacing, t)     (16 -> 10.5 m between obstacles)
/// Because spawning is driven by distance travelled (not by 1/speed), density = 1/spacing
/// only rises linearly with difficulty instead of multiplying speed * spawn-rate.
/// </summary>
public class ObstacleSpawner : MonoBehaviour
{
    [Header("Prefabs")]
    [SerializeField] private GameObject[] obstaclePrefabs;
    [SerializeField] private GameObject coinPrefab;

    [Header("Layout")]
    [SerializeField] private Transform poolParent;
    [SerializeField] private float[] lanePositions = new float[] { -2.8f, 0f, 2.8f };
    [SerializeField] private float spawnZ = 55f;
    [SerializeField] private float obstacleY = 0f;
    [SerializeField] private float coinY = 0.95f;
    [SerializeField] private float despawnZ = -10f;

    [Header("Pool")]
    [SerializeField] private int prewarmPerPrefab = 6;
    [SerializeField] private int coinPoolSize = 36;

    [Header("Tuning")]
    [SerializeField] private float baseSpacing = 16f;
    [SerializeField] private float minSpacing = 10.5f;
    [SerializeField] private float coinLineDistance = 26f;
    [SerializeField] private int coinLineCount = 5;
    [SerializeField] private float coinSpacing = 1.7f;

    private readonly List<Queue<ObstacleMover>> obstaclePools = new List<Queue<ObstacleMover>>();
    private readonly Queue<CoinPickup> coinPool = new Queue<CoinPickup>();
    private readonly List<ObstacleMover> allObstacles = new List<ObstacleMover>();

    private float travelled;
    private float nextObstacleAt;
    private float nextCoinAt;
    private int lastObstacleLane = -1;

    private void Awake()
    {
        Prewarm();
    }

    private Transform PoolRoot
    {
        get { return poolParent != null ? poolParent : transform; }
    }

    private void Prewarm()
    {
        if (obstaclePrefabs != null)
        {
            for (int pi = 0; pi < obstaclePrefabs.Length; pi++)
            {
                Queue<ObstacleMover> pool = new Queue<ObstacleMover>();
                obstaclePools.Add(pool);
                if (obstaclePrefabs[pi] == null)
                {
                    continue;
                }
                for (int i = 0; i < prewarmPerPrefab; i++)
                {
                    pool.Enqueue(CreateObstacle(pi));
                }
            }
        }

        if (coinPrefab != null)
        {
            for (int i = 0; i < coinPoolSize; i++)
            {
                coinPool.Enqueue(CreateCoin());
            }
        }
    }

    private ObstacleMover CreateObstacle(int prefabIndex)
    {
        GameObject go = Instantiate(obstaclePrefabs[prefabIndex], PoolRoot);
        ObstacleMover mover = go.GetComponent<ObstacleMover>();
        if (mover == null)
        {
            mover = go.AddComponent<ObstacleMover>();
        }
        mover.SetPool(this, prefabIndex);
        mover.Deactivate();
        allObstacles.Add(mover);
        return mover;
    }

    private CoinPickup CreateCoin()
    {
        GameObject go = Instantiate(coinPrefab, PoolRoot);
        CoinPickup coin = go.GetComponent<CoinPickup>();
        if (coin == null)
        {
            coin = go.AddComponent<CoinPickup>();
        }
        coin.SetPool(this);
        coin.Deactivate();
        return coin;
    }

    /// <summary>Called by GameManager when the run starts.</summary>
    public void BeginRun()
    {
        travelled = 0f;
        nextObstacleAt = 15f;
        nextCoinAt = 9f;
        lastObstacleLane = -1;
    }

    private void Update()
    {
        GameManager gm = GameManager.Instance;
        if (gm == null || gm.CurrentState != GameState.Playing)
        {
            return;
        }

        float dt = Time.deltaTime;
        travelled += gm.CurrentSpeed * dt;

        float t = gm.DifficultyT;
        float spacing = Mathf.Lerp(baseSpacing, minSpacing, t);

        if (travelled >= nextObstacleAt)
        {
            nextObstacleAt = travelled + spacing;
            SpawnObstacle();
        }

        if (travelled >= nextCoinAt)
        {
            nextCoinAt = travelled + coinLineDistance;
            SpawnCoinLine();
        }
    }

    private void SpawnObstacle()
    {
        if (obstaclePrefabs == null || obstaclePrefabs.Length == 0 || lanePositions == null || lanePositions.Length == 0)
        {
            return;
        }

        int lane = Random.Range(0, lanePositions.Length);
        // Avoid three blockers in the same lane in a row; keeps the game fair and open.
        if (lanePositions.Length > 2 && lane == lastObstacleLane)
        {
            lane = (lane + Random.Range(1, lanePositions.Length)) % lanePositions.Length;
        }
        lastObstacleLane = lane;

        int prefabIndex = Random.Range(0, obstaclePrefabs.Length);
        if (obstaclePrefabs[prefabIndex] == null)
        {
            return;
        }

        Queue<ObstacleMover> pool = obstaclePools[prefabIndex];
        ObstacleMover mover = pool.Count > 0 ? pool.Dequeue() : CreateObstacle(prefabIndex);
        mover.Activate(new Vector3(lanePositions[lane], obstacleY, spawnZ), despawnZ);
    }

    private void SpawnCoinLine()
    {
        if (coinPrefab == null || lanePositions == null || lanePositions.Length == 0)
        {
            return;
        }

        int lane = Random.Range(0, lanePositions.Length);
        if (lanePositions.Length > 1 && lane == lastObstacleLane)
        {
            lane = (lane + 1) % lanePositions.Length;
        }

        for (int i = 0; i < coinLineCount; i++)
        {
            CoinPickup coin = coinPool.Count > 0 ? coinPool.Dequeue() : CreateCoin();
            coin.Activate(new Vector3(lanePositions[lane], coinY, spawnZ + i * coinSpacing));
        }
    }

    public void RecycleObstacle(ObstacleMover mover)
    {
        if (mover == null)
        {
            return;
        }
        mover.Deactivate();
        if (mover.PoolIndex >= 0 && mover.PoolIndex < obstaclePools.Count)
        {
            obstaclePools[mover.PoolIndex].Enqueue(mover);
        }
    }

    public void RecycleCoin(CoinPickup coin)
    {
        if (coin == null)
        {
            return;
        }
        coin.Deactivate();
        coinPool.Enqueue(coin);
    }

    /// <summary>Number of pooled obstacles (active + inactive) for diagnostics/tests.</summary>
    public int PooledObstacleCount
    {
        get
        {
            int total = 0;
            for (int i = 0; i < obstaclePools.Count; i++)
            {
                total += obstaclePools[i].Count;
            }
            return total;
        }
    }
}
