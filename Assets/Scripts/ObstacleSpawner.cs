using UnityEngine;

public class ObstacleSpawner : MonoBehaviour
{
    [Header("Prefabs & Spawn Area")]
    [SerializeField] private GameObject[] obstaclePrefabs;
    [SerializeField] private float spawnZ = 65f;
    [SerializeField] private float spawnY = 0.75f;
    [SerializeField] private float roadHalfWidth = 4.0f;

    [Header("Lane Mode (Optional)")]
    [SerializeField] private bool useLanes = true;
    [SerializeField] private float[] lanePositions = new float[] { -3f, 0f, 3f };

    [Header("Difficulty Tuning")]
    [SerializeField] private float baseSpawnInterval = 1.15f;
    [SerializeField] private float minSpawnInterval = 0.35f;
    [SerializeField] private float baseObstacleSpeed = 16f;
    [SerializeField] private float destroyZ = -12f;

    [Header("Parent (Optional)")]
    [SerializeField] private Transform obstacleContainer;

    private float spawnTimer;

    private void Update()
    {
        if (GameManager.Instance != null && GameManager.Instance.CurrentState != GameState.Playing)
        {
            return;
        }

        if (obstaclePrefabs == null || obstaclePrefabs.Length == 0)
        {
            return;
        }

        float difficulty = GameManager.Instance != null ? GameManager.Instance.DifficultyMultiplier : 1f;
        float currentInterval = Mathf.Max(minSpawnInterval, baseSpawnInterval / Mathf.Max(0.1f, difficulty));

        spawnTimer += Time.deltaTime;
        if (spawnTimer >= currentInterval)
        {
            spawnTimer = 0f;
            SpawnObstacle(baseObstacleSpeed * difficulty);
        }
    }

    private void SpawnObstacle(float speed)
    {
        int prefabIndex = Random.Range(0, obstaclePrefabs.Length);
        GameObject prefab = obstaclePrefabs[prefabIndex];
        if (prefab == null)
        {
            return;
        }

        float spawnX = GetSpawnX();
        Vector3 spawnPos = new Vector3(spawnX, spawnY, spawnZ);
        Transform parent = obstacleContainer != null ? obstacleContainer : null;

        GameObject spawned = Instantiate(prefab, spawnPos, Quaternion.identity, parent);
        ObstacleMover mover = spawned.GetComponent<ObstacleMover>();
        if (mover == null)
        {
            mover = spawned.AddComponent<ObstacleMover>();
        }

        mover.Initialize(speed, destroyZ);
    }

    private float GetSpawnX()
    {
        if (useLanes && lanePositions != null && lanePositions.Length > 0)
        {
            return lanePositions[Random.Range(0, lanePositions.Length)];
        }

        return Random.Range(-roadHalfWidth, roadHalfWidth);
    }
}
